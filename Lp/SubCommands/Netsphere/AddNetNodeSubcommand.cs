// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Adds the nodes in the arguments to the active nodes, and immediately starts to look for more nodes.<br/>
/// A node is refused if it does not have both a public IPv4 and a public IPv6 address, if it is already known, or if there are enough active nodes.
/// </summary>
[SimpleCommand("add-netnode")]
public class AddNetNodeSubcommand : ISimpleCommand
{
    public AddNetNodeSubcommand(ILogger<AddNetNodeSubcommand> logger, NetStats netStats, BigMachine bigMachine)
    {
        this.logger = logger;
        this.netStats = netStats;
        this.bigMachine = bigMachine;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        foreach (var x in args)
        {
            if (!NetNode.TryParseNetNode(this.logger, x, out var node))
            {
                continue;
            }

            if (!this.netStats.NodeControl.TryAddActiveNode(node))
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.AddNode, node.ToString());
            }
        }

        _ = this.bigMachine.NodeControlMachine.GetOrCreate().RunAsync(); // Immediately run the machine to quickly obtain nodes.
    }

    private readonly ILogger logger;
    private readonly NetStats netStats;
    private readonly BigMachine bigMachine;
}
