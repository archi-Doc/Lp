// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;

namespace Lp;

#pragma warning disable SA1203 // Constants should appear before fields

/// <summary>
/// Centralizes the parameters used by Lp.<br/>
/// They may be changed for performance improvements or resource savings.
/// </summary>
public static class LpParameters
{
    public const int DomainRadiantQueueCapacity = 32;
    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The time to wait for running machines at the shutdown.<br/>
    /// The data is saved after this wait, and the system ends the process 10 seconds after <c>docker stop</c>, and about 5 seconds after the console window is closed.
    /// </summary>
    public static readonly TimeSpan MachineStopTimeout = TimeSpan.FromSeconds(3);

    public static readonly int ExitDelayMilliseconds = 300;

    static LpParameters()
    {
    }

#pragma warning disable CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    [ModuleInitializer]
#pragma warning restore CA2255 // The 'ModuleInitializer' attribute should not be used in libraries
    public static void Initialize()
    {
    }
}
