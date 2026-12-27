// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp;

/// <summary>
/// Helpers for the connections of commands: authentication with the key of an <see cref="Authority"/>, and a log if an option is invalid or the connection fails.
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
    /// <param name="cancellationToken">The token of the command. It is checked after the attempt to connect, which cannot be interrupted.</param>
    /// <returns>The connection, or <see langword="null"/> if the command must end: there is no connection, or the command was canceled. In the latter case the next command can connect at once.</returns>
    public static async ValueTask<ClientConnection?> Get(this RobustConnection? robustConnection, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (robustConnection is null)
        {
            return null;
        }

        var connection = await robustConnection.Get(cancellationToken);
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

    /// <summary>
    /// Checks the node and the key that a command passes to <see cref="NetHelper.TryGetStreamService"/>, and logs an error if one is invalid.<br/>
    /// Without this check, that method would silently use the node or the key of the environment instead. This is only intended for an omitted option.
    /// </summary>
    /// <param name="netTerminal">The terminal. It requests the public key if the node is specified by its address.</param>
    /// <param name="node">The text of a <see cref="NetNode"/> or a <see cref="NetAddress"/>, <see cref="Alternative.Name"/>, or an empty text.</param>
    /// <param name="remotePrivateKey">The private key, or an empty text.</param>
    /// <param name="logger">The logger of the command.</param>
    /// <param name="cancellationToken">The token of the command. It is checked after the request, which cannot be canceled.</param>
    /// <returns>The text of the <see cref="NetNode"/>, or an empty text if the node is omitted;<br/>
    /// <see langword="null"/> if the command must end: an option is invalid, the node did not answer, or the command was canceled.</returns>
    internal static async Task<string?> ResolveNode(this NetTerminal netTerminal, string node, string remotePrivateKey, ILogger logger, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(remotePrivateKey) &&
            !SeedKey.TryParse(remotePrivateKey, out _))
        {
            logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidPrivateKey);
            return null;
        }

        if (string.IsNullOrEmpty(node))
        {
            return string.Empty;
        }

        // TryGetNetNode() does not know the name of the alternative node.
        var netNode = node == Alternative.Name
            ? await netTerminal.UnsafeGetNetNode(Alternative.NetAddress)
            : await NetHelper.TryGetNetNode(netTerminal, node);
        if (cancellationToken.IsCancellationRequested)
        {// Canceled during the request. This is not a failure of the node.
            return null;
        }

        if (netNode is null || !netNode.IsValid)
        {// The text form of an invalid node could not be parsed again.
            logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, node);
            return null;
        }

        return netNode.ToString();
    }
}
