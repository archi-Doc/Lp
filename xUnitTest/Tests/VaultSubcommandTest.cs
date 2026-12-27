// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Lp;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.VaultCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using SimpleCommandLine;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="NewVaultSubcommand"/>, <see cref="ShowVaultSubcommand"/> and <see cref="RemoveVaultSubcommand"/>: invalid input is rejected before a key is shown, and only text is shown as text.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class VaultSubcommandTest : IClassFixture<LpFixture>
{
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;
    private readonly VaultControl vaultControl;

    public VaultSubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
    }

    [Theory]
    [InlineData(VaultKind.SignatureKey, false)]
    [InlineData(VaultKind.SignatureKey, true)]
    [InlineData(VaultKind.String, false)]
    public async Task AnEmptyNameIsRejectedBeforeAKeyIsShown(VaultKind kind, bool hasSecretKey)
    {
        var names = this.vaultControl.Root.GetNames();
        var error = $"[ERR {nameof(NewVaultSubcommand)}] {HashedString.Get(Hashed.Vault.InvalidName, string.Empty)}";
        var count = Count(await this.fixture.ReadLog());

        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<NewVaultSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { Kind = kind, Plaintext = "text", SecretKey = hasSecretKey ? SeedKey.NewSignature().UnsafeToString() : null, }, [], TestContext.Current.CancellationToken);
        Assert.Empty(ui.Lines);
        Assert.Equal(names, this.vaultControl.Root.GetNames());
        Assert.Equal(count + 1, Count(await this.fixture.ReadLog()));

        int Count(string log)
            => log.Split(error).Length - 1;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUndefinedKindIsRejectedBeforeAKeyIsShown(bool hasSecretKey)
    {// The parser accepts any number.
        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<NewVaultSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { Name = this.name, Kind = (VaultKind)5, SecretKey = hasSecretKey ? SeedKey.NewSignature().UnsafeToString() : null, }, [], TestContext.Current.CancellationToken);
        Assert.Empty(ui.Lines);
        Assert.False(this.vaultControl.Root.Contains(this.name));
        Assert.EndsWith($"[ERR {nameof(NewVaultSubcommand)}] {HashedString.Get(Hashed.Error.InvalidOption, nameof(NewVaultOptions.Kind), 5)}", (await this.fixture.ReadLog()).TrimEnd());
    }

    [Fact]
    public void TheDescriptionOfTheKindNamesTheAcceptedValues()
    {
        var description = typeof(NewVaultOptions).GetProperty(nameof(NewVaultOptions.Kind))!.GetCustomAttribute<SimpleOptionAttribute>()!.Description!;
        var start = description.IndexOf('[') + 1;
        Assert.Equal(Enum.GetNames<VaultKind>(), description[start..description.IndexOf(']')].Split(", "));
    }

    [Fact]
    public async Task OnlyTextIsShownAsText()
    {
        var text = "Text \u3042";
        this.vaultControl.Root.AddByteArray(this.name, System.Text.Encoding.UTF8.GetBytes(text));
        var ui = await this.Show(this.name);
        Assert.Equal($"Vault '{this.name}': {text}", Assert.Single(ui.Lines));

        var batch = Batch.GetName(this.name);
        this.vaultControl.Root.Add<string[]>(batch, ["mics", "list-vault",]);
        ui = await this.Show(batch);
        Assert.Empty(ui.Lines);
        Assert.Contains($"[ERR {nameof(ShowVaultSubcommand)}] {HashedString.Get(Hashed.Vault.NoData, batch)}", await this.fixture.ReadLog());
    }

    [Fact]
    public async Task RemovingAnUnknownVaultIsAnError()
    {
        await this.fixture.Subcommand($"remove-vault {this.name}");
        Assert.Contains($"[ERR {nameof(RemoveVaultSubcommand)}] {HashedString.Get(Hashed.Vault.NotFound, this.name)}", await this.fixture.ReadLog());
    }

    [Theory]
    [InlineData(VaultKind.SignatureKey, false)]
    [InlineData(VaultKind.SignatureKey, true)]
    [InlineData(VaultKind.String, false)]
    public async Task AnExistingItemIsNotReplacedAndNoKeyIsShown(VaultKind kind, bool hasSecretKey)
    {
        var seedKey = SeedKey.NewSignature();
        this.vaultControl.Root.AddObject(this.name, seedKey);

        var ui = new ScriptedUserInterfaceService();
        var log = await this.fixture.ReadLog(() => this.New(ui, new() { Name = this.name, Kind = kind, Plaintext = "text", SecretKey = hasSecretKey ? SeedKey.NewSignature().UnsafeToString() : null, }));
        Assert.EndsWith($"[ERR {nameof(NewVaultSubcommand)}] {HashedString.Get(Hashed.Vault.AlreadyExists, this.name)}", log);
        Assert.Empty(ui.Lines);
        Assert.True(this.vaultControl.Root.TryGetObject<SeedKey>(this.name, out var stored, out _));
        Assert.Equal(seedKey, stored);
    }

    [Theory]
    [InlineData(VaultKind.SignatureKey)]
    [InlineData(VaultKind.EncryptionKey)]
    public async Task ASpecifiedSecretKeyIsStoredAndNotLogged(VaultKind kind)
    {
        var secretKey = (kind == VaultKind.SignatureKey ? SeedKey.NewSignature() : SeedKey.NewEncryption()).UnsafeToString();
        var ui = new ScriptedUserInterfaceService();
        await this.New(ui, new() { Name = this.name, Kind = kind, SecretKey = secretKey, });
        Assert.Equal(secretKey, Assert.Single(ui.Lines));

        ui = await this.Show(this.name);
        Assert.Equal($"Vault '{this.name}': {secretKey}", Assert.Single(ui.Lines));
        Assert.DoesNotContain(secretKey, await this.fixture.ReadLog());
    }

    [Theory]
    [InlineData(VaultKind.SignatureKey, false)]
    [InlineData(VaultKind.String, true)] // A key is not stored as a text.
    public async Task AnInvalidSecretKeyIsNotStored(VaultKind kind, bool isKey)
    {
        var ui = new ScriptedUserInterfaceService();
        await this.New(ui, new() { Name = this.name, Kind = kind, SecretKey = isKey ? SeedKey.NewSignature().UnsafeToString() : "invalid", });
        Assert.Equal(HashedString.Get(Hashed.Error.InvalidPrivateKey), Assert.Single(ui.Lines));
        Assert.False(this.vaultControl.Root.Contains(this.name));
    }

    [Fact]
    public async Task ATextCanBeEnteredWithoutItsOptionName()
    {
        await this.fixture.Subcommand($"new-vault {this.name} -kind string text");
        var ui = await this.Show(this.name);
        Assert.Equal($"Vault '{this.name}': text", Assert.Single(ui.Lines));

        ui.Lines.Clear();
        await ActivatorUtilities.CreateInstance<ListVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken);
        Assert.Contains(this.name, Assert.Single(ui.Lines).Split(' '));
    }

    [Fact]
    public async Task ShowingAnUnknownVaultIsAnError()
    {
        await this.fixture.Subcommand($"show-vault {this.name}");
        Assert.Contains($"[ERR {nameof(ShowVaultSubcommand)}] {HashedString.Get(Hashed.Vault.NoVault, this.name)}", await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AVaultIsNotRemovedWithoutAConfirmation()
    {
        this.vaultControl.Root.AddByteArray(this.name, [1]);
        var ui = new ScriptedUserInterfaceService(); // Cancels the prompt.
        await ActivatorUtilities.CreateInstance<RemoveVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Name = this.name, }, [], TestContext.Current.CancellationToken);
        Assert.Single(ui.InputTokens);
        Assert.Empty(ui.Lines);
        Assert.True(this.vaultControl.Root.Contains(this.name));
    }

    [Theory]
    [InlineData(1)] // Canceled at the current password
    [InlineData(4, "wrong", "wrong", "")] // At the new password
    [InlineData(3, "", "new")] // At the confirmation
    public async Task ThePasswordIsNotChangedIfItsInputIsCanceled(int requests, params string[] passwords)
    {
        Assert.True(this.vaultControl.Root.PasswordEquals(string.Empty));
        var ui = new ScriptedUserInterfaceService(passwords);
        var log = await this.fixture.ReadLog(() => ActivatorUtilities.CreateInstance<ChangeVaultPasswordSubcommand>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken));
        Assert.Equal(requests, ui.PasswordRequests);
        Assert.Equal(passwords.Count(x => x == "wrong"), log.Split(HashedString.Get(Hashed.Dialog.Password.NotMatch)).Length - 1);
        Assert.DoesNotContain(HashedString.Get(Hashed.Dialog.Password.Changed), log);
        Assert.True(this.vaultControl.Root.PasswordEquals(string.Empty));
    }

    private async Task<ScriptedUserInterfaceService> Show(string name)
    {
        var ui = new ScriptedUserInterfaceService();
        await ActivatorUtilities.CreateInstance<ShowVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Name = name, }, [], TestContext.Current.CancellationToken);
        return ui;
    }

    private Task New(ScriptedUserInterfaceService ui, NewVaultOptions options)
        => ActivatorUtilities.CreateInstance<NewVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute(options, [], TestContext.Current.CancellationToken);
}
