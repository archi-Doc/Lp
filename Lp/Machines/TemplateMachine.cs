// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Machines;

/// <summary>
/// An example to copy when a machine is added. Lp does not start it.
/// </summary>
[MachineObject(UseServiceProvider = true)]
// [TinyhandObject(UseServiceProvider = true)]
public partial class TemplateMachine : Machine
{// Control: context.AddTransient<Machines.TemplateMachine>(); (BigMachines creates each instance through the service provider)
    #region FieldAndProperty

    private readonly IUserInterfaceService userInterfaceService;

    #endregion

    public TemplateMachine(IUserInterfaceService consoleSeuserInterfaceServicevice)
    {
        this.userInterfaceService = consoleSeuserInterfaceServicevice;
        this.TimeUntilRun = TimeSpan.FromSeconds(1);
    }

    public int Count { get; set; }

    [StateMethod(0)]
    protected StateResult Initial(StateParameter parameter)
    {
        // this.userInterfaceService.WriteLine($"Single: ({this.Identifier.ToString()}) - {this.Count++}");

        return StateResult.Continue;
    }
}
