// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp;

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
