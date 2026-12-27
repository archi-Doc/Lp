// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;

namespace Playground;

/// <summary>
/// A filter that rejects each call with <see cref="NetResult.NoNetService"/>, without calling the service.
/// </summary>
public class NullFilter : IServiceFilter
{
    public async Task Invoke(TransmissionContext context, Func<TransmissionContext, Task> invoker)
    {
        context.Result = NetResult.NoNetService;
    }
}
