// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Logging;

internal class MachineLogFilter : ILogFilter
{
    public MachineLogFilter(LpBase lpBase)
    {
        this.lpBase = lpBase;
    }

    public LogWriter? Filter(LogFilterContext context)
    {
        /*if (context.LogSourceType == typeof(Netsphere.Machines.EssentialNetMachine))
        {
            return this.lpBase.Settings.Flags.LogEssentialNetMachine ? context.OriginalLogger : null;
        }*/

        return context.OriginalWriter;
    }

    private LpBase lpBase;
}
