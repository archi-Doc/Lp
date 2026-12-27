// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Threading;
using Arc.Unit;
using Lp.Subcommands.Relay;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Relay;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="AddCertificateRelaySubcommand"/>: relays are added to the outgoing and the incoming circuit until the circuit is full.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class AddCertificateRelayTest : IClassFixture<LpFixture>, IAsyncLifetime
{
    private readonly IServiceProvider serviceProvider;
    private readonly ScriptedUserInterfaceService ui = new();
    private readonly SeedKey seedKey = SeedKey.NewSignature();
    private readonly List<NetUnit.Product> products = new();
    private readonly LocalAddressScope localAddresses = new();

    public AddCertificateRelayTest(LpFixture fixture)
    {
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

    private Task AddRelay(NetTerminal terminal, NetTerminal relay, bool incoming)
    {
        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)relay.Port), relay.NodePublicKey);
        var command = ActivatorUtilities.CreateInstance<AddCertificateRelaySubcommand>(this.serviceProvider, this.ui, terminal);
        return command.Execute(new() { Code = this.seedKey.UnsafeToString(), RelayNode = node.ToString(), Incoming = incoming, }, [], TestContext.Current.CancellationToken);
    }

    private async Task<NetTerminal> CreateNode()
    {
        var product = new NetUnit.Builder().Configure(context =>
        {
            context.ClearLogOutputResolvers();
            context.Services.AddSingleton<IRelayControl, CertificateRelayControl>();
        }).Build();
        this.products.Add(product);

        await product.Run(new() { EnableServer = true, }, false);
        ((CertificateRelayControl)product.Context.ServiceProvider.GetRequiredService<IRelayControl>()).SetCertificatePublicKey(this.seedKey.GetSignaturePublicKey());
        return product.Context.ServiceProvider.GetRequiredService<NetTerminal>();
    }
}
