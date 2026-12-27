// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;
using Netsphere;

namespace xUnitTest;

/// <summary>
/// Lets a test end its connection, or only the remote console of it, on the side of the server. Enable it with <c>NetUnit.Services</c>.
/// </summary>
[NetService]
public interface IConnectionTestService : INetService
{
    /// <summary>
    /// Releases the remote console of this connection, as Netsphere does about 10 seconds after a connection has been closed.
    /// </summary>
    /// <returns><see cref="NetResult.Success"/>, or <see cref="NetResult.NotFound"/> if the connection has no remote console.</returns>
    Task<NetResult> ReleaseRemoteConsole();

    /// <summary>
    /// Closes this connection.
    /// </summary>
    /// <returns><see cref="NetResult.Closed"/>, because the server can no longer answer.</returns>
    Task<NetResult> Close();
}

/// <summary>
/// The server side of <see cref="IConnectionTestService"/>, which acts on the connection of the caller.
/// </summary>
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
