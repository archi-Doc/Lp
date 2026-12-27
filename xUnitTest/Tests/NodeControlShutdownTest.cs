// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using Lp;
using Lp.Machines;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Stats;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests that a lifeline node that has not answered yet is not reported as offline when the unit stops.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LifelineNodeShutdownTest : IClassFixture<LifelineNodeShutdownTest.Fixture>
{
    private readonly Fixture fixture;

    public LifelineNodeShutdownTest(Fixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task ALifelineNodeThatHasNotAnsweredYetIsNotOffline()
    {
        await this.fixture.Context.SendPrepareAsync(TestContext.Current.CancellationToken);
        await this.fixture.Context.SendStartAsync(TestContext.Current.CancellationToken);
        var nodeControl = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetStats.NodeControl;
        var machine = this.fixture.ServiceProvider.GetRequiredService<BigMachine>().NodeControlMachine.GetOrCreate();
        await NodeControlShutdown.Stop(this.fixture, machine.RunAsync()); // ConsumeLifelineNode
        Assert.False(nodeControl.TryGetUncheckedLifelineNode(out _)); // The machine has taken the node.
        Assert.Equal(0, nodeControl.CountLinfelineOffline);
    }

    /// <summary>
    /// A unit whose node list contains only a node that does not answer.
    /// </summary>
    public sealed class Fixture : LpFixture
    {
        private readonly NodeControlShutdown.SilentNode silentNode;

        public Fixture()
            : this(new())
        {
        }

        private Fixture(NodeControlShutdown.SilentNode silentNode)
            : base(new() { NodeList = silentNode.Node.ToString(), })
        {
            this.silentNode = silentNode;
        }

        public override async ValueTask DisposeAsync()
        {
            this.silentNode.Dispose();
            await base.DisposeAsync();
        }
    }
}

/// <summary>
/// Tests that an active node that has not answered yet is not removed when the unit stops.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class ActiveNodeShutdownTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;

    public ActiveNodeShutdownTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task AnActiveNodeThatHasNotAnsweredYetIsNotRemoved()
    {
        using var silentNode = new NodeControlShutdown.SilentNode();
        var netStats = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.NetStats;
        netStats.SetOwnNetNodeForTest(new NetAddress(IPAddress.Parse("192.0.2.1"), IPAddress.Parse("2001:db8::1"), 50_000), default); // Otherwise, the machine does not know which protocol should work, and a ping never fails.
        netStats.NodeControl.ReportActiveNodeConnection(silentNode.Node, ConnectionResult.Success);
        Assert.Equal(1, netStats.NodeControl.CountActive);

        var machine = this.fixture.ServiceProvider.GetRequiredService<BigMachine>().NodeControlMachine.GetOrCreate();
        machine.ChangeState(NodeControlMachine.State.MaintainNode);
        await NodeControlShutdown.Stop(this.fixture, machine.RunAsync());
        Assert.Equal(1, netStats.NodeControl.CountActive);
    }
}

/// <summary>
/// Stops a unit while its <see cref="NodeControlMachine"/> waits for the response of a node.
/// </summary>
internal static class NodeControlShutdown
{
    /// <summary>
    /// Requests the termination of the unit as the user does, and waits for the machine. A test class can do this only once.
    /// </summary>
    /// <param name="fixture">The unit.</param>
    /// <param name="run">The run of the machine, which must be waiting for the response.</param>
    /// <returns>A task that represents the operation.</returns>
    public static async Task Stop(LpFixture fixture, Task run)
    {
        Assert.False(run.IsCompleted);
        fixture.Context.ExecutionRoot.RequestTermination();
        Assert.True(await fixture.ServiceProvider.GetRequiredService<BigMachine>().StopAsync(TimeSpan.FromSeconds(10)));
        await run;
    }

    /// <summary>
    /// A node with an IPv4 and an IPv6 address that never answers.
    /// </summary>
    public sealed class SilentNode : IDisposable
    {
        private readonly UdpClient socket = new(new IPEndPoint(IPAddress.Loopback, 0));

        public NetNode Node { get; }

        public SilentNode()
        {
            this.Node = new(new NetAddress(IPAddress.Loopback, IPAddress.IPv6Loopback, (ushort)((IPEndPoint)this.socket.Client.LocalEndPoint!).Port), Alternative.PublicKey);
        }

        public void Dispose()
            => this.socket.Dispose();
    }
}
