// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.AuthorityCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the commands for authorities and <see cref="NewTokenSubcommand"/>: invalid input is reported, a wrong password is requested again only if another one can be correct, and nothing is changed or removed if the user cancels.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class AuthoritySubcommandTest : IClassFixture<LpFixture>
{
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;
    private readonly VaultControl vaultControl;
    private readonly AuthorityControl authorityControl;

    public AuthoritySubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
        this.authorityControl = fixture.ServiceProvider.GetRequiredService<AuthorityControl>();
    }

    [Fact]
    public async Task SpacesAroundTheSeedphraseAreIgnored()
    {
        var phrase = Seedphrase.Create();
        await this.fixture.Subcommand($"new-authority -name {this.name} -seedphrase \"\"\"\n{phrase}\n\"\"\"");

        var authority = await this.authorityControl.GetAuthority(this.name, string.Empty, TestContext.Current.CancellationToken);
        Assert.NotNull(authority);
        Assert.Equal(new Authority(Seedphrase.TryGetSeed(phrase), AuthorityLifecycle.Application, 0).GetSignaturePublicKey(), authority.GetSignaturePublicKey());
    }

    [Fact]
    public async Task AnUnknownOrExistingNameIsAnError()
    {
        await this.fixture.Subcommand($"change-authority-password {this.name}");
        await this.fixture.Subcommand($"new-authority {this.name}");
        await this.fixture.Subcommand($"new-authority {this.name}");

        var log = await this.fixture.ReadLog();
        Assert.Contains($"[ERR {nameof(ChangeAuthorityPasswordSubcommand)}] {HashedString.Get(Hashed.Authority.NotFound, this.name)}", log);
        Assert.Contains($"[ERR {nameof(NewAuthoritySubcommand)}] {HashedString.Get(Hashed.Authority.AlreadyExists, this.name)}", log);
    }

    [Fact]
    public async Task AnUndefinedLifetimeIsRejected()
    {// The parser accepts any number.
        await this.fixture.Subcommand($"new-authority -name {this.name} -lifetime 5");
        Assert.False(this.authorityControl.Exists(this.name));
        Assert.Contains($"[ERR {nameof(NewAuthoritySubcommand)}] {HashedString.Get(Hashed.Error.InvalidOption, nameof(AuthoritySubcommandNewOptions.Lifetime), 5)}", await this.fixture.ReadLog());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePasswordOfAnItemWithoutAnAuthorityIsNotRequestedAgain(bool isVault)
    {// No password can open it.
        var vaultName = AuthorityControl.VaultPrefix + this.name;
        if (isVault)
        {
            this.vaultControl.Root.AddVault(vaultName, out _);
        }
        else
        {
            this.vaultControl.Root.AddObject(vaultName, SeedKey.NewSignature());
        }

        var ui = new ScriptedUserInterfaceService(string.Empty, string.Empty, string.Empty);
        await this.ChangePassword(ui);
        Assert.Equal(1, ui.PasswordRequests);
        Assert.Contains(HashedString.Get(Hashed.Authority.NotAvailable, this.name), await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AWrongPasswordIsRequestedAgain()
    {
        this.authorityControl.NewAuthority(this.name, "old", new Authority(new byte[32], AuthorityLifecycle.Application, 0));

        var ui = new ScriptedUserInterfaceService("wrong", "wrong", "old", "new", "new");
        await this.ChangePassword(ui);
        Assert.Equal(5, ui.PasswordRequests);
        Assert.Equal(2, ui.Lines.Count(x => x == HashedString.Get(Hashed.Dialog.Password.NotMatch)));
        Assert.Null(await this.authorityControl.GetAuthority(this.name, "old", TestContext.Current.CancellationToken));
        Assert.NotNull(await this.authorityControl.GetAuthority(this.name, "new", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnInvalidSeedphraseIsShownButNotLogged()
    {// The phrase may be almost valid.
        var phrase = $"{Seedphrase.Create()} x";
        var ui = new ScriptedUserInterfaceService();
        await ActivatorUtilities.CreateInstance<NewAuthoritySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Name = this.name, Seedphrase = phrase, }, [], TestContext.Current.CancellationToken);
        Assert.Equal(HashedString.Get(Hashed.Seedphrase.Invalid, phrase), Assert.Single(ui.Lines));
        Assert.DoesNotContain(phrase, await this.fixture.ReadLog());
        Assert.False(this.authorityControl.Exists(this.name));
    }

    [Theory]
    [InlineData(1)] // Canceled at the current password
    [InlineData(2, "old")] // At the new password
    [InlineData(3, "old", "new")] // At the confirmation
    public async Task ThePasswordIsNotChangedIfItsInputIsCanceled(int requests, params string[] passwords)
    {
        this.authorityControl.NewAuthority(this.name, "old", new Authority(new byte[32], AuthorityLifecycle.Application, 0));
        var ui = new ScriptedUserInterfaceService(passwords);
        await this.ChangePassword(ui);
        Assert.Equal(requests, ui.PasswordRequests);
        Assert.True(this.authorityControl.TryGetAuthority(this.name, "old", out _, out _));
    }

    [Fact]
    public async Task AnAuthorityIsNotRemovedWithoutAConfirmation()
    {
        var ui = new ScriptedUserInterfaceService(); // Cancels the prompt.
        await Remove();
        Assert.Equal(HashedString.Get(Hashed.Authority.NotFound, this.name), Assert.Single(ui.Lines));
        Assert.Empty(ui.InputTokens);

        this.authorityControl.NewAuthority(this.name, string.Empty, new Authority(new byte[32], AuthorityLifecycle.Application, 0));
        await Remove();
        Assert.Single(ui.InputTokens);
        Assert.True(this.authorityControl.Exists(this.name));

        Task Remove()
            => ActivatorUtilities.CreateInstance<RemoveAuthoritySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AnAuthorityIsListedAndShownWithoutItsSecretKey()
    {
        var ui = new ScriptedUserInterfaceService();
        Assert.Equal(HashedString.Get(Hashed.Authority.NotFound, this.name), await Show());

        var authority = new Authority(null, AuthorityLifecycle.Application, 0);
        this.authorityControl.NewAuthority(this.name, string.Empty, authority);
        var line = await Show();
        Assert.Contains(authority.GetSignaturePublicKey().ToString(), line);
        Assert.DoesNotContain(authority.GetSeedKey().UnsafeToString(), line);

        ui.Lines.Clear();
        await ActivatorUtilities.CreateInstance<ListAuthoritySubcommand>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken);
        Assert.Contains(this.name, Assert.Single(ui.Lines).Split(' '));

        async Task<string> Show()
        {
            ui.Lines.Clear();
            await ActivatorUtilities.CreateInstance<ShowAuthoritySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
            return Assert.Single(ui.Lines);
        }
    }

    [Fact]
    public async Task ANewTokenIsSignedByTheAuthority()
    {
        var authority = new Authority(null, AuthorityLifecycle.Application, 0);
        this.authorityControl.NewAuthority(this.name, string.Empty, authority);

        var ui = new ScriptedUserInterfaceService();
        await ActivatorUtilities.CreateInstance<NewTokenSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
        Assert.True(CertificateToken<ConnectionAgreement>.TryParse(Assert.Single(ui.Lines), out var token, out _));
        Assert.Equal(authority.GetSignaturePublicKey(), token.PublicKey);
        Assert.True(token.ValidateAndVerify(token.Salt));
    }

    private Task ChangePassword(ScriptedUserInterfaceService ui)
        => ActivatorUtilities.CreateInstance<ChangeAuthorityPasswordSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
}
