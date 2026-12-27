// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Machines;

/// <summary>
/// Reserved for the relay peer. It runs unless <see cref="Data.LpOptions.RelayPeerPrivault"/> is empty, but does nothing yet.
/// </summary>
[MachineObject(UseServiceProvider = true)]
public partial class RelayPeerMachine : Machine
{// Control: context.AddTransient<Machines.RelayPeerMachine>(), Control.RunMachines()
    public RelayPeerMachine(ILogger<RelayPeerMachine> logger, NetUnit netUnit)
    {
        this.logger = logger;
        this.netUnit = netUnit;

        this.DefaultInterval = TimeSpan.FromSeconds(1);
    }

    [StateMethod(0)]
    protected StateResult Initial(StateParameter parameter)
    {
        // this.logger.GetWriter()?.Write("Initial");
        return StateResult.Continue;
    }

    private readonly ILogger logger;
    private readonly NetUnit netUnit;
}
