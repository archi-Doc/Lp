// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("show-nodecontrol-state")]
public class ShowNodeControlStateSubcommand : ISimpleCommand
{
    public ShowNodeControlStateSubcommand(IUserInterfaceService userInterfaceService, BigMachine bigMachine)
    {
        this.userInterfaceService = userInterfaceService;
        this.bigMachine = bigMachine;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        await this.bigMachine.NodeControlMachine.GetOrCreate().Command.ShowStatus(true);
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly BigMachine bigMachine;
}
