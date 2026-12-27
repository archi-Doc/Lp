// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="AuthorityControl"/>: authorities are stored in the vault, and the password of an expired one is requested until it is correct or the prompt ends.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class AuthorityControlTest : IClassFixture<LpFixture>
{
    private readonly VaultControl vaultControl;

    public AuthorityControlTest(LpFixture fixture)
    {
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
    }

    [Fact]
    public async Task AnAuthorityIsRetrievedWithAndWithoutItsPassword()
    {
        var ui = new ScriptedUserInterfaceService("pass");
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");

        Assert.False(control.Exists(name));
        Assert.True(control.NewAuthority(name, "pass", new Authority(new byte[32], AuthorityLifecycle.Application, 0)));
        Assert.False(control.NewAuthority(name, "pass", new Authority(new byte[32], AuthorityLifecycle.Application, 0)));
        Assert.True(control.Exists(name));

        Assert.NotNull(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.NotNull(await control.GetAuthority(name, "pass", TestContext.Current.CancellationToken));
        Assert.Null(await control.GetAuthority(name, "wrong", TestContext.Current.CancellationToken));
        Assert.NotNull(await control.GetSeedKey(name, TestContext.Current.CancellationToken));

        Assert.Contains(name, control.GetNames());

        Assert.True(control.RemoveAuthority(name));
        Assert.False(control.RemoveAuthority(name));
        Assert.Null(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Null(await control.GetSeedKey(name, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnExpiredAuthorityIsRenewedAfterTheUserSuppliesThePassword()
    {
        var ui = new ScriptedUserInterfaceService("pass");
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");

        // A Duration authority starts expired until its expiration is reset.
        var authority = new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10));
        Assert.True(control.NewAuthority(name, "pass", authority));
        Assert.True(authority.IsExpired);

        var retrieved = await control.GetAuthority(name, null, TestContext.Current.CancellationToken);
        Assert.NotNull(retrieved);
        Assert.False(retrieved.IsExpired);
        Assert.Equal(1, ui.PasswordRequests);

        // The renewed authority is returned without another prompt.
        Assert.NotNull(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Equal(1, ui.PasswordRequests);

        Assert.True(control.RemoveAuthority(name));
    }

    [Fact]
    public async Task AWrongPasswordIsRetriedUntilTheUserGivesUp()
    {
        var ui = new ScriptedUserInterfaceService("wrong", "wrong") { WaitsForCancellation = true, };
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");

        var authority = new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10));
        Assert.True(control.NewAuthority(name, "pass", authority));

        Assert.Null(await control.GetAuthority(name, null, new CancellationToken(true))); // The third prompt is canceled.
        Assert.Equal(3, ui.PasswordRequests);

        Assert.True(control.RemoveAuthority(name));
    }

    [Fact]
    public async Task TheUserIsAskedAgainAfterAWrongPassword()
    {
        var ui = new ScriptedUserInterfaceService("wrong", "pass");
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");

        // A Duration authority starts expired, so the password is required.
        Assert.True(control.NewAuthority(name, "pass", new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10))));
        Assert.NotNull(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Equal(2, ui.PasswordRequests);

        Assert.True(control.RemoveAuthority(name));
    }

    [Fact]
    public async Task AnItemThatIsNotAVaultIsNotAnAuthority()
    {
        var ui = new ScriptedUserInterfaceService("pass");
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");
        this.vaultControl.Root.AddByteArray(AuthorityControl.VaultPrefix + name, [1, 2, 3]);

        Assert.Null(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Equal(0, ui.PasswordRequests); // No password can open it, so the user is not asked.

        Assert.True(this.vaultControl.Root.Remove(AuthorityControl.VaultPrefix + name));
    }

    [Fact]
    public async Task AVaultWithoutAnAuthorityIsNotAnAuthority()
    {
        var ui = new ScriptedUserInterfaceService("pass");
        var control = new AuthorityControl(ui, this.vaultControl);
        var name = Guid.NewGuid().ToString("N");
        this.vaultControl.Root.AddVault(AuthorityControl.VaultPrefix + name, out _);

        Assert.Null(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Null(await control.GetAuthority(name, string.Empty, TestContext.Current.CancellationToken));
        Assert.Null(await control.GetSeedKey(name, TestContext.Current.CancellationToken));
        Assert.Equal(0, ui.PasswordRequests);

        Assert.True(control.RemoveAuthority(name));
    }

    [Fact]
    public async Task AnUnknownNameYieldsNoAuthority()
    {
        var control = new AuthorityControl(new ScriptedUserInterfaceService("pass"), this.vaultControl);
        var name = Guid.NewGuid().ToString("N");
        Assert.Null(await control.GetAuthority(name, null, TestContext.Current.CancellationToken));
        Assert.Null(await control.GetAuthority(name, "pass", TestContext.Current.CancellationToken));
        Assert.DoesNotContain(name, control.GetNames());
    }
}
