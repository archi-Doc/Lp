// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.Services;
using Lp.Subcommands.Relay;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Relay;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="AddCertificateRelaySubcommand"/> and the commands that show the relays: relays are added to the outgoing and the incoming circuit until the circuit is full, and a relay that is not added is reported.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class AddCertificateRelayTest : IClassFixture<LpFixture>, IAsyncLifetime
{
    private sealed class FullRelayControl : CertificateRelayControl, IRelayControl
    {
        int IRelayControl.MaxRelayExchanges => 0;
    }

    private readonly LpFixture fixture;
    private readonly IServiceProvider serviceProvider;
    private readonly ScriptedUserInterfaceService ui = new();
    private readonly SeedKey seedKey = SeedKey.NewSignature();
    private readonly List<NetUnit.Product> products = new();
    private readonly LocalAddressScope localAddresses = new();

    public AddCertificateRelayTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.serviceProvider = fixture.ServiceProvider;
    }

    public ValueTask InitializeAsync()
        => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        this.localAddresses.Dispose();
        foreach (var x in this.products)
        {
            await x.Terminate();
            var root = x.Context.ExecutionRoot;
            root.RequestTermination(TerminationOptions.IncludeIndependent);
            await root.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent);
        }
    }

    [Fact]
    public async Task RelaysCanBeAddedToBothCircuits()
    {
        var terminal = await this.CreateNode();
        var relay1 = await this.CreateNode();
        var relay2 = await this.CreateNode();
        var relay3 = await this.CreateNode();

        await this.AddRelay(terminal, relay1, false);
        Assert.Equal("AddRelay: Success", this.ui.Lines.First(x => x.StartsWith("AddRelay")));
        await this.AddRelay(terminal, relay2, false); // Through the first relay
        Assert.Equal(2, terminal.OutgoingCircuit.NumberOfRelays);
        await this.AddRelay(terminal, relay3, true);
        Assert.Equal(1, terminal.IncomingCircuit.NumberOfRelays);
        Assert.Equal(3, this.ui.Lines.Count(x => x == "AddRelay: Success"));

        // The node assigns no exchange if the circuit is full.
        await this.AddRelay(terminal, relay1, true);
        Assert.Equal("AddRelay: SerialRelayLimit", this.ui.Lines.Last());
        Assert.Equal(1, terminal.IncomingCircuit.NumberOfRelays);
        Assert.All([relay1, relay2, relay3], x => Assert.Equal(1, x.RelayAgent.NumberOfExchanges));
    }

    [Fact]
    public async Task TheRelaysAreShownOnBothSides()
    {
        var terminal = await this.CreateNode();
        var outgoingRelay = await this.CreateNode();
        var incomingRelay = await this.CreateNode(); // Another node, so that the circuits can be told apart
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(["Relay information", $"Relay control: {nameof(CertificateRelayControl)}"], await ShowCircuit(terminal));

        await this.AddRelay(terminal, outgoingRelay, false);
        await this.AddRelay(terminal, incomingRelay, true);
        Assert.Collection(
            (await ShowCircuit(terminal)).Skip(2),
            x => Assert.Equal("Incoming relay circuit (Client): ", x),
            x => Assert.Contains($"127.0.0.1:{incomingRelay.Port}", x),
            x => Assert.Equal("Outgoing relay circuit (Client): ", x),
            x => Assert.Contains($"127.0.0.1:{outgoingRelay.Port}", x));

        var lines = await Show(() => this.Create<ShowIncomingRelaySubcommand>(terminal).Execute([], token));
        Assert.Contains($"127.0.0.1:{incomingRelay.Port}", Assert.Single(lines, x => x.Length > 0)); // Only relays that answer are shown.

        foreach (var relay in new[] { outgoingRelay, incomingRelay, })
        {
            lines = await Show(() => this.Create<ShowRelayExchangeSubcommand>(relay).Execute([], token));
            Assert.Contains($"127.0.0.1:{terminal.Port}", Assert.Single(lines, x => x.Length > 0));
            Assert.Equal(["Relay exchanges (Server): ", .. lines], (await ShowCircuit(relay)).Skip(2));
        }

        Task<string[]> ShowCircuit(NetTerminal netTerminal)
            => Show(() => this.Create<ShowRelayCircuitSubcommand>(netTerminal, netTerminal.RelayControl).Execute([], token));

        async Task<string[]> Show(Func<Task> execute)
        {
            this.ui.Lines.Clear();
            await execute();
            return this.ui.Lines.ToArray();
        }
    }

    [Fact]
    public async Task ARelayThatIsNotAddedIsReported()
    {
        var terminal = await this.CreateNode();
        var relay = await this.CreateNode();

        await this.AddRelay(terminal, relay, false, SeedKey.NewSignature().UnsafeToString());
        Assert.Equal(nameof(NetResult.NotAuthenticated), this.ui.Lines.Last());
        await this.AddRelay(terminal, relay, false, "unknown");
        Assert.Equal(HashedString.Get(Hashed.Error.NoPrivateKey), this.ui.Lines.Last());
        Assert.Equal(0, relay.RelayAgent.NumberOfExchanges);

        await this.AddRelay(terminal, await this.CreateNode<FullRelayControl>(), false);
        Assert.Equal(nameof(RelayResult.RelayExchangeLimit), this.ui.Lines.Last());

        var log = await this.fixture.ReadLog(() => this.AddRelay(terminal, "typo", false, this.seedKey.UnsafeToString()));
        Assert.EndsWith($"[ERR {nameof(AddCertificateRelaySubcommand)}] Could not parse: typo", log);

        using var silentSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var silentNode = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)((IPEndPoint)silentSocket.Client.LocalEndPoint!).Port), Alternative.PublicKey).ToString();
        terminal.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        log = await this.fixture.ReadLog(() => this.AddRelay(terminal, silentNode, false, this.seedKey.UnsafeToString()));
        Assert.EndsWith($"[ERR {nameof(AddCertificateRelaySubcommand)}] {HashedString.Get(Hashed.Error.Connect, silentNode)}", log);
        Assert.Equal(0, terminal.OutgoingCircuit.NumberOfRelays);
    }

    [Fact]
    public async Task ACanceledConnectionToARelayIsNotAFailure()
    {
        using var silentSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var silentNode = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)((IPEndPoint)silentSocket.Client.LocalEndPoint!).Port), Alternative.PublicKey).ToString();
        var terminal = await this.CreateNode();
        terminal.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        using var source = new CancellationTokenSource();
        var log = await this.fixture.ReadLog(() =>
        {
            var task = this.AddRelay(terminal, silentNode, false, this.seedKey.UnsafeToString(), source.Token);
            source.Cancel(); // The attempt to connect has started, and cannot be canceled.
            return task;
        });
        Assert.Empty(log);
    }

    private Task AddRelay(NetTerminal terminal, NetTerminal relay, bool incoming, string? code = null)
        => this.AddRelay(terminal, new NetNode(new NetAddress(IPAddress.Loopback, (ushort)relay.Port), relay.NodePublicKey).ToString(), incoming, code ?? this.seedKey.UnsafeToString());

    private Task AddRelay(NetTerminal terminal, string node, bool incoming, string code, CancellationToken? cancellationToken = null)
        => this.Create<AddCertificateRelaySubcommand>(terminal, this.Create<LpService>(terminal)).Execute(new() { Code = code, RelayNode = node, Incoming = incoming, }, [], cancellationToken ?? TestContext.Current.CancellationToken);

    private T Create<T>(params object[] parameters)
        => ActivatorUtilities.CreateInstance<T>(this.serviceProvider, [this.ui, .. parameters]);

    private Task<NetTerminal> CreateNode()
        => this.CreateNode<CertificateRelayControl>();

    private async Task<NetTerminal> CreateNode<TRelayControl>()
        where TRelayControl : CertificateRelayControl
    {
        var product = new NetUnit.Builder().Configure(context =>
        {
            context.ClearLogOutputResolvers();
            context.Services.AddSingleton<IRelayControl, TRelayControl>();
        }).Build();
        this.products.Add(product);

        await product.Run(new() { EnableServer = true, }, false);
        ((CertificateRelayControl)product.Context.ServiceProvider.GetRequiredService<IRelayControl>()).SetCertificatePublicKey(this.seedKey.GetSignaturePublicKey());
        return product.Context.ServiceProvider.GetRequiredService<NetTerminal>();
    }
}
