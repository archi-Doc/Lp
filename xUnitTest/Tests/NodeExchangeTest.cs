// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Stats;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the exchange of nodes over the network: <see cref="global::Lp.Machines.NodeControlMachine"/> gets the nodes that an active node knows.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class NodeExchangeTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;

    public NodeExchangeTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task TheNodeControlMachineGetsTheNodesOfAnActiveNode()
    {
        var netUnit = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        var nodeControl = netUnit.NetStats.NodeControl;
        var clientNodeControl = this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetUnit>().NetStats.NodeControl;
        var otherNode = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2001:4860:4860::8888"), 50_000), Alternative.PublicKey); // Only the client knows it.
        Assert.True(clientNodeControl.TryAddActiveNode(otherNode));
        nodeControl.ReportActiveNodeConnection(this.fixture.ClientNode, ConnectionResult.Success);
        Assert.Equal(1, nodeControl.CountActive);

        // The loopback address of IPv6 may not work, so wait until the unit prefers IPv4, because no node has reported an IPv6 address. The ping still selects the protocol at random, so do not wait long for the response.
        await Polling.WaitFor(() => !netUnit.NetStats.IsIpv6Supported);

        netUnit.NetTerminal.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(200);
        var machine = this.fixture.ServiceProvider.GetRequiredService<BigMachine>().NodeControlMachine.GetOrCreate();
        await machine.RunAsync(); // Connects to the client twice. Another run would connect to the other node, which is a real address.
        machine.Terminate();

        Assert.Equal(2, this.fixture.ServiceProvider.GetRequiredService<LpBase>().BasalServiceCount);
        Assert.Equal(2, nodeControl.CountActive);
        var nodes = new HashSet<NetNode>();
        for (var i = 0; i < 2; i++)
        {
            Assert.True(nodeControl.TryGetActiveNode(out var node));
            nodes.Add(new(node.Address, node.PublicKey));
        }

        Assert.Contains(otherNode, nodes);
    }
}

/// <summary>
/// Tests that only a lifeline node that answers becomes an active node.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LifelineNodeTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;

    public LifelineNodeTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task OnlyALifelineNodeThatAnswersBecomesActive()
    {
        var netUnit = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        var nodeControl = netUnit.NetStats.NodeControl;
        using var silentSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var silentSocket2 = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var ownSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var ownNode = CreateNode(ownSocket);
        netUnit.NetStats.SetOwnNetNodeForTest(ownNode.Address, ownNode.PublicKey); // The machine does not get the nodes of an active node with the same IP address, so it only pings the nodes.
        var ipv4Node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)this.fixture.Client.Port), this.fixture.Client.NodePublicKey); // It would answer, but the other nodes need both addresses.

        netUnit.NetTerminal.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(100);
        this.AddLifelineNodes(this.fixture.ClientNode, CreateNode(silentSocket), ipv4Node, ownNode);
        var machine = this.fixture.ServiceProvider.GetRequiredService<BigMachine>().NodeControlMachine.GetOrCreate();
        await machine.RunAsync();
        Assert.Equal((1, 2), (nodeControl.CountLinfelineOnline, nodeControl.CountLinfelineOffline));
        Assert.Equal(1, netUnit.NetStats.OutboundPort.Count); // Reported by the client. The machine does not ask its own node, because its report would not show how other nodes see this node.
        Assert.Equal(2, nodeControl.CountActive);
        var activeNodes = new HashSet<NetNode>();
        for (var i = 0; i < 2; i++)
        {
            Assert.True(nodeControl.TryGetActiveNode(out var node));
            activeNodes.Add(new(node.Address, node.PublicKey));
        }

        Assert.Equivalent(new[] { this.fixture.ClientNode, ownNode, }, activeNodes); // The other nodes get this list.

        this.AddLifelineNodes(CreateNode(silentSocket2)); // The machine is in the next state.
        await machine.RunAsync();
        Assert.Equal((1, 3), (nodeControl.CountLinfelineOnline, nodeControl.CountLinfelineOffline));
        machine.Terminate();
    }

    private static NetNode CreateNode(UdpClient socket)
        => new(new NetAddress(IPAddress.Loopback, IPAddress.IPv6Loopback, (ushort)((IPEndPoint)socket.Client.LocalEndPoint!).Port), SeedKey.NewEncryption().GetEncryptionPublicKey()); // Each node has its own key.

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "LoadNodeList")]
    private static extern void LoadNodeList(NodeControl nodeControl);

    private void AddLifelineNodes(params NetNode[] nodes)
    {
        this.fixture.ServiceProvider.GetRequiredService<NetBase>().NetOptions.NodeList = string.Join(',', nodes.Select(x => x.ToString()));
        LoadNodeList(this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetStats.NodeControl);
    }
}
