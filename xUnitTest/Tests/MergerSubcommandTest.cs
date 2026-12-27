// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.Subcommands.MergerRemote;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="ShowMergerKeySubcommand"/> and the network services of a merger: they require an authentication, and a failure is reported with its reason.
/// </summary>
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

        using (nestedCommand.RobustConnection = this.fixture.CreateRobustConnection(async x => true))
        {// Not authenticated, so the server does not return the key.
            await command.Execute([], TestContext.Current.CancellationToken);
            var log = await this.fixture.ReadLog();
            Assert.DoesNotContain("(*)", log);
            Assert.Contains($"[ERR {nameof(ShowMergerKeySubcommand)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
        }

        using (nestedCommand.RobustConnection = this.fixture.CreateRobustConnection(this.Authenticate))
        {
            await command.Execute([], TestContext.Current.CancellationToken);
            Assert.Contains($"[INF {nameof(ShowMergerKeySubcommand)}] {this.merger.PublicKey}", await this.fixture.ReadLog());
        }
    }

    [Fact]
    public async Task ACommandThatIsCanceledWhileItConnectsDoesNotCreateTheCredit()
    {
        using var source = new CancellationTokenSource();
        var identity = this.NewCreditIdentity();
        await this.CreateCredit(identity, CancelAndAuthenticate, source.Token);
        Assert.True(source.IsCancellationRequested);
        Assert.Null(await this.merger.GetEquityCredit(identity.ToCredit()!));

        var log = await this.CreateCredit(identity, this.Authenticate, TestContext.Current.CancellationToken);
        Assert.EndsWith($"[INF {nameof(CreateCreditSubcommand)}] {T3csResult.Success}", log);
        Assert.NotNull(await this.merger.GetEquityCredit(identity.ToCredit()!));

        Task<bool> CancelAndAuthenticate(ClientConnection connection)
        {
            source.Cancel();
            return this.Authenticate(connection);
        }
    }

    [Fact]
    public async Task ACreditThatIsNotCreatedIsAnError()
    {
        var log = await this.CreateCredit(this.NewCreditIdentity(), async x => true, TestContext.Current.CancellationToken);
        Assert.EndsWith($"[ERR {nameof(CreateCreditSubcommand)}] {T3csResult.NotAuthenticated}", log);
    }

    [Fact]
    public async Task TheReasonOfAFailedAuthenticationIsLogged()
    {
        var services = this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        var logger = this.fixture.ServiceProvider.GetRequiredService<ILogger<Command>>();

        using (var robustConnection = this.fixture.CreateRobustConnection(x => Command.Authenticate(x, this.fixture.RemoteSeedKey, logger)))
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
            using var robustConnection = this.fixture.CreateRobustConnection(x => Command.Authenticate(x, seedKey, logger));
            Assert.Null(await robustConnection.Get());
            Assert.Contains(expected, await this.fixture.ReadLog());
        }
    }

    [Fact]
    public async Task TheDogmaServiceDistinguishesTheReasonOfAFailure()
    {// LpDogmaHelper.TryConnect logs the text of this result. It cannot be called here, because it needs the Lp key.
        var services = this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        Assert.Equal(NetResult.NoNetService, await Authenticate());

        services.EnableNetService<LpDogmaNetService>();
        Assert.Equal(NetResult.NotAuthenticated, await Authenticate());
        services.DisableService<LpDogmaNetService>();

        async Task<NetResult> Authenticate()
        {
            using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
            Assert.NotNull(connection);
            var r = await connection.GetService<LpDogmaNetService>().Authenticate(AuthenticationToken.CreateAndSign(SeedKey.NewSignature(), connection));
            return r.Result;
        }
    }

    [Fact]
    public async Task ARequestForACreditWithoutAProofIsRejected()
    {
        this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IMergerService>();
        using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        var r = await connection.GetService<IMergerService>().CreateCredit(new(default!));
        Assert.Equal(T3csResult.NotAuthenticated, r.Result);
    }

    [Fact]
    public void EveryNetResultHasAText()
        => Assert.All(Enum.GetValues<NetResult>(), x => Assert.NotEqual(HashedString.NotFoundMessage, HashedString.FromEnum(x)));

    private CreditIdentity NewCreditIdentity()
        => new(default, SeedKey.NewSignature().GetSignaturePublicKey(), [this.merger.PublicKey]);

    private async Task<bool> Authenticate(ClientConnection connection)
        => (await connection.GetService<IMergerAdministration>().Authenticate(AuthenticationToken.CreateAndSign(this.fixture.RemoteSeedKey, connection))).IsSuccess;

    private async Task<string> CreateCredit(CreditIdentity creditIdentity, RobustConnection.AuthenticationDelegate authenticate, CancellationToken cancellationToken)
    {// Returns the log of the command.
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        var command = scope.ServiceProvider.GetRequiredService<CreateCreditSubcommand>();
        using var robustConnection = this.fixture.CreateRobustConnection(authenticate);
        scope.ServiceProvider.GetRequiredService<NestedCommand>().RobustConnection = robustConnection;
        return await this.fixture.ReadLog(() => command.Execute([StringHelper.SerializeToString(creditIdentity)], cancellationToken));
    }
}
