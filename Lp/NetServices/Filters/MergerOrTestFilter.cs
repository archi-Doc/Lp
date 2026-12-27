// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;

namespace Lp.NetServices;

/// <summary>
/// Rejects the calls of a service with <see cref="NetResult.NoNetService"/>, unless <see cref="Data.LpOptions.TestFeatures"/> is enabled.
/// </summary>
public class MergerOrTestFilter : IServiceFilter
{
    public MergerOrTestFilter(NetBase netBase, LpBase lpBase)
    {
        this.NetBase = netBase;
        this.LpBase = lpBase;
    }

    public async Task Invoke(TransmissionContext context, Func<TransmissionContext, Task> invoker)
    {
        if (this.LpBase.Options.TestFeatures)
        {// this.LpBase.Mode == LpMode.Merger
            await invoker(context);
        }
        else
        {
            context.Result = NetResult.NoNetService;
        }
    }

    public NetBase NetBase { get; }

    public LpBase LpBase { get; }
}
