// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Shows the node to which other nodes should connect: this node, or its relay if there is an incoming circuit.<br/>
/// No node is shown if other nodes cannot reach this one.
/// </summary>
[SimpleCommand("show-peer-netnode")]
public class ShowPeerNetNodeSubcommand : ISimpleCommand
{// Control -> context.AddSubcommand(typeof(Lp.Subcommands.ShowOwnNodeSubcommand));
    public ShowPeerNetNodeSubcommand(IUserInterfaceService userInterfaceService, NetStats netStats)
    {
        this.userInterfaceService = userInterfaceService;
        this.netStats = netStats;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        var node = this.netStats.PeerNetNode;
        this.userInterfaceService.WriteLine($"Peer Netnode: {node?.ToString()}");
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly NetStats netStats;
}
