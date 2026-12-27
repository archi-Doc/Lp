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

    public static async ValueTask<ClientConnection?> Get(this RobustConnection? robustConnection, ILogger logger)
    {
        if (robustConnection is null)
        {
            return null;
        }

        if (await robustConnection.Get() is not { } connection)
        {
            logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, robustConnection.DestinationNode.ToString());
            return null;
        }

        return connection;
    }
}
