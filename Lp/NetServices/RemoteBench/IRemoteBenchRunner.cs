// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.NetServices;

/// <summary>
/// Starts the benchmark on a runner that is registered at an <see cref="IRemoteBenchHost"/>. The host calls it through the bidirectional connection.<br/>
/// Lp contains no implementation. The runner is a separate application.
/// </summary>
[NetService]
public partial interface IRemoteBenchRunner : INetService
{
    Task<NetResult> Start(int total, int concurrent, string? remoteNode, string? remotePrivateKey);
}
