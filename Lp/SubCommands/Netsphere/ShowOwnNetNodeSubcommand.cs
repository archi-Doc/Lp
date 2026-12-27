// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Shows the address, public key and reachability (<see cref="NodeType"/>) of this node.
/// </summary>
[SimpleCommand("show-own-netnode")]
public class ShowOwnNetNodeSubcommand : ISimpleCommand
{// Control -> context.AddSubcommand(typeof(Lp.Subcommands.ShowOwnNodeSubcommand));
    public ShowOwnNetNodeSubcommand(IUserInterfaceService userInterfaceService, NetStats netStats)
    {
        this.userInterfaceService = userInterfaceService;
        this.netStats = netStats;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        var node = this.netStats.GetOwnNetNode();
        this.userInterfaceService.WriteLine($"Own NetNode ({this.netStats.GetOwnNodeType().ToString()}): {node.ToString()}");
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly NetStats netStats;
}
