// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Subcommands.MergerRemote;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class MergerSubcommandTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;
    private readonly Merger merger;

    public MergerSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.merger = fixture.ServiceProvider.GetRequiredService<Merger>();
        if (!this.merger.Initialized)
        {
            this.merger.Initialize(fixture.ServiceProvider.GetRequiredService<CrystalControl>(), SeedKey.NewSignature());
        }

        fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IMergerAdministration>();
    }

    [Fact]
    public async Task TheMergerKeyIsShownOnlyIfItIsReceived()
    {
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        var nestedCommand = scope.ServiceProvider.GetRequiredService<NestedCommand>();
        var command = scope.ServiceProvider.GetRequiredService<ShowMergerKeySubcommand>();

        using (nestedCommand.RobustConnection = this.Create(async x => true))
        {// Not authenticated, so the server does not return the key.
            await command.Execute([], TestContext.Current.CancellationToken);
            var log = await this.fixture.ReadLog();
            Assert.DoesNotContain("(*)", log);
            Assert.Contains($"[ERR {nameof(ShowMergerKeySubcommand)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
        }

        using (nestedCommand.RobustConnection = this.Create(async x => (await x.GetService<IMergerAdministration>().Authenticate(AuthenticationToken.CreateAndSign(this.fixture.RemoteSeedKey, x))).IsSuccess))
        {
            await command.Execute([], TestContext.Current.CancellationToken);
            Assert.Contains($"[INF {nameof(ShowMergerKeySubcommand)}] {this.merger.PublicKey}", await this.fixture.ReadLog());
        }
    }

    [Fact]
    public async Task TheReasonOfAFailedAuthenticationIsLogged()
    {
        var services = this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        var logger = this.fixture.ServiceProvider.GetRequiredService<ILogger<Command>>();

        using (var robustConnection = this.Create(x => Command.Authenticate(x, this.fixture.RemoteSeedKey, logger)))
        {
            Assert.NotNull(await robustConnection.Get());
        }

        await Fail(SeedKey.NewSignature(), NetResult.NotAuthenticated);

        services.DisableService<IMergerAdministration>();
        await Fail(this.fixture.RemoteSeedKey, NetResult.NoNetService);
        services.EnableNetService<IMergerAdministration>();

        async Task Fail(SeedKey seedKey, NetResult result)
        {
            var expected = $"[ERR {nameof(Command)}] {HashedString.FromEnum(result)}";
            Assert.DoesNotContain(expected, await this.fixture.ReadLog());
            using var robustConnection = this.Create(x => Command.Authenticate(x, seedKey, logger));
            Assert.Null(await robustConnection.Get());
            Assert.Contains(expected, await this.fixture.ReadLog());
        }
    }

    private RobustConnection Create(RobustConnection.AuthenticationDelegate authenticationDelegate)
        => new RobustConnection.Factory(this.fixture.Client).Create(this.fixture.ServerNode, authenticationDelegate);
}
