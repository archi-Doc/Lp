// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Stats;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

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
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(20));
        while (netUnit.NetStats.IsIpv6Supported)
        {
            await Task.Delay(10, source.Token);
        }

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
