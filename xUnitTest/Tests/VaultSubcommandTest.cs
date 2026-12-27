// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Subcommands.VaultCommand;
using Microsoft.Extensions.DependencyInjection;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class VaultSubcommandTest : IClassFixture<LpFixture>
{
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;

    public VaultSubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task RemovingAnUnknownVaultIsAnError()
    {
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand($"remove-vault {this.name}", TestContext.Current.CancellationToken);
        Assert.Contains($"[ERR {nameof(RemoveVaultSubcommand)}] {HashedString.Get(Hashed.Vault.NotFound, this.name)}", await this.fixture.ReadLog());
    }
}
