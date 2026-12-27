// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Runtime.CompilerServices;
using Arc.Collections;
using Lp.Logging;
using Lp.T3cs;
using Netsphere.Packet;
using Netsphere.Stats;

namespace Lp.Machines;

/// <summary>
/// Checks the known nodes, exchanges active nodes and credentials with them, and determines the addresses of this node.<br/>
/// Lp does not start it at startup, but when the command <c>add-netnode</c> is executed.
/// </summary>
[MachineObject(UseServiceProvider = true)]
public partial class NodeControlMachine : Machine
{
    private const int ConsumeLifelineCount = 10;
    private const int FixEndpointCount = 10;

    #region FieldAndProperty

    private readonly ILogger logger;
    private readonly ModestLogger modestLogger;
    private readonly NetUnit netUnit;
    private readonly NetStats netStats;
    private readonly NodeControl nodeControl;
    private readonly LpBase lpBase;
    private readonly Credentials credentials;
    private int count = 0;
    private long resetLifelineMics;

    /// <summary>
    /// Gets a value indicating whether the machine or the network is being stopped; either can come first.<br/>
    /// The pings and connections are then canceled, and their results say nothing about the nodes.
    /// </summary>
    private bool IsStopping => this.CancellationToken.IsCancellationRequested || !this.netUnit.NetTerminal.IsActive;

    #endregion

    public NodeControlMachine(ILogger<NodeControlMachine> logger, NetUnit netUnit, NodeControl nodeControl, LpBase lpBase, Credentials credentials)
        : base()
    {
        this.logger = logger;
        this.modestLogger = new(logger);
        this.netUnit = netUnit;
        this.netStats = this.netUnit.NetStats;
        this.nodeControl = nodeControl;
        this.lpBase = lpBase;
        this.credentials = credentials;

        this.DefaultInterval = TimeSpan.FromSeconds(1);
    }

    [StateMethod(0)]
    protected async Task<StateResult> ConsumeLifelineNode(StateParameter parameter)
    {
        if (!this.netUnit.NetTerminal.IsActive)
        {
            return StateResult.Continue;
        }

        var count = 0;
        var tasks = new List<Task>();
        while (true)
        {
            if (count++ >= ConsumeLifelineCount)
            {
                break;
            }

            if (!this.nodeControl.TryGetUncheckedLifelineNode(out var netNode))
            {// No lifeline node
                break;
            }

            if (!netNode.Address.IsValidIpv4AndIpv6)
            {
                this.nodeControl.ReportLifelineNodeConnection(netNode, ConnectionResult.Failure);
                continue;
            }

            tasks.Add(this.PingIpv4AndIpv6(netNode, true));
        }

        try
        {
            await Task.WhenAll(tasks).WaitAsync(this.CancellationToken);
        }
        catch (OperationCanceledException)
        {// The machines are being stopped. Another exception is reported by BigMachine.
            return StateResult.Terminate;
        }

        MicsHelper.CheckInteval(ref this.resetLifelineMics, NodeControl.LifelineCheckIntervalMics);

        this.ChangeState(State.MaintainNode, true);
        return StateResult.Continue;
    }

    [StateMethod(1)]
    protected async Task<StateResult> MaintainNode(StateParameter parameter)
    {
        if (!this.netUnit.NetTerminal.IsActive)
        {// Not active
            return StateResult.Continue;
        }

        if (MicsHelper.CheckInteval(ref this.resetLifelineMics, NodeControl.LifelineCheckIntervalMics))
        {
            this.nodeControl.Trim(true, false);
        }

        // Own -> Active, Active -> Lifeline, Lifeline offline -> Remove
        this.nodeControl.MaintainLifelineNode(this.netStats.OwnNetNode);

        // Check lifeline node
        if (this.nodeControl.TryGetUncheckedLifelineNode(out var node))
        {
            await this.PingIpv4AndIpv6(node, true);
        }

        // Lifeline Online -> Active
        this.nodeControl.FromLifelineNodeToActiveNode();

        var max = Math.Min(this.nodeControl.CountActive, FixEndpointCount);
        do
        {
            // Integrate active nodes.
            if (this.nodeControl.TryGetActiveNode(out node))
            {
                await this.PingAndIntegrateActiveNode(node);
            }
            else if (this.nodeControl.TryGetLifelineOnlineNode(out node))
            {
                await this.PingIpv4AndIpv6(node, true);
            }
            else
            {
                // await this.ProcessRestorationNode();
                break;
            }

            if (this.netStats.OutboundPort.IsAboveMinimum &&
                this.netStats.Ipv4Endpoint.IsFixed &&
                this.netStats.Ipv6Endpoint.IsFixed)
            {// Fixed
                break;
            }
        }
        while (!this.CancellationToken.IsCancellationRequested &&
        this.count++ < max);

        this.nodeControl.Trim(false, true);

        if (this.nodeControl.NoOnlineNode)
        {
            this.modestLogger.Interval(TimeSpan.FromMinutes(5), Hashed.Error.NoOnlineNode, LogLevel.Fatal)?.Write(Hashed.Error.NoOnlineNode);
        }

        this.TimeUntilRun = TimeSpan.FromSeconds(10);
        return StateResult.Continue;
    }

    [CommandMethod(WithLock = false)]
    protected CommandStatus ShowStatus(bool showNodes = false)
    {
        this.logger.GetWriter()?.Write($"{this.netStats.GetOwnNodeType().ToString()}: {this.netStats.GetOwnNetNode().ToString()}");
        this.logger.GetWriter()?.Write($"Lifeline Online/Offline: {this.nodeControl.CountLinfelineOnline}/{this.nodeControl.CountLinfelineOffline}, Active: {this.nodeControl.CountActive}");

        if (showNodes)
        {
            this.nodeControl.ShowNodes();
        }

        return CommandStatus.Success;
    }

    private async Task PingIpv4AndIpv6(NetNode netNode, bool isLifelineNode)
    {
        if (netNode.Equals(this.netStats.OwnNetNode))
        {
            return;
        }

        // this.logger.GetWriter()?.Write($"PingIpv4AndIpv6: {netNode.ToString()}");
        var ipv6Task = this.PingNetNode(netNode, true);
        var ipv4Task = this.PingNetNode(netNode, false);
        var result = await Task.WhenAll(ipv6Task, ipv4Task);
        if (this.IsStopping)
        {// Do not report a failure.
            return;
        }

        if ((result[0] ?? result[1]) is { } endpoint)
        {// Ipv6 is preferred if both are available.
            this.netStats.OutboundPort.Add(endpoint.Port);
        }
        else
        {// Ipv6 not available, Ipv4 not available
            if (isLifelineNode)
            {
                this.nodeControl.ReportLifelineNodeConnection(netNode, ConnectionResult.Failure);
            }
            else
            {
                this.nodeControl.ReportActiveNodeConnection(netNode, ConnectionResult.Failure);
            }

            return;
        }

        this.netStats.ReportEndpoint(true, result[0]);
        this.netStats.ReportEndpoint(false, result[1]);

        if (netNode.Address.IsValidIpv4AndIpv6)
        {// LifelineNode and ActiveNode are limited to DualAddress.
            if (isLifelineNode)
            {
                this.nodeControl.ReportLifelineNodeConnection(netNode, ConnectionResult.Success);
            }

            this.nodeControl.ReportActiveNodeConnection(netNode, ConnectionResult.Success);
        }
    }

    private async Task PingActiveNode(NetNode netNode)
    {
        var ownNetNode = this.netStats.OwnNetNode;
        var ipv6Supported = ownNetNode?.Address.IsValidIpv6 == true;
        var ipv4Supported = ownNetNode?.Address.IsValidIpv4 == true;
        if (this.EitherEquals(netNode, ownNetNode))
        {
            return;
        }

        // var isIpv6 = this.netStats.OwnNetNode?.Address.IsValidIpv6 == true && (RandomVault.Xoshiro.NextUInt32() & 1) == 0;
        var isIpv6 = (RandomVault.Xoshiro.NextUInt32() & 1) == 0;

        // this.logger.GetWriter()?.Write($"Ping{(isIpv6 ? "Ipv6" : "Ipv4")}: {netNode.ToString()}");
        var result = await this.PingNetNode(netNode, isIpv6);
        if (this.IsStopping)
        {// Do not report a failure.
            return;
        }

        this.netStats.ReportEndpoint(isIpv6, result);
        if (result is not null)
        {
            this.netStats.OutboundPort.Add(result.Port);
            if (netNode.Address.IsValidIpv4AndIpv6)
            {// LifelineNode and ActiveNode are limited to DualAddress.
                this.nodeControl.ReportActiveNodeConnection(netNode, ConnectionResult.Success);
            }
        }
        else
        {
            if ((isIpv6 && ipv6Supported) || (!isIpv6 && ipv4Supported))
            {
                this.nodeControl.ReportActiveNodeConnection(netNode, ConnectionResult.Failure);
            }
        }
    }

    private async Task<IPEndPoint?> PingNetNode(NetNode netNode, bool ipv6)
    {
        var endpointResolution = ipv6 ? EndpointResolution.Ipv6 : EndpointResolution.Ipv4;
        var r = await this.netUnit.NetTerminal.PacketTerminal.SendAndReceive<PingPacket, PingPacketResponse>(netNode.Address, new(), 0, this.CancellationToken, endpointResolution);

        if (r.Result == NetResult.Success && r.Value is { } value)
        {// Success
            return value.SourceEndpoint.EndPoint;
        }
        else
        {
            return default;
        }
    }

    private bool EitherEquals(NetNode netNode, NetNode? other)
    {
        if (other is null)
        {
            return false;
        }

        if (netNode.Address.IsValidIpv4 && other.Address.IsValidIpv4)
        {
            if (netNode.Address.Address4 == other.Address.Address4)
            {
                return true;
            }
        }

        if (netNode.Address.IsValidIpv6 && other.Address.IsValidIpv6)
        {
            if (netNode.Address.Address6A == other.Address.Address6A &&
                netNode.Address.Address6B == other.Address.Address6B)
            {
                return true;
            }
        }

        return false;
    }

    private async Task PingAndIntegrateActiveNode(NetNode netNode)
    {
        if (this.EitherEquals(netNode, this.netStats.OwnNetNode))
        {
            return;
        }

        await this.PingActiveNode(netNode);
        if (this.IsStopping)
        {// Do not start a connection, which could not be canceled.
            return;
        }

        using (var connection = await this.netUnit.NetTerminal.Connect(netNode))
        {
            if (this.IsStopping)
            {// Do not report a failure.
                return;
            }

            if (connection is null)
            {
                this.nodeControl.ReportActiveNodeConnection(netNode, ConnectionResult.Failure);
            }
            else
            {
                var service = connection.GetService<Lp.Net.IBasalService>();
                if (service is not null)
                {
                    this.lpBase.BasalServiceCount++;

                    // Active node
                    using var r2 = await service.GetActiveNodes(); // The pooled memory is transferred to the caller.
                    this.nodeControl.ProcessGetActiveNodes(r2.Span);

                    // Credentials
                    await this.credentials.Nodes.Integrate((x, y) => service.DifferentiateNodes(x));
                }
            }
        }
    }

    private async Task ProcessRestorationNode()
    {
        if (this.nodeControl.RestorationNode is { } restorationNode)
        {
            this.nodeControl.RestorationNode = default;

            await this.PingIpv4AndIpv6(restorationNode, false);

            using (var connection = await this.netUnit.NetTerminal.Connect(restorationNode))
            {
                if (connection is not null)
                {
                    var service = connection.GetService<Lp.Net.IBasalService>();
                    if (service is not null)
                    {
                        // var r2 = await this.nodeControl.IntegrateActiveNode(async (x, y) => await service.DifferentiateActiveNode(x), this.CancellationToken);
                        using var r2 = await service.GetActiveNodes(); // The pooled memory is transferred to the caller.
                        this.nodeControl.ProcessGetActiveNodes(r2.Span);
                    }
                }
            }
        }
    }
}
