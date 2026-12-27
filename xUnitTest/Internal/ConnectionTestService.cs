// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;
using Netsphere;

namespace xUnitTest;

/// <summary>
/// Lets a test end its connection on the side of the server. Enable it with <c>NetUnit.Services</c>.
/// </summary>
[NetService]
public interface IConnectionTestService : INetService
{
    /// <summary>
    /// Releases the remote console of this connection, as Netsphere does about 10 seconds after a connection has been closed.
    /// </summary>
    /// <returns>The result.</returns>
    Task<NetResult> ReleaseRemoteConsole();

    /// <summary>
    /// Closes this connection.
    /// </summary>
    /// <returns><see cref="NetResult.Closed"/>, because the server can no longer answer.</returns>
    Task<NetResult> Close();
}

[NetObject]
public class ConnectionTestAgent : IConnectionTestService
{
    async Task<NetResult> IConnectionTestService.ReleaseRemoteConsole()
        => TransmissionContext.Current.ServerConnection.GetContext().DisableNetService<IRemoteUserInterfaceSender>() ? NetResult.Success : NetResult.NotFound;

    async Task<NetResult> IConnectionTestService.Close()
    {
        TransmissionContext.Current.ServerConnection.Close();
        return NetResult.Success;
    }
}
