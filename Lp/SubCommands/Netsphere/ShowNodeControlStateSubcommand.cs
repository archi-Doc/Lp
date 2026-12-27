// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Shows the address and reachability of this node, and the number of nodes that it knows.<br/>
/// The list of these nodes appears only on the console of this node, even if the user is remote.
/// </summary>
[SimpleCommand("show-nodecontrol-state")]
public class ShowNodeControlStateSubcommand : ISimpleCommand
{
    public ShowNodeControlStateSubcommand(IUserInterfaceService userInterfaceService, NetStats netStats)
    {
        this.userInterfaceService = userInterfaceService;
        this.netStats = netStats;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        // One message, because the lines of a remote console can arrive in another order.
        var nodeControl = this.netStats.NodeControl;
        this.userInterfaceService.WriteLine($"{this.netStats.GetOwnNodeType().ToString()}: {this.netStats.GetOwnNetNode().ToString()}{Environment.NewLine}Lifeline Online/Offline: {nodeControl.CountLinfelineOnline}/{nodeControl.CountLinfelineOffline}, Active: {nodeControl.CountActive}");
        nodeControl.ShowNodes(); // Written to the console of this node, even if the user is remote.
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly NetStats netStats;
}
