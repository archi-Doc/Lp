// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Crypto;
using Arc.Threading;
using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Data;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="VaultControl"/>: no key is lost when the vault file is unreadable, in use, shared by several processes, or not saved completely.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class VaultControlTest : IClassFixture<LpFixture>, IDisposable
{
    private const int PrivilegeNotHeld = unchecked((int)0x80070522);
    private static readonly TimeSpan ShortInterval = TimeSpan.FromMilliseconds(1); // For a file that remains in use, so every retry fails.

    private readonly LpFixture fixture;
    private readonly ILogger<VaultControl> logger;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "LpVaultControlTest", Guid.NewGuid().ToString("N"));

    public VaultControlTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.logger = fixture.ServiceProvider.GetRequiredService<ILogger<VaultControl>>();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(this.directory, true);
        }
        catch
        {
        }
    }

    [Fact]
    public async Task AnExistingVaultIsLoadedEvenIfTheDataDirectoryIsNew()
    {
        var vaultPath = Path.Combine(this.directory, "Keys", "Vault.th"); // The directory is created when saving.
        var first = this.CreateVaultControl(new ScriptedUserInterfaceService("pass", "pass"), vaultPath, "Data1");
        await first.LoadAsync();
        Assert.True(first.NewlyCreated);
        first.Root.AddByteArray("Key", [1, 2, 3]);
        await first.SaveAsync();
        Assert.True(File.Exists(vaultPath));
        Assert.False(File.Exists(vaultPath + ".tmp"));

        // The first run of another data directory uses the same vault (VaultPath).
        var second = this.CreateVaultControl(new ScriptedUserInterfaceService("pass"), vaultPath, "Data2");
        await second.LoadAsync();
        Assert.False(second.NewlyCreated);
        Assert.True(second.Root.TryGetByteArray("Key", out var value, out _));
        Assert.Equal(new byte[] { 1, 2, 3, }, value);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("secret", true)]
    public async Task AVaultPassThatIsNotUsedIsReported(string vaultPass, bool reported)
    {
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await File.WriteAllBytesAsync(vaultPath, new Vault(null!).SerializeVault(), TestContext.Current.CancellationToken); // No password

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", vaultPass);
        await control.LoadAsync();
        Assert.False(control.NewlyCreated);
        Assert.Equal(reported ? [HashedString.Get(Hashed.Vault.NoPassword)] : [], ui.Lines);
    }

    [Theory]
    [InlineData("")]
    [InlineData("pass")]
    public async Task AnUnreadableVaultIsPreservedInsteadOfBeingOverwritten(string password)
    {
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        PasswordEncryption.Encrypt([0xC1], password, out var data); // Can be decrypted, but it is not a vault.
        await File.WriteAllBytesAsync(vaultPath, data, TestContext.Current.CancellationToken);

        var ui = new ScriptedUserInterfaceService("pass", "pass"); // The password of the new vault
        var control = this.CreateVaultControl(ui, vaultPath, "Data", password);
        await control.LoadAsync();
        Assert.True(control.NewlyCreated);
        Assert.False(File.Exists(vaultPath));

        var preserved = Assert.Single(Directory.GetFiles(this.directory));
        Assert.StartsWith(vaultPath + ".", preserved);
        Assert.Equal(data, await File.ReadAllBytesAsync(preserved, TestContext.Current.CancellationToken));
        Assert.Contains(ui.Lines, x => x.Contains(preserved));

        await control.SaveAsync();
        Assert.True(File.Exists(vaultPath));
        Assert.Equal(data, await File.ReadAllBytesAsync(preserved, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(47)]
    public async Task ATruncatedVaultIsPreservedInsteadOfAskingForAPassword(int length)
    {// The salt and the tag alone have 48 bytes, so no password can be correct.
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var data = new byte[length];
        await File.WriteAllBytesAsync(vaultPath, data, TestContext.Current.CancellationToken);

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        await control.LoadAsync();
        Assert.True(control.NewlyCreated);
        Assert.Equal(0, ui.PasswordRequests);
        Assert.DoesNotContain(HashedString.Get(Hashed.Dialog.Password.NotMatch), ui.Lines);

        var preserved = Assert.Single(Directory.GetFiles(this.directory));
        Assert.StartsWith(vaultPath + ".", preserved);
        Assert.Equal(data, await File.ReadAllBytesAsync(preserved, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AVaultThatCannotBeReadIsLeftAsItIs()
    {
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await File.WriteAllBytesAsync(vaultPath, [1, 2, 3], TestContext.Current.CancellationToken);

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data");
        control.RetryInterval = ShortInterval;
        using (new FileStream(vaultPath, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None)) // On Unix, only an exclusive lock stops a reader, and it does not prevent a rename.
        {// Reading fails (in use), although the file could be renamed.
            await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        }

        Assert.Equal(0, ui.PasswordRequests); // The read failed before the user was asked.
        Assert.Single(Directory.GetFiles(this.directory));
        Assert.Equal(new byte[] { 1, 2, 3, }, await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ADamagedVaultThatCannotBePreservedIsLeftAsItIs()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "On Unix, an open file can be renamed.");
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await File.WriteAllBytesAsync(vaultPath, [1, 2, 3], TestContext.Current.CancellationToken);

        var ui = new ScriptedUserInterfaceService("pass", "pass");
        var control = this.CreateVaultControl(ui, vaultPath, "Data");
        using (File.OpenRead(vaultPath))
        {// The file can be read, but not renamed.
            await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        }

        Assert.Equal(0, ui.PasswordRequests); // A new vault would replace the file.
        Assert.False(control.NewlyCreated);
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory));
        Assert.Contains($"{vaultPath}.", await this.fixture.ReadLog()); // The name of the preserved file
    }

    [Fact]
    public async Task SavingKeepsTheFileMetadataOfTheVault()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService("pass", "pass"), vaultPath, "Data");
        await control.LoadAsync();
        await control.SaveAsync();

        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(vaultPath, File.GetAttributes(vaultPath) | FileAttributes.Hidden);
            await control.SaveAsync();
            Assert.True(File.GetAttributes(vaultPath).HasFlag(FileAttributes.Hidden));
        }
        else
        {
            File.SetUnixFileMode(vaultPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            await control.SaveAsync();
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(vaultPath));
        }

        Assert.False(File.Exists(vaultPath + ".tmp"));
    }

    [Fact]
    public async Task AVaultThatIsALinkIsSavedToItsTarget()
    {
        var targetPath = Path.Combine(this.directory, "Target", "Keys.th");
        await this.CreateVault(targetPath, "Key1");
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        CreateLink(Path.Combine(this.directory, "Link.th"), Path.Combine("Target", "Keys.th"));
        CreateLink(vaultPath, "Link.th"); // A link to a link

        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        Assert.Equal(["Key1"], control.Root.GetNames());
        control.Root.AddByteArray("Key2", [2]);
        await control.SaveAsync();

        Assert.Equal("Link.th", new FileInfo(vaultPath).LinkTarget);
        Assert.Equal(["Key1", "Key2"], await this.ReadNames(targetPath));
        Assert.Equal([targetPath], Directory.GetFiles(Path.GetDirectoryName(targetPath)!));
        Assert.Equal(2, Directory.GetFiles(this.directory).Length); // Only the links
    }

    [Theory]
    [InlineData("Link/Vault.th", "../Keys/Keys.th")] // The directory of the vault is a link.
    [InlineData("Vault.th", "Link/../Keys/Keys.th")] // The target is reached through a link.
    public async Task AVaultThatIsALinkIsTheFileThatTheSystemOpens(string path, string target)
    {// The parent of 'Link' is 'Disk' for Unix, but the test directory according to the path. Windows decides differently for the second link.
        string[] files = [Path.Combine(this.directory, "Disk", "Keys", "Keys.th"), Path.Combine(this.directory, "Keys", "Keys.th")];
        await this.CreateVault(files[0], "Key1");
        await this.CreateVault(files[1], "Key2");
        var linkedDirectory = Directory.CreateDirectory(Path.Combine(this.directory, "Disk", "Data")).FullName;
        CreateLink(Path.Combine(this.directory, "Link"), linkedDirectory);
        var vaultPath = Path.Combine(this.directory, path);
        CreateLink(vaultPath, target.Replace('/', Path.DirectorySeparatorChar));

        var data = await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken);
        var otherFile = files.Single(x => !File.ReadAllBytes(x).AsSpan().SequenceEqual(data));
        var otherData = await File.ReadAllBytesAsync(otherFile, TestContext.Current.CancellationToken);

        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        control.Root.AddByteArray("Added", [3]);
        Assert.True(await control.TrySaveAsync());

        Assert.NotNull(new FileInfo(vaultPath).LinkTarget);
        Assert.Contains("Added", await this.ReadNames(files.Single(x => x != otherFile)));
        Assert.Equal(otherData, await File.ReadAllBytesAsync(otherFile, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Target/Keys.th")] // For example, the volume of the target is not mounted.
    [InlineData("Vault.th")] // The link refers to itself.
    public async Task AVaultWhoseLinkHasNoTargetIsNotReplacedByANewOne(string target)
    {
        var targetDirectory = Directory.CreateDirectory(Path.Combine(this.directory, "Target")).FullName;
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        CreateLink(vaultPath, target.Replace('/', Path.DirectorySeparatorChar));

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        control.RetryInterval = ShortInterval;
        await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        Assert.False(control.NewlyCreated);
        Assert.Empty(ui.Lines);
        Assert.NotNull(new FileInfo(vaultPath).LinkTarget);
        Assert.Empty(Directory.GetFiles(targetDirectory));
    }

    [Theory]
    [InlineData("Link/Vault.th", "../Keys/Keys.th")] // The target is 'Disk/Keys/Keys.th'.
    [InlineData("Vault.th", "Keys/Keys.th.")] // Windows removes the last dot from a path, but not from the target of a link.
    public async Task AMissingTargetIsNotReplacedByTheFileAtThePathOfTheLink(string path, string target)
    {
        var otherFile = Path.Combine(this.directory, "Keys", "Keys.th");
        await this.CreateVault(otherFile, "Key1");
        var linkedDirectory = Directory.CreateDirectory(Path.Combine(this.directory, "Disk", "Data")).FullName;
        CreateLink(Path.Combine(this.directory, "Link"), linkedDirectory);
        var vaultPath = Path.Combine(this.directory, path);
        CreateLink(vaultPath, target.Replace('/', Path.DirectorySeparatorChar));
        Assert.ThrowsAny<IOException>(() => File.ReadAllBytes(vaultPath));

        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        control.RetryInterval = ShortInterval;
        await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
    }

    [Fact]
    public async Task OnlyAChangeIsWritten()
    {// The salt is random, so the file is only equal if it has not been written again.
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        await AssertSave(true); // An empty vault is also saved.

        control.Root.AddByteArray("Bytes", [1]);
        control.Root.AddObject("Object", new ThrowingVaultObject() { Value = 1, });
        control.Root.AddVault("Child", out var child);
        child.SetPassword("child");
        await AssertSave(true);
        await AssertSave(false);

        // The next start
        control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        await AssertSave(false);
        Assert.True(control.Root.TryGetObject<ThrowingVaultObject>("Object", out var obj, out _));
        Assert.True(control.Root.TryGetVault("Child", "child", out child, out _));
        await AssertSave(false);

        obj.Value = 2;
        await AssertSave(true);
        child.AddByteArray("Bytes", [1]);
        await AssertSave(true);
        control.Root.Remove("Bytes");
        await AssertSave(true);
        control.Root.SetPassword("pass2");
        await AssertSave(true);
        File.Delete(vaultPath);
        await AssertSave(true);

        control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass2");
        await control.LoadAsync();
        Assert.Equal(["Child", "Object"], control.Root.GetNames());
        Assert.True(control.Root.TryGetObject<ThrowingVaultObject>("Object", out obj, out _));
        Assert.Equal(2, obj.Value);
        Assert.True(control.Root.TryGetVault("Child", "child", out child, out _));
        Assert.True(child.Contains("Bytes"));

        async Task AssertSave(bool written)
        {
            var before = File.Exists(vaultPath) ? await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken) : [];
            await control.SaveAsync();
            var after = await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken);
            Assert.Equal(written, !before.AsSpan().SequenceEqual(after));
        }
    }

    [Fact]
    public async Task ParallelSavesWriteEveryChange()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        var names = Enumerable.Range(0, 5).Select(x => $"Key{x}").ToArray();
        await Task.WhenAll(names.Select(x => Task.Run(
            async () =>
            {
                control.Root.AddByteArray(x, [1]);
                await control.SaveAsync();
            },
            TestContext.Current.CancellationToken)));

        Assert.Equal([vaultPath], Directory.GetFiles(this.directory));
        Assert.Equal(names, await this.ReadNames(vaultPath));
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.Save, vaultPath, string.Empty), await this.fixture.ReadLog());
    }

    [Fact]
    public async Task ControlsThatSaveInTurnLoseNoKey()
    {// Two processes use the same vault (VaultPath).
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var ui1 = new ScriptedUserInterfaceService();
        var control1 = this.CreateVaultControl(ui1, vaultPath, "Data1", "pass");
        await control1.LoadAsync();
        control1.Root.AddByteArray("Common", [0]);
        await control1.SaveAsync();
        var ui2 = new ScriptedUserInterfaceService();
        var control2 = this.CreateVaultControl(ui2, vaultPath, "Data2", "pass");
        await control2.LoadAsync();
        ui1.Lines.Clear();
        ui2.Lines.Clear();

        control1.Root.AddByteArray("Key1", [1]);
        await control1.SaveAsync();
        await control1.SaveAsync();
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory)); // Nobody else has changed the vault.

        await control2.SaveAsync();
        var preserved1 = Assert.Single(this.GetPreservedFiles());
        Assert.Equal(["Common", "Key1"], await this.ReadNames(preserved1));
        Assert.Equal([HashedString.Get(Hashed.Vault.OtherVersion, preserved1)], ui2.Lines);

        await control1.SaveAsync();
        Assert.Single(this.GetPreservedFiles()); // The other version has no other key.
        Assert.Equal(["Common", "Key1"], await this.ReadNames(vaultPath));

        control2.Root.AddByteArray("Key2", [2]);
        for (var i = 0; i < 3; i++)
        {
            await control2.SaveAsync();
            await control1.SaveAsync();
        }

        Assert.Equal(["Common", "Key1"], await this.ReadNames(vaultPath));
        var preserved2 = Assert.Single(this.GetPreservedFiles(), x => x != preserved1); // Each key is preserved once.
        Assert.Equal(["Common", "Key2"], await this.ReadNames(preserved2));
        Assert.Equal([HashedString.Get(Hashed.Vault.OtherVersion, preserved2)], ui1.Lines);
        Assert.Single(ui2.Lines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AVersionIsPreservedAgainIfItsFileIsGone(bool restored)
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var ui1 = new ScriptedUserInterfaceService();
        var control1 = this.CreateVaultControl(ui1, vaultPath, "Data1", "pass");
        var control2 = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data2", "pass");
        await control1.LoadAsync();
        await control2.LoadAsync();
        control1.Root.AddByteArray("Key1", [1]);
        control2.Root.AddByteArray("Key2", [2]);
        await control2.SaveAsync();
        await control1.SaveAsync();
        var preserved = Assert.Single(this.GetPreservedFiles());
        Assert.Equal(["Key2"], await this.ReadNames(preserved));

        if (restored)
        {// The user follows the message and uses the other version again.
            File.Move(preserved, vaultPath, true);
        }
        else
        {// The vault itself holds the key, so the user deletes the file.
            await control2.SaveAsync();
            foreach (var x in this.GetPreservedFiles())
            {
                File.Delete(x);
            }
        }

        ui1.Lines.Clear();
        await control1.SaveAsync();
        Assert.Equal(["Key1"], await this.ReadNames(vaultPath));
        preserved = Assert.Single(this.GetPreservedFiles());
        Assert.Equal(["Key2"], await this.ReadNames(preserved));
        Assert.Equal([HashedString.Get(Hashed.Vault.OtherVersion, preserved)], ui1.Lines);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public async Task APreservedFileThatCannotBeReadIsNotTrusted(bool inUse, int numberOfPreservedFiles)
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control1 = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data1", "pass");
        var control2 = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data2", "pass");
        await control1.LoadAsync();
        await control2.LoadAsync();
        control1.Root.AddByteArray("Key1", [1]);
        control2.Root.AddByteArray("Key2", [2]);
        await control2.SaveAsync();
        await control1.SaveAsync(); // Preserves Key2.
        var preserved = Assert.Single(this.GetPreservedFiles());
        await control2.SaveAsync(); // Preserves Key1.
        using (inUse ? this.OpenExclusively(preserved) : null)
        {// It is not known whether the file holds Key2.
            await control1.SaveAsync();
        }

        Assert.Equal(numberOfPreservedFiles, this.GetPreservedFiles().Count());
        Assert.Equal(["Key1"], await this.ReadNames(vaultPath));
    }

    [Fact]
    public async Task AVersionIsPreservedOnlyOnceByAllProcesses()
    {// Two nodes keep different values under one name, and one of them is started several times.
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = await this.CreateVault(vaultPath, "Node");
        for (var i = 0; i < 3; i++)
        {
            var other = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data2", "pass");
            await other.LoadAsync();
            other.Root.AddByteArray("Node", [2]);
            await other.SaveAsync();
            await control.SaveAsync();
            await other.SaveAsync();
            await control.SaveAsync();
        }

        Assert.Equal(2, this.GetPreservedFiles().Count()); // One for each value.
    }

    [Fact]
    public async Task ControlsThatSaveAtTheSameTimeLoseNoKey()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var controls = new VaultControl[3];
        for (var i = 0; i < controls.Length; i++)
        {
            controls[i] = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, $"Data{i}", "pass");
            await controls[i].LoadAsync();
            controls[i].Root.AddByteArray($"Key{i}", [1]);
        }

        for (var i = 0; i < 2; i++)
        {
            await Task.WhenAll(controls.Select(x => Task.Run(x.SaveAsync, TestContext.Current.CancellationToken)));
        }

        var names = new HashSet<string>(await this.ReadNames(vaultPath));
        foreach (var x in this.GetPreservedFiles())
        {
            names.UnionWith(await this.ReadNames(x));
        }

        Assert.Equal(["Key0", "Key1", "Key2"], names.Order());
        Assert.False(File.Exists(vaultPath + ".tmp"));
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.Save, vaultPath, string.Empty), await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AVaultThatAppearsAfterTheStartIsPreserved()
    {// For example, the drive was not mounted yet.
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        await control.LoadAsync();
        PasswordEncryption.Encrypt([1, 2, 3], "other", out var data);
        await File.WriteAllBytesAsync(vaultPath, data, TestContext.Current.CancellationToken);

        await control.SaveAsync();
        var preserved = Assert.Single(this.GetPreservedFiles());
        Assert.Equal(data, await File.ReadAllBytesAsync(preserved, TestContext.Current.CancellationToken));
        Assert.Contains(HashedString.Get(Hashed.Vault.OtherVersion, preserved), ui.Lines);
        Assert.Empty(await this.ReadNames(vaultPath));
    }

    [Fact]
    public async Task TheFileOfAnInterruptedSaveIsUsedIfTheVaultIsMissing()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var temporaryPath = vaultPath + ".tmp";
        await this.CreateVault(vaultPath, "Key");
        File.Move(vaultPath, temporaryPath);

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        await control.LoadAsync();
        Assert.False(control.NewlyCreated);
        Assert.Equal(["Key"], control.Root.GetNames());
        Assert.Equal([HashedString.Get(Hashed.Vault.Restored, temporaryPath)], ui.Lines);

        await control.SaveAsync();
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory));
    }

    [Fact]
    public async Task TheFileOfAnInterruptedSaveIsNotIgnoredIfItCannotBeRestored()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await this.CreateVault(vaultPath, "Key1");
        File.Move(vaultPath, vaultPath + ".tmp");
        Directory.CreateDirectory(vaultPath + ".lock"); // The lock file cannot be created, as in a directory that is not writable.

        var ui = new ScriptedUserInterfaceService();
        var control = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        control.RetryInterval = ShortInterval;
        await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        Assert.False(control.NewlyCreated); // The start would continue with a new vault, although the keys still exist.
        Assert.Empty(ui.Lines);
        Assert.Contains(HashedString.Get(Hashed.Error.Save, vaultPath, string.Empty), await this.fixture.ReadLog());

        Directory.Delete(vaultPath + ".lock");
        Assert.Equal(["Key1"], await this.ReadNames(vaultPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATemporaryFileThatIsTooShortIsIgnored(bool vaultExists)
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await this.CreateVault(vaultPath, "Key");
        if (!vaultExists)
        {
            File.Delete(vaultPath);
        }

        await File.WriteAllBytesAsync(vaultPath + ".tmp", new byte[47], TestContext.Current.CancellationToken);
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        Assert.Equal(!vaultExists, control.NewlyCreated);
        await control.SaveAsync();
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory));
    }

    [Fact]
    public async Task TheKeysOfAFailedSaveAreNotLost()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var first = await this.CreateVault(vaultPath, "Key1");
        first.Root.AddByteArray("Key2", [2]);
        using (OperatingSystem.IsWindows() ? File.OpenRead(vaultPath) : this.OpenExclusively(vaultPath))
        {// On Windows, the vault can be read but not replaced.
            first.RetryInterval = ShortInterval;
            await first.SaveAsync();
        }

        Assert.Contains(HashedString.Get(Hashed.Error.Save, vaultPath, string.Empty), await this.fixture.ReadLog());
        Assert.Equal(["Key1"], await this.ReadNames(vaultPath));

        // The next start loads the old vault.
        var ui = new ScriptedUserInterfaceService();
        var second = this.CreateVaultControl(ui, vaultPath, "Data", "pass");
        await second.LoadAsync();
        await second.SaveAsync();
        var preserved = Assert.Single(this.GetPreservedFiles());
        Assert.Equal(["Key1", "Key2"], await this.ReadNames(preserved));
        Assert.Equal([HashedString.Get(Hashed.Vault.OtherVersion, preserved)], ui.Lines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedSaveCanBeRepeated(bool vaultExists)
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = await this.CreateVault(vaultPath, "Key1");
        control.Root.AddByteArray("Key2", [2]);
        var retryInterval = control.RetryInterval;
        using (this.OpenExclusively(vaultPath))
        {
            control.RetryInterval = ShortInterval;
            await control.SaveAsync();
        }

        control.RetryInterval = retryInterval;

        Assert.True(File.Exists(vaultPath + ".tmp"));
        if (!vaultExists)
        {// Replacing a file can fail after the old file has been removed.
            File.Delete(vaultPath);
        }

        control.Root.Remove("Key2");
        control.Root.AddByteArray("Key3", [3]);
        await control.SaveAsync();
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory)); // The process has removed the key itself, so it is not preserved.
        Assert.Equal(["Key1", "Key3"], await this.ReadNames(vaultPath));
    }

    [Fact]
    public async Task AFailedSaveIsRepeatedWithoutAnotherChange()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = await this.CreateVault(vaultPath, "Key1");
        control.Root.AddByteArray("Key2", [2]);
        Directory.CreateDirectory(vaultPath + ".lock"); // The save fails before it writes a file.
        await control.SaveAsync();
        Assert.Equal(["Key1"], await this.ReadNames(vaultPath));

        Directory.Delete(vaultPath + ".lock");
        await control.SaveAsync();
        Assert.Equal(["Key1", "Key2"], await this.ReadNames(vaultPath));
    }

    [Fact]
    public async Task AVaultThatIsBrieflyInUseIsLoadedAndSaved()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        await this.CreateVault(vaultPath, "Key1");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        Task task;
        using (this.OpenExclusively(vaultPath))
        {
            task = control.LoadAsync(); // Returns when it has found the file in use for the first time.
        }

        await task;
        Assert.Equal(["Key1"], control.Root.GetNames());

        control.Root.AddByteArray("Key2", [2]);
        using (this.OpenExclusively(vaultPath))
        {
            task = control.SaveAsync();
            while (!task.IsCompleted && !File.Exists(vaultPath + ".tmp"))
            {// The vault is replaced next.
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }

        await task;
        Assert.Equal([vaultPath], Directory.GetFiles(this.directory));
        Assert.Equal(["Key1", "Key2"], await this.ReadNames(vaultPath));
    }

    [Fact]
    public async Task AnItemThatCannotBeSavedIsKeptAndReported()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService("pass", "pass"), vaultPath, "Data");
        await control.LoadAsync();
        control.Root.AddByteArray("Bytes", [1]);
        control.Root.AddVault("FailingVault", out var child);
        child.AddByteArray("Key", [1, 2, 3]);
        child.SetPassword(null!); // The encryption fails.
        var obj = new ThrowingVaultObject() { Value = 42, ThrowOnSerialize = true, };
        control.Root.AddObject("FailingObject", obj);
        await control.SaveAsync();

        Assert.Equal(["Bytes", "FailingObject", "FailingVault"], control.Root.GetNames());
        var log = await this.fixture.ReadLog();
        Assert.Contains(HashedString.Get(Hashed.Error.Save, "FailingVault", string.Empty), log);
        Assert.Contains(HashedString.Get(Hashed.Error.Save, "FailingObject", string.Empty), log);
        var second = this.CreateVaultControl(new ScriptedUserInterfaceService("pass"), vaultPath, "Data");
        await second.LoadAsync();
        Assert.True(second.Root.Contains("Bytes")); // The other items are saved.

        // The next save tries again.
        Assert.True(child.ModifiedFlag);
        child.SetPassword("child");
        obj.ThrowOnSerialize = false;
        await control.SaveAsync();
        second = this.CreateVaultControl(new ScriptedUserInterfaceService("pass"), vaultPath, "Data");
        await second.LoadAsync();
        Assert.True(second.Root.TryGetVault("FailingVault", "child", out child!, out _));
        Assert.True(child.Contains("Key"));
        Assert.True(second.Root.TryGetObject<ThrowingVaultObject>("FailingObject", out obj!, out _));
        Assert.Equal(42, obj.Value);
    }

    [Fact]
    public async Task TerminatingTheNewVaultPromptAbortsInsteadOfUsingAnEmptyPassword()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data");
        await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        Assert.False(control.NewlyCreated);
        Assert.False(File.Exists(vaultPath));
    }

    private static void CreateLink(string path, string target)
    {
        try
        {
            _ = Directory.Exists(target) ? Directory.CreateSymbolicLink(path, target) : File.CreateSymbolicLink(path, target); // Windows distinguishes them.
        }
        catch (IOException e) when (e.HResult == PrivilegeNotHeld)
        {// Windows without the developer mode
            Assert.Skip(e.Message);
        }
    }

    private async Task<VaultControl> CreateVault(string path, string name)
    {
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), path, "Data", "pass");
        await control.LoadAsync();
        control.Root.AddByteArray(name, [1]);
        await control.SaveAsync();
        return control;
    }

    private FileStream OpenExclusively(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.None);

    private IEnumerable<string> GetPreservedFiles()
        => Directory.GetFiles(this.directory).Where(x => Path.GetFileName(x) != "Vault.th");

    private async Task<string[]> ReadNames(string path)
    {
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), path, "Data", "pass");
        await control.LoadAsync();
        return control.Root.GetNames();
    }

    private VaultControl CreateVaultControl(IUserInterfaceService userInterfaceService, string vaultPath, string dataDirectoryName, string vaultPass = "")
    {
        var lpBase = new LpBase();
        lpBase.Initialize(Path.Combine(this.directory, dataDirectoryName), new LpOptions() { VaultPath = vaultPath, VaultPass = vaultPass, }, false, "test");
        return new VaultControl(this.logger, userInterfaceService, lpBase, new CrystalOptions());
    }
}
