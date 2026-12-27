// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics;
using System.Net;
using Netsphere;
using Netsphere.Packet;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Asks a node to send a packet to the address of this node, and shows whether it arrived. It serves to test NAT traversal.<br/>
/// If a relay is specified, the node passes the request on to it, and the relay sends the packet.
/// </summary>
[SimpleCommand("punch")]
public class PunchSubcommand : ISimpleCommand<PunchOptions>
{
    public PunchSubcommand(ILogger<PunchSubcommand> logger, NetUnit netUnit)
    {
        this.logger = logger;
        this.netUnit = netUnit;
    }

    public async Task Execute(PunchOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!NetNode.TryParseNetNode(this.logger, options.DestinationNode, out var node))
        {
            return;
        }

        /*using (var connection = await this.netUnit.NetTerminal.Connect(node))
        {
            if (connection == null)
            {
                this.logger.GetWriter()?.Write(Hashed.Error.Connect, node.ToString());
                return;
            }
        }*/

        NetEndpoint relayEndpoint = default;
        if (!string.IsNullOrEmpty(options.RelayNode))
        {// Without a valid relay, the destination would answer directly.
            if (!NetAddress.TryParse(this.logger, options.RelayNode, out var relayAddress))
            {
                return;
            }

            if (!this.netUnit.NetTerminal.TryCreateEndpoint(ref relayAddress, EndpointResolution.PreferIpv6, out relayEndpoint))
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidAddress, relayAddress);
                return;
            }
        }

        if (!this.netUnit.NetStats.TryGetOwnNetNode(out var ownNode))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.NoOwnAddress);
            return;
        }

        var ownAddress = ownNode.Address;
        if (!this.netUnit.NetTerminal.TryCreateEndpoint(ref ownAddress, EndpointResolution.PreferIpv6, out var ownEndpoint))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidAddress, ownAddress);
            return;
        }

        var packetTerminal = this.netUnit.NetTerminal.PacketTerminal;
        var p = new PunchPacket(relayEndpoint, ownEndpoint);
        var result = await packetTerminal.SendAndReceive<PunchPacket, PunchPacketResponse>(node.Address, p, cancellationToken: cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {// Canceled while waiting for the response
            return;
        }

        this.logger.GetWriter(result.Result == NetResult.Success ? LogLevel.Information : LogLevel.Error)?.Write(result.ToString());
    }

    private readonly NetUnit netUnit;
    private readonly ILogger logger;
}

/// <summary>
/// The options of <see cref="PunchSubcommand"/>.
/// </summary>
public record PunchOptions
{
    [SimpleOption("Destination", Description = "Destination node", IsRequired = true)]
    public string DestinationNode { get; init; } = string.Empty;

    [SimpleOption("Relay", Description = "Relay node")]
    public string RelayNode { get; init; } = string.Empty;
}
