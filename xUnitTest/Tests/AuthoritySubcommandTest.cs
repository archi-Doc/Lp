// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.Subcommands.AuthorityCommand;
using Microsoft.Extensions.DependencyInjection;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class AuthoritySubcommandTest : IClassFixture<LpFixture>
{
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;
    private readonly AuthorityControl authorityControl;

    public AuthoritySubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.authorityControl = fixture.ServiceProvider.GetRequiredService<AuthorityControl>();
    }

    [Fact]
    public async Task SpacesAroundTheSeedphraseAreIgnored()
    {
        var phrase = Seedphrase.Create();
        await this.Subcommand($"new-authority -name {this.name} -seedphrase \"\"\"\n{phrase}\n\"\"\"");

        var authority = await this.authorityControl.GetAuthority(this.name, string.Empty, TestContext.Current.CancellationToken);
        Assert.NotNull(authority);
        Assert.Equal(new Authority(Seedphrase.TryGetSeed(phrase), AuthorityLifecycle.Application, 0).GetSignaturePublicKey(), authority.GetSignaturePublicKey());
    }

    [Fact]
    public async Task AnUnknownOrExistingNameIsAnError()
    {
        await this.Subcommand($"change-authority-password {this.name}");
        await this.Subcommand($"new-authority {this.name}");
        await this.Subcommand($"new-authority {this.name}");

        var log = await this.fixture.ReadLog();
        Assert.Contains($"[ERR {nameof(ChangeAuthorityPasswordSubcommand)}] {HashedString.Get(Hashed.Authority.NotFound, this.name)}", log);
        Assert.Contains($"[ERR {nameof(NewAuthoritySubcommand)}] {HashedString.Get(Hashed.Authority.AlreadyExists, this.name)}", log);
    }

    private Task Subcommand(string subcommand)
        => this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand(subcommand, TestContext.Current.CancellationToken);
}
