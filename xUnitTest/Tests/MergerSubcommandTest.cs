// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Security.Cryptography;
using Arc.Threading;
using Arc.Unit;
using CrystalData;
using Lp;
using Lp.NetServices;
using Lp.Services;
using Lp.Subcommands.MergerRemote;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;
using MergerClient = Lp.Subcommands.MergerClient;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="ShowMergerKeySubcommand"/>, the network services of a merger, and the sessions of its administrator (<see cref="Command"/>) and of a client (<see cref="MergerClient.Command"/>): they require an authentication, and a failure is reported with its reason.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class MergerSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{
    private readonly LpNetworkFixture fixture;
    private readonly Merger merger;
    private readonly LocalAddressScope localAddresses = new();
    private readonly ScriptedUserInterfaceService ui = new();

    private CommandOptions AdministratorOptions => new() { Node = this.fixture.ServerNode.ToString(), Code = this.fixture.RemoteSeedKey.UnsafeToString(), };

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

    public void Dispose()
        => this.localAddresses.Dispose();

    [Fact]
    public async Task TheMergerKeyIsShownOnlyIfItIsReceived()
    {
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        var nestedCommand = scope.ServiceProvider.GetRequiredService<NestedCommand>();
        var command = scope.ServiceProvider.GetRequiredService<ShowMergerKeySubcommand>();

        using (nestedCommand.RobustConnection = this.fixture.CreateRobustConnection(async (x, _) => true))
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

        Task<bool> CancelAndAuthenticate(ClientConnection connection, CancellationToken cancellationToken)
        {
            source.Cancel();
            return this.Authenticate(connection, cancellationToken);
        }
    }

    [Fact]
    public async Task ACreditThatIsNotCreatedIsAnError()
    {
        var log = await this.CreateCredit(this.NewCreditIdentity(), async (x, _) => true, TestContext.Current.CancellationToken);
        Assert.EndsWith($"[ERR {nameof(CreateCreditSubcommand)}] {T3csResult.NotAuthenticated}", log);
    }

    [Fact]
    public async Task TheReasonOfAFailedAuthenticationIsLogged()
    {
        var services = this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        var logger = this.fixture.ServiceProvider.GetRequiredService<ILogger<Command>>();

        using (var robustConnection = this.fixture.CreateRobustConnection((x, token) => Command.Authenticate(x, this.fixture.RemoteSeedKey, logger, token)))
        {
            Assert.NotNull(await robustConnection.Get(TestContext.Current.CancellationToken));
        }

        await Fail(SeedKey.NewSignature(), NetResult.NotAuthenticated);

        services.DisableService<IMergerAdministration>();
        await Fail(this.fixture.RemoteSeedKey, NetResult.NoNetService);
        services.EnableNetService<IMergerAdministration>();

        async Task Fail(SeedKey seedKey, NetResult result)
        {
            using var robustConnection = this.fixture.CreateRobustConnection((x, token) => Command.Authenticate(x, seedKey, logger, token));
            var log = await this.fixture.ReadLog(async () => Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken)));
            Assert.Contains($"[ERR {nameof(Command)}] {HashedString.FromEnum(result)}", log);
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

    [Fact]
    public async Task AnAdministratorCreatesACredit()
    {
        var creditIdentity = new CreditIdentity(default, SeedKey.NewSignature().GetSignaturePublicKey(), [this.merger.PublicKey]);
        var command = $"create-credit {StringHelper.SerializeToString(creditIdentity)}";
        var log = await this.Run<Command>((x, token) => x.Execute(this.AdministratorOptions, [], token), "create-credit", "create-credit typo", command, command, "exit");

        Assert.Equal(2, this.ui.Lines.Count(x => x == HashedString.Get(Hashed.Subcommands.InvalidCreditIdentity)));
        Assert.Equal(["Success", "AlreadyExists"], log.Split($"{nameof(CreateCreditSubcommand)}] ").Skip(1).Select(x => x.Split('\r', '\n')[0]));
        Assert.Equal(creditIdentity, (await this.merger.GetEquityCredit(creditIdentity.ToCredit()!))?.CreditIdentity);
    }

    [Fact]
    public async Task AnAdministratorNeedsANodeAndItsKey()
    {
        var log = await this.Run<Command>((x, token) => x.Execute(this.AdministratorOptions with { Node = "typo", }, [], token));
        Assert.Contains("Could not parse: typo", log);

        await this.Run<Command>((x, token) => x.Execute(this.AdministratorOptions with { Code = "unknown", }, [], token));
        Assert.Contains(HashedString.Get(Hashed.Error.NoPrivateKey), this.ui.Lines);

        log = await this.Run<Command>((x, token) => x.Execute(this.AdministratorOptions with { Code = SeedKey.NewSignature().UnsafeToString(), }, [], token));
        Assert.Contains($"[ERR {nameof(Command)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
        Assert.Empty(this.ui.InputTokens); // No session has started.
    }

    [Theory]
    [InlineData(true)] // The connection fails after the cancellation. This is not reported.
    [InlineData(false)]
    public async Task ACanceledConnectionOfAnAdministratorEndsWithoutAnAuthentication(bool cut)
    {
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        proxy.OnForward = () =>
        {
            source.Cancel();
            if (cut)
            {
                proxy.Cut();
            }
        };

        var packetTerminal = this.fixture.Client.PacketTerminal;
        var retransmissionTimeout = packetTerminal.RetransmissionTimeoutMics;
        packetTerminal.RetransmissionTimeoutMics = cut ? Mics.FromMilliseconds(10) : retransmissionTimeout;
        try
        {// The server would refuse the key, which is logged as an error.
            var options = new CommandOptions() { Node = this.GetNode(proxy).ToString(), Code = SeedKey.NewSignature().UnsafeToString(), };
            Assert.Empty(await this.Run<Command>((x, _) => x.Execute(options, [], source.Token)));
            Assert.True(source.IsCancellationRequested);
        }
        finally
        {
            packetTerminal.RetransmissionTimeoutMics = retransmissionTimeout;
        }
    }

    [Fact]
    public async Task AnAuthenticationThatIsCanceledIsNotAFailure()
    {
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        var count = 0;
        proxy.OnForward = () =>
        {
            if (Interlocked.Increment(ref count) == 3)
            {// The first two packets establish the connection, and the third one contains the token. The server refuses its key.
                source.Cancel();
            }
        };

        var options = new CommandOptions() { Node = this.GetNode(proxy).ToString(), Code = SeedKey.NewSignature().UnsafeToString(), };
        Assert.Empty(await this.Run<Command>((x, _) => x.Execute(options, [], source.Token)));
        Assert.True(source.IsCancellationRequested);
    }

    [Fact]
    public async Task ACanceledCommandOfTheSessionIsNotAFailureWhenItAuthenticatesAgain()
    {
        var netServices = this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        var options = this.AdministratorOptions with { Node = this.GetNode(proxy).ToString(), };
        var commands = 0;
        var packets = 0;
        try
        {
            var log = await this.Run<Command>((x, token) => x.Execute(options, [], token), EnterLine);
            Assert.Contains(HashedString.Get(Hashed.Dialog.Canceled), this.ui.Lines);
            Assert.DoesNotContain("[ERR", log);
        }
        finally
        {
            netServices.EnableNetService<IMergerAdministration>();
        }

        string? EnterLine(IServiceProvider serviceProvider)
        {
            if (++commands > 1)
            {
                return "exit";
            }

            // The connection of the session is lost, and the server refuses the next one.
            var robustConnection = serviceProvider.GetRequiredService<NestedCommand>().RobustConnection!;
            robustConnection.DurationToSuppressReconnection = 0;
            proxy.OnForward = () => Interlocked.Increment(ref packets);
            robustConnection.Dispose();
            Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref packets) > 0, TimeSpan.FromSeconds(20))); // The end of the connection
            netServices.DisableService<IMergerAdministration>();

            packets = 0;
            var stack = serviceProvider.GetRequiredService<ExecutionStack>();
            proxy.OnForward = () =>
            {
                if (Interlocked.Increment(ref packets) == 3)
                {// The first two packets establish the connection, and the third one contains the token.
                    stack.LastCore!.SendSignal(ExecutionSignal.Cancel);
                }
            };

            return "show-merger-key";
        }
    }

    [Fact]
    public async Task ARequestThatIsCanceledIsNotAFailure()
    {
        this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.DisableService<IMergerService>();
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await Cancel(x => services.GetRequiredService<NestedCommand>().RobustConnection = x, x => services.GetRequiredService<ShowMergerKeySubcommand>().Execute([], x)); // Not authenticated
        await Cancel(x => services.GetRequiredService<MergerClient.NestedCommand>().RobustConnection = x, x => services.GetRequiredService<MergerClient.InfoCommand>().Execute([], x)); // No service

        async Task Cancel(Action<RobustConnection> setConnection, Func<CancellationToken, Task> execute)
        {// The server cannot fulfill the request, and the user cancels before the response.
            using var source = new CancellationTokenSource();
            using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
            using var robustConnection = new RobustConnection.Factory(this.fixture.Client).Create(this.GetNode(proxy), async (_, _) =>
            {// The connection exists, so the next packet is the request.
                proxy.OnForward = source.Cancel;
                return true;
            });

            setConnection(robustConnection);
            Assert.DoesNotContain("[ERR", await this.fixture.ReadLog(() => execute(source.Token)));
            Assert.True(source.IsCancellationRequested);
        }
    }

    [Fact]
    public async Task AClientNeedsANodeAndAnAuthority()
    {
        this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IMergerService>();
        this.fixture.ServiceProvider.GetRequiredService<AuthorityControl>().NewAuthority("client", string.Empty, NewAuthority());
        var options = new MergerClient.Command.Options() { Node = this.fixture.ServerNode.ToString(), Authority = "client", };

        var log = await this.Run<MergerClient.Command>((x, token) => x.Execute(options with { Node = "typo", }, [], token));
        Assert.Contains("Could not parse: typo", log);

        log = await this.Run<MergerClient.Command>((x, token) => x.Execute(options with { Authority = "unknown", }, [], token));
        Assert.Contains($"[ERR {nameof(MergerClient.Command)}] {HashedString.Get(Hashed.Authority.NotFound, "unknown")}", log);
        Assert.Empty(this.ui.InputTokens); // No session has started.

        log = await this.Run<MergerClient.Command>((x, token) => x.Execute(options, [], token), "info", "create-credit", "exit");
        Assert.Contains($"[INF {nameof(MergerClient.InfoCommand)}] {this.merger.GetName()}", log);
        Assert.Contains($"{nameof(MergerClient.CreateCreditCommand)}] ", log);
        Assert.DoesNotContain(nameof(T3csResult.NotAuthenticated), log); // The session uses the key of the authority.
    }

    [Fact]
    public async Task ACreditIsRequestedWithTheKeyOfTheAuthority()
    {
        this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IMergerService>();
        Assert.DoesNotContain(nameof(T3csResult.NotAuthenticated), await CreateCredit(x => x));
        Assert.Contains($"[ERR {nameof(MergerClient.CreateCreditCommand)}] Result: {nameof(T3csResult.NotAuthenticated)}", await CreateCredit(x => NewAuthority()));

        async Task<string> CreateCredit(Func<Authority, Authority> getAuthorityOfTheConnection)
        {
            await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<MergerClient.NestedCommand>();
            session.Authority = NewAuthority();
            var authority = getAuthorityOfTheConnection(session.Authority);
            using var robustConnection = session.RobustConnection = this.fixture.CreateRobustConnection((x, _) => NetsphereHelper.SetAuthenticationToken(x, authority));
            return await this.fixture.ReadLog(() => scope.ServiceProvider.GetRequiredService<MergerClient.CreateCreditCommand>().Execute(new(), [], TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task MissingInformationOfAMergerIsAnError()
    {
        this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.DisableService<IMergerService>();
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        using var robustConnection = scope.ServiceProvider.GetRequiredService<MergerClient.NestedCommand>().RobustConnection = this.fixture.CreateRobustConnection(null);
        var log = await this.fixture.ReadLog(() => scope.ServiceProvider.GetRequiredService<MergerClient.InfoCommand>().Execute([], TestContext.Current.CancellationToken));
        Assert.Contains($"[ERR {nameof(MergerClient.InfoCommand)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
    }

    private static Authority NewAuthority()
        => new(RandomNumberGenerator.GetBytes(32), AuthorityLifecycle.Application, 0);

    private async Task<string> Run<TCommand>(Func<TCommand, CancellationToken, Task> execute, params string[] lines)
    {
        var queue = new Queue<string>(lines);
        var log = await this.Run(execute, _ => queue.TryDequeue(out var line) ? line : null);
        Assert.Empty(queue);
        return log;
    }

    private async Task<string> Run<TCommand>(Func<TCommand, CancellationToken, Task> execute, Func<IServiceProvider, string?> enterLine)
    {// The client executes the command, and the user enters the lines in its session. Returns the log.
        await using var scope = this.fixture.ServiceProvider.CreateAsyncScope();
        this.ui.LineSource = () => enterLine(scope.ServiceProvider);
        var root = this.fixture.Context.ExecutionRoot;
        var stack = scope.ServiceProvider.GetRequiredService<ExecutionStack>();
        using var group = stack.PushNew(root);
        var receiver = new RemoteUserInterfaceReceiverAgent(root, stack, this.ui, new()) { Id = group.Id, OutputPrefix = string.Empty, };
        scope.ServiceProvider.GetRequiredService<UserInterfaceServiceContext>().InitializeRemote(receiver); // The session gets the user interface from its scope.
        var command = ActivatorUtilities.CreateInstance<TCommand>(scope.ServiceProvider, new RobustConnection.Factory(this.fixture.Client));
        var log = await this.fixture.ReadLog(() => execute(command, group.CancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        await ((RemoteUserInterfaceService)scope.ServiceProvider.GetRequiredService<IUserInterfaceService>()).Flush();

        Assert.NotEqual(true, scope.ServiceProvider.GetRequiredService<NestedCommand>().RobustConnection?.IsConnected); // Closed at the end of the session.
        Assert.NotEqual(true, scope.ServiceProvider.GetRequiredService<MergerClient.NestedCommand>().RobustConnection?.IsConnected);
        return log;
    }

    private NetNode GetNode(UdpProxy proxy)
        => new(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey);

    private CreditIdentity NewCreditIdentity()
        => new(default, SeedKey.NewSignature().GetSignaturePublicKey(), [this.merger.PublicKey]);

    private async Task<bool> Authenticate(ClientConnection connection, CancellationToken cancellationToken)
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
