// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.Subcommands.AuthorityCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="NewAuthoritySubcommand"/> and <see cref="ChangeAuthorityPasswordSubcommand"/>: invalid input is reported, and a wrong password is requested again only if another one can be correct.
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

    private Task ChangePassword(ScriptedUserInterfaceService ui)
        => ActivatorUtilities.CreateInstance<ChangeAuthorityPasswordSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { AuthorityName = this.name, }, [], TestContext.Current.CancellationToken);
}
