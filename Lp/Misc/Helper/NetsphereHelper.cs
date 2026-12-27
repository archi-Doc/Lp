// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;

namespace Lp;

/// <summary>
/// Helpers for <see cref="RobustConnection"/>: authentication with the key of an <see cref="Authority"/>, and a log if the connection fails.
/// </summary>
public static class NetsphereHelper
{
    public static Task<bool> SetAuthenticationToken(ClientConnection connection, Authority authority)
        => RobustConnection.SetAuthenticationToken(connection, authority.GetSeedKey());

    public static Task<bool> SetAuthenticationToken(ClientConnection connection, Authority authority, Credit credit)
        => RobustConnection.SetAuthenticationToken(connection, authority.GetSeedKey(credit));

    /// <summary>
    /// Gets the connection for a command, and logs an error if it cannot be established.
    /// </summary>
    /// <param name="robustConnection">The connection of the session, or <see langword="null"/> if there is no session.</param>
    /// <param name="logger">The logger of the command.</param>
    /// <param name="cancellationToken">The token of the command. It is checked after the attempt to connect, which cannot be canceled.</param>
    /// <returns>The connection, or <see langword="null"/> if the command must end: there is no connection, or the command was canceled. In the latter case the connection remains available for the next command.</returns>
    public static async ValueTask<ClientConnection?> Get(this RobustConnection? robustConnection, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (robustConnection is null)
        {
            return null;
        }

        var connection = await robustConnection.Get();
        if (cancellationToken.IsCancellationRequested)
        {// Canceled while connecting. This is not a failure of the connection.
            return null;
        }

        if (connection is null)
        {
            logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, robustConnection.DestinationNode.ToString());
            return null;
        }

        return connection;
    }
}
