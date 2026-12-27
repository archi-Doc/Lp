// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using CrystalData;
using Lp;
using Lp.Net;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.MergerClient;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Packet;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="PingSubcommand"/>, <see cref="PunchSubcommand"/>, <see cref="GetNodeInformationSubcommand"/>, <see cref="GetNetNodeSubcommand"/>, <see cref="ShowOwnNetNodeSubcommand"/>, <see cref="InfoCommand"/> and the connection to a merger: cancellation, failures, and the removal of control characters from a received name.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class NetSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{// The commands that send a request to another node
    private const string UnsafeName = "\u001b[2J\r\nNode"; // An escape sequence could clear the screen, and a line break could imitate another line of the log.
    private const string SafeName = "[2JNode";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly LpNetworkFixture fixture;
    private readonly NetNode clientNode;
    private readonly UdpClient silentSocket = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly NetNode silentNode; // Never answers.
    private readonly LocalAddressScope localAddresses = new();
    private readonly NetTerminal netTerminal; // Of the commands
    private readonly PacketTerminal packetTerminal;
    private readonly long retransmissionTimeout;
    private readonly TimeSpan packetTransmissionTimeout;

    public NetSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.clientNode = new(new NetAddress(IPAddress.Loopback, (ushort)fixture.Client.Port), fixture.Client.NodePublicKey);
        this.silentNode = new(new NetAddress(IPAddress.Loopback, (ushort)((IPEndPoint)this.silentSocket.Client.LocalEndPoint!).Port), Alternative.PublicKey);
        this.netTerminal = fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetTerminal;
        this.packetTerminal = this.netTerminal.PacketTerminal;
        this.retransmissionTimeout = this.packetTerminal.RetransmissionTimeoutMics;
        this.packetTransmissionTimeout = this.netTerminal.PacketTransmissionTimeout;
    }

    public void Dispose()
    {
        this.localAddresses.Dispose();
        this.packetTerminal.RetransmissionTimeoutMics = this.retransmissionTimeout;
        SetPacketTransmissionTimeout(this.netTerminal, this.packetTransmissionTimeout);
        this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetStats.Reset();
        this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetBase>().AllowUnsafeConnection = false;
        this.silentSocket.Dispose();
    }

    [Fact]
    public async Task PunchDoesNotIgnoreAnInvalidRelay()
    {
        var log = await this.Execute<PunchSubcommand>(x => x.Execute(new() { DestinationNode = this.silentNode.ToString(), RelayNode = "typo", }, [], TestContext.Current.CancellationToken));
        Assert.Contains("Could not parse: typo", log);
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.NoOwnAddress), log); // Ends before it needs its own address.
    }

    [Theory]
    [InlineData("ping typo")]
    [InlineData("get-netnode typo")]
    [InlineData("punch typo")]
    public async Task ATextThatIsNotANodeIsReported(string command)
        => Assert.EndsWith("Could not parse: typo", await this.fixture.ReadLog(() => this.fixture.Subcommand(command)));

    [Fact]
    public async Task APunchNeedsTheOwnAddress()
    {
        var netUnit = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        netUnit.NetStats.Reset();
        var log = await this.Punch(this.clientNode);
        Assert.EndsWith($"[ERR {nameof(PunchSubcommand)}] {HashedString.Get(Hashed.Error.NoOwnAddress)}", log);

        var ownAddress = new NetAddress(IPAddress.Parse("8.8.8.8"), (ushort)netUnit.NetTerminal.Port);
        netUnit.NetStats.ReportEndpoint(new(IPAddress.Parse("8.8.8.8"), ownAddress.Port));
        netUnit.NetStats.SetOwnNetNodeForTest(ownAddress, netUnit.NetTerminal.NodePublicKey); // The packets to this address are sent to the loopback address.
        log = await this.Punch(this.clientNode); // The client answers to the own address.
        Assert.Contains($"[INF {nameof(PunchSubcommand)}] (Success,", log);
    }

    [Fact]
    public async Task APunchCanBeSentThroughARelay()
    {
        var netUnit = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        netUnit.NetStats.ReportEndpoint(new(IPAddress.Parse("8.8.8.8"), netUnit.NetTerminal.Port));
        using var relay = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var source = new CancellationTokenSource();
        await this.Execute<PunchSubcommand>(async x =>
        {
            var options = new PunchOptions() { DestinationNode = this.clientNode.ToString(), RelayNode = relay.Client.LocalEndPoint!.ToString()!, };
            var task = x.Execute(options, [], source.Token);
            var datagram = await relay.ReceiveAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            source.Cancel();
            await task;

            // The destination forwards the request, and the relay is to answer to the own address.
            const int HeaderLength = 18; // PacketHeader.Length
            Assert.True(TinyhandSerializer.TryDeserialize<PunchPacket>(datagram.Buffer.AsSpan(HeaderLength), out var packet));
            Assert.False(packet.RelayEndpoint.IsValid);
            Assert.Equal(netUnit.NetTerminal.Port, packet.DestinationEndpoint.EndPoint?.Port);
        });
    }

    [Fact]
    public async Task TheNodeOfAnAddressIsRequested()
    {
        var clientBase = this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetBase>();
        clientBase.AllowUnsafeConnection = true; // A node does not reveal its public key by default.
        var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"get-netnode {this.clientNode.Address}"));
        Assert.EndsWith($"[INF {nameof(GetNetNodeSubcommand)}] {this.clientNode}", log);

        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"get-netnode {this.silentNode.Address}"));
        Assert.EndsWith($"[ERR {nameof(GetNetNodeSubcommand)}] {HashedString.Get(Hashed.Error.Connect, this.silentNode.Address.ToString())}", log);
    }

    [Fact]
    public async Task TheOwnNodeIsShown()
    {
        var netUnit = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        var address = IPAddress.Parse("1.1.1.1");
        netUnit.NetStats.ReportEndpoint(new(address, netUnit.NetTerminal.Port));
        var node = new NetNode(new NetAddress(address, (ushort)netUnit.NetTerminal.Port), netUnit.NetTerminal.NodePublicKey);
        var ui = new ScriptedUserInterfaceService();
        await this.Execute<ShowOwnNetNodeSubcommand>(x => x.Execute([], TestContext.Current.CancellationToken), ui);
        Assert.EndsWith($": {node}", Assert.Single(ui.Lines));
    }

    [Fact]
    public async Task ACanceledPingEndsWithoutWaitingForTheResponse()
    {
        using var source = new CancellationTokenSource();
        this.SetLongTimeouts();
        var log = await this.Execute<PingSubcommand>(x => Cancel(x.Execute(new() { Node = this.silentNode.Address.ToString(), }, [], source.Token), source).WaitAsync(Timeout));
        Assert.EndsWith($"[INF {nameof(PingSubcommand)}] Ping: {this.silentNode.Address}", log); // Not a failure
    }

    [Fact]
    public async Task ACanceledPunchEndsWithoutWaitingForTheResponse()
    {
        var netStats = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetStats;
        netStats.ReportEndpoint(new(IPAddress.Parse("8.8.8.8"), 50_000)); // The own address
        using var source = new CancellationTokenSource();
        this.SetLongTimeouts();
        var log = await this.Execute<PunchSubcommand>(x => Cancel(x.Execute(new() { DestinationNode = this.silentNode.ToString(), }, [], source.Token), source).WaitAsync(Timeout));
        Assert.Empty(log);
    }

    [Fact]
    public async Task ACanceledConnectionToAMergerIsNotAFailure()
    {
        var ui = new ScriptedUserInterfaceService();
        var seedKey = SeedKey.NewSignature();
        var credentialEvidence = new CredentialEvidence(new(seedKey.GetSignaturePublicKey(), CredentialKind.Merger, new MergerState() { NetNode = this.silentNode, }));
        var lpService = ActivatorUtilities.CreateInstance<LpService>(this.fixture.ServiceProvider, ui);
        using var source = new CancellationTokenSource();
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(100); // The token is only checked after the attempt to connect.
        using var result = await Cancel(lpService.ConnectAndAuthenticate<IMergerService>(credentialEvidence, seedKey, default, source.Token), source);
        Assert.Equal(NetResult.Canceled, result.Result);
        Assert.Empty(ui.Lines);
    }

    [Fact]
    public async Task ACanceledAuthenticationOfAnOwnerIsNotAFailure()
    {// The merger does not know the owner.
        this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IMergerService>();
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        var count = 0;
        proxy.OnForward = () =>
        {
            if (Interlocked.Increment(ref count) == 3)
            {// The first two packets establish the connection, and the third one contains the token.
                source.Cancel();
            }
        };

        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey);
        var seedKey = SeedKey.NewSignature();
        var credentialEvidence = new CredentialEvidence(new(seedKey.GetSignaturePublicKey(), CredentialKind.Merger, new MergerState() { NetNode = node, }));
        var lpService = ActivatorUtilities.CreateInstance<LpService>(this.fixture.ServiceProvider, this.fixture.Client);
        using var result = await lpService.ConnectAndAuthenticate<IMergerService>(credentialEvidence, seedKey, new Credit(default, [seedKey.GetSignaturePublicKey()]), source.Token);
        Assert.True(source.IsCancellationRequested);
        Assert.Equal(NetResult.Canceled, result.Result);
    }

    [Fact]
    public async Task AFailedRequestForTheNodeInformationIsReported()
    {
        var ui = new ScriptedUserInterfaceService();
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        var log = await this.GetNodeInformation(this.silentNode, ui);
        Assert.Contains($"[ERR GetNodeInformationSubcommand] {HashedString.Get(Hashed.Error.Connect, this.silentNode.ToString())}", log);

        var services = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services;
        Assert.True(services.DisableService<IBasalService>());
        try
        {// The connection succeeds, but the request does not. A connection of another test would still have the service, but the command prefers this one, which is open.
            using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
            Assert.NotNull(connection);
            log = await this.GetNodeInformation(this.fixture.ServerNode, ui, this.fixture.Client);
        }
        finally
        {
            services.EnableNetService<IBasalService>();
        }

        Assert.Contains($"[ERR GetNodeInformationSubcommand] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
        Assert.Empty(ui.Lines);
    }

    [Fact]
    public async Task ACanceledRequestForTheNodeInformationIsNotAFailure()
    {
        using var source = new CancellationTokenSource();
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10); // The token is only checked after the attempt to connect.
        var log = await this.Execute<GetNodeInformationSubcommand>(x => Cancel(x.Execute([this.silentNode.ToString()], source.Token), source));
        Assert.Empty(log);
    }

    [Fact]
    public async Task ARequestThatIsCanceledWhileTheNodeAnswersIsNotAFailure()
    {
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey);
        var services = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services;
        Assert.True(services.DisableService<IBasalService>()); // The request fails.
        try
        {
            using var connection = await this.fixture.Client.Connect(node, Connection.ConnectMode.NoReuse);
            Assert.NotNull(connection);
            proxy.OnForward = source.Cancel; // The command uses the open connection, so the first packet is its request.
            Assert.Empty(await this.Execute<GetNodeInformationSubcommand>(x => x.Execute([node.ToString()], source.Token), this.fixture.Client));
            Assert.True(source.IsCancellationRequested);
        }
        finally
        {
            services.EnableNetService<IBasalService>();
        }
    }

    [Fact]
    public async Task ACanceledRequestForTheNodeOfAnAddressIsNotAFailure()
    {
        using var source = new CancellationTokenSource();
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10); // The token is only checked after the request.
        var log = await this.Execute<GetNetNodeSubcommand>(x => Cancel(x.Execute(new() { Address = this.silentNode.Address.ToString(), }, [], source.Token), source));
        Assert.Empty(log);
    }

    [Fact]
    public async Task ARestartThatIsCanceledWhileTheRunnerIsRequestedIsNotAFailure()
    {
        using var source = new CancellationTokenSource();
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        var log = await this.Execute<RestartRemoteContainerSubcommand>(x => Cancel(x.Execute(new() { RunnerNode = this.silentNode.Address.ToString(), }, [], source.Token), source));
        Assert.Empty(log);
    }

    [Fact]
    public async Task TheInformationOfANodeIsShownAsOneShortLine()
    {
        this.fixture.ClientContext.ServiceProvider.GetRequiredService<LpBase>().Initialize(this.fixture.DataDirectory, new() { NodeName = UnsafeName + new string('a', 5_000), }, false, string.Empty);
        var ui = new ScriptedUserInterfaceService();
        await this.GetNodeInformation(this.clientNode, ui);
        Assert.Equal(SafeName + new string('a', GetNodeInformationSubcommand.MaxTextLength - SafeName.Length), Assert.Single(ui.Lines));
    }

    [Fact]
    public async Task TheNameInAPingResponseHasNoControlCharacters()
    {
        this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetBase>().NetOptions.NodeName = UnsafeName;
        var log = await this.Execute<PingSubcommand>(x => x.Execute(new() { Node = this.clientNode.Address.ToString(), }, [], TestContext.Current.CancellationToken));
        Assert.Contains($"[INF PingSubcommand] {SafeName}", log);
        Assert.DoesNotContain(UnsafeName, log);
    }

    [Fact]
    public async Task TheNameOfAMergerHasNoControlCharacters()
    {
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        merger.Initialize(this.fixture.ServiceProvider.GetRequiredService<CrystalControl>(), SeedKey.NewSignature());
        merger.Configuration!.Name = UnsafeName;
        this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IMergerService>();

        using var robustConnection = this.fixture.CreateRobustConnection(null);
        var session = ActivatorUtilities.CreateInstance<NestedCommand>(this.fixture.ServiceProvider);
        session.RobustConnection = robustConnection;
        var log = await this.Execute<InfoCommand>(x => x.Execute([], TestContext.Current.CancellationToken), session);
        Assert.Contains($"[INF InfoCommand] {SafeName}", log);
        Assert.DoesNotContain(UnsafeName, log);
    }

    private static TTask Cancel<TTask>(TTask task, CancellationTokenSource source)
        where TTask : Task
    {// The method has returned the task, so it is waiting for the response.
        source.Cancel();
        return task;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_PacketTransmissionTimeout")]
    private static extern void SetPacketTransmissionTimeout(NetTerminal netTerminal, TimeSpan value);

    private void SetLongTimeouts()
    {// A command that does not observe its token waits longer than the test.
        this.packetTerminal.RetransmissionTimeoutMics = Mics.FromMinutes(1);
        SetPacketTransmissionTimeout(this.netTerminal, TimeSpan.FromMinutes(1));
    }

    private Task<string> Punch(NetNode node)
        => this.Execute<PunchSubcommand>(x => x.Execute(new() { DestinationNode = node.ToString(), }, [], TestContext.Current.CancellationToken));

    private Task<string> GetNodeInformation(NetNode node, params object[] parameters)
        => this.Execute<GetNodeInformationSubcommand>(x => x.Execute([node.ToString()], TestContext.Current.CancellationToken), parameters);

    private Task<string> Execute<TCommand>(Func<TCommand, Task> execute, params object[] parameters)
        => this.fixture.ReadLog(() => execute(ActivatorUtilities.CreateInstance<TCommand>(this.fixture.ServiceProvider, parameters)));
}
