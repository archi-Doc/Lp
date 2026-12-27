// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Lp;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.AuthorityCommand;
using Lp.Subcommands.VaultCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests that the commands that change the vault also save it.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class VaultSavingTest : IClassFixture<LpFixture>
{// A command that changes the vault saves it. Otherwise, the change is lost if the process does not end normally.
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;

    public VaultSavingTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task TheBatchCommandsSaveTheVault()
    {
        await this.fixture.Subcommand($"new-batch {this.name} mics");
        Assert.Equal(["mics",], GetCommands(await this.LoadSavedVault()));

        await this.fixture.Subcommand($"change-batch {this.name} list-vault");
        Assert.Equal(["list-vault",], GetCommands(await this.LoadSavedVault()));

        await this.fixture.Subcommand($"remove-batch {this.name}");
        Assert.False((await this.LoadSavedVault()).Contains(Batch.GetName(this.name)));

        string[] GetCommands(Vault vault)
            => vault.TryGet<string[]>(Batch.GetName(this.name), out var commands, out _) ? commands : [];
    }

    [Fact]
    public async Task TheVaultCommandsSaveTheVault()
    {
        await this.fixture.Subcommand($"new-vault {this.name} -kind string -plaintext text");
        Assert.True((await this.LoadSavedVault()).TryGetByteArray(this.name, out var byteArray, out _));
        Assert.Equal("text"u8.ToArray(), byteArray);

        var ui = new ScriptedUserInterfaceService() { AnswersYes = true, };
        await ActivatorUtilities.CreateInstance<RemoveVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Name = this.name, }, [], TestContext.Current.CancellationToken);
        Assert.False((await this.LoadSavedVault()).Contains(this.name));

        await this.fixture.Subcommand($"new-vault {this.name}");
        Assert.True((await this.LoadSavedVault()).TryGetObject<SeedKey>(this.name, out _, out _));
    }

    [Fact]
    public async Task ChangingTheVaultPasswordSavesTheVault()
    {
        var ui = new ScriptedUserInterfaceService(string.Empty, "pass", "pass");
        await ActivatorUtilities.CreateInstance<ChangeVaultPasswordSubcommand>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAsync<PanicException>(() => this.LoadSavedVault("wrong"));
            await this.LoadSavedVault("pass");
        }
        finally
        {// The other tests expect no password.
            this.fixture.ServiceProvider.GetRequiredService<VaultControl>().Root.SetPassword(string.Empty);
        }
    }

    [Fact]
    public async Task TheAuthorityCommandsSaveTheVault()
    {
        await this.fixture.Subcommand($"new-authority {this.name} -passphrase old");
        Assert.True(IsAvailable(await this.LoadSavedVault(), "old"));

        var ui = new ScriptedUserInterfaceService("old", "new", "new") { AnswersYes = true, };
        await ActivatorUtilities.CreateInstance<ChangeAuthorityPasswordSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
        Assert.False(IsAvailable(await this.LoadSavedVault(), "old"));
        Assert.True(IsAvailable(await this.LoadSavedVault(), "new"));

        await ActivatorUtilities.CreateInstance<RemoveAuthoritySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
        Assert.False((await this.LoadSavedVault()).Contains(AuthorityControl.VaultPrefix + this.name));

        bool IsAvailable(Vault vault, string password)
            => vault.TryGetVault(AuthorityControl.VaultPrefix + this.name, password, out var authorityVault, out _) && Authority.GetFromVault(authorityVault) is not null;
    }

    [Fact]
    public async Task AChangeThatIsNotSavedIsNotReportedAsSuccessful()
    {
        var provider = this.fixture.ServiceProvider;
        var cancellationToken = TestContext.Current.CancellationToken;
        var ui = new ScriptedUserInterfaceService(string.Empty, "pass", "pass", "old", "new", "new") { AnswersYes = true, };
        var vaultControl = provider.GetRequiredService<VaultControl>();
        var lockDirectory = Directory.CreateDirectory(Path.Combine(this.fixture.DataDirectory, VaultControl.Filename + ".lock")); // Every save fails.
        var retryInterval = vaultControl.RetryInterval;
        vaultControl.RetryInterval = TimeSpan.FromMilliseconds(1);
        vaultControl.Root.AddByteArray(this.name, [1]);
        try
        {
            await Assert.MultipleAsync(
                () => AssertFailure(Hashed.Dialog.Password.Changed, () => ActivatorUtilities.CreateInstance<ChangeVaultPasswordSubcommand>(provider, ui).Execute([], cancellationToken)),
                () => AssertFailure(Hashed.Authority.Created, () => ActivatorUtilities.CreateInstance<NewAuthoritySubcommand>(provider, ui).Execute(new() { Name = this.name, Passphrase = "old", }, [], cancellationToken)),
                () => AssertFailure(Hashed.Dialog.Password.Changed, () => ActivatorUtilities.CreateInstance<ChangeAuthorityPasswordSubcommand>(provider, ui).Execute(new() { AuthorityName = this.name, }, [], cancellationToken)),
                () => AssertFailure(Hashed.Authority.Removed, () => ActivatorUtilities.CreateInstance<RemoveAuthoritySubcommand>(provider, ui).Execute(new() { AuthorityName = this.name, }, [], cancellationToken)),
                () => AssertFailure(Hashed.CommandGroup.Created, () => ActivatorUtilities.CreateInstance<Batch.NewBatch>(provider, ui).Execute(new() { Name = this.name, Command = "mics", }, [], cancellationToken)),
                () => AssertFailure(Hashed.CommandGroup.Set, () => ActivatorUtilities.CreateInstance<Batch.ChangeBatch>(provider, ui).Execute(new() { Name = this.name, Command = "mics", }, [], cancellationToken)),
                () => AssertFailure(Hashed.CommandGroup.Removed, () => ActivatorUtilities.CreateInstance<Batch.RemoveBatch>(provider).Execute(new() { Name = this.name, }, [], cancellationToken)),
                () => AssertFailure(Hashed.Vault.Removed, () => ActivatorUtilities.CreateInstance<RemoveVaultSubcommand>(provider, ui).Execute(new() { Name = this.name, }, [], cancellationToken)));
        }
        finally
        {// The other tests expect no password.
            vaultControl.Root.SetPassword(string.Empty);
            vaultControl.RetryInterval = retryInterval;
            lockDirectory.Delete();
        }

        async Task AssertFailure(ulong success, Func<Task> command)
        {
            var text = HashedString.Get(success).Split("{0}")[^1];
            ui.Lines.Clear();
            var log = await this.fixture.ReadLog(command);
            Assert.Contains($"[ERR {nameof(VaultControl)}]", log);
            Assert.DoesNotContain(text, log);
            Assert.Empty(ui.Lines);
        }
    }

    /// <summary>
    /// Loads the file of the vault in the same way as the next start.
    /// </summary>
    private async Task<Vault> LoadSavedVault(params string?[] passwords)
    {
        var vaultControl = ActivatorUtilities.CreateInstance<VaultControl>(this.fixture.ServiceProvider, new ScriptedUserInterfaceService(passwords));
        await vaultControl.LoadAsync();
        return vaultControl.Root;
    }
}
