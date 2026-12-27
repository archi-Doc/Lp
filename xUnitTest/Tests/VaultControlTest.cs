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

[Collection(LpFixtureCollection.Name)]
public sealed class VaultControlTest : IClassFixture<LpFixture>, IDisposable
{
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

    [Fact]
    public async Task AnUnreadableVaultIsPreservedInsteadOfBeingOverwritten()
    {
        Directory.CreateDirectory(this.directory);
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        PasswordEncryption.Encrypt([0xC1], string.Empty, out var data); // Can be decrypted, but it is not a vault.
        await File.WriteAllBytesAsync(vaultPath, data, TestContext.Current.CancellationToken);

        var ui = new ScriptedUserInterfaceService("pass", "pass");
        var control = this.CreateVaultControl(ui, vaultPath, "Data");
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
        using (new FileStream(vaultPath, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None)) // On Unix, only an exclusive lock stops a reader, and it does not prevent a rename.
        {// Reading fails (in use), although the file could be renamed.
            await Assert.ThrowsAsync<PanicException>(control.LoadAsync);
        }

        Assert.Equal(0, ui.PasswordRequests); // The read failed before the user was asked.
        Assert.Single(Directory.GetFiles(this.directory));
        Assert.Equal(new byte[] { 1, 2, 3, }, await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken));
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
    public async Task ParallelSavesWriteEveryChange()
    {
        var vaultPath = Path.Combine(this.directory, "Vault.th");
        var control = this.CreateVaultControl(new ScriptedUserInterfaceService(), vaultPath, "Data", "pass");
        await control.LoadAsync();
        var names = Enumerable.Range(0, 8).Select(x => $"Key{x}").ToArray();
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
