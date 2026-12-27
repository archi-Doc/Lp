// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Contains all machines of Lp, and the machine of Netsphere that corrects the time.<br/>
/// <see cref="LpUnit"/> starts and stops it.
/// </summary>
[BigMachineObject(IncludeAllMachines = true)]
[AddMachine<Netsphere.Machines.NtpMachine>]
// [AddMachine<Netsphere.Machines.NetStatsMachine>]
[AddMachine<Lp.Machines.NodeControlMachine>]
public partial class BigMachine;
