// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Netsphere;

/// <summary>
/// Keeps one connection to a node. If it has been closed, <see cref="Get"/> connects and authenticates again.<br/>
/// All methods can be called from several threads.
/// </summary>
public sealed class RobustConnection : IDisposable
{
    /// <summary>
    /// Authenticates a new connection before <see cref="Get"/> returns it.
    /// </summary>
    /// <param name="connection">The new connection.</param>
    /// <param name="cancellationToken">The token of the call of <see cref="Get"/> that connects. Each attempt can have another token.</param>
    /// <returns><see langword="true"/> if the authentication succeeded. Otherwise, the connection is closed, and <see cref="Get"/> returns <see langword="null"/>.</returns>
    public delegate Task<bool> AuthenticationDelegate(ClientConnection connection, CancellationToken cancellationToken);

    /// <summary>
    /// Creates instances of <see cref="RobustConnection"/>.
    /// </summary>
    public class Factory
    {
        private readonly NetTerminal netTerminal;

        /// <summary>
        /// Initializes a new instance of the <see cref="Factory"/> class.
        /// </summary>
        /// <param name="netTerminal">The <see cref="NetTerminal"/> used for creating connections.</param>
        public Factory(NetTerminal netTerminal)
        {
            this.netTerminal = netTerminal;
        }

        /// <summary>
        /// Creates a <see cref="RobustConnection"/>. It does not connect until <see cref="Get"/> is called.
        /// </summary>
        /// <param name="netNode">The destination node for the connection.</param>
        /// <param name="authenticationDelegate">An optional delegate for authenticating the connection.</param>
        /// <returns>A new instance of <see cref="RobustConnection"/>.</returns>
        public RobustConnection Create(NetNode netNode, AuthenticationDelegate? authenticationDelegate)
        {// authenticate = x => RobustConnection.SetAuthenticationToken(x, privateKey)
            return new(this.netTerminal, netNode, authenticationDelegate);
        }
    }

    #region FieldAndProperty

    /// <summary>
    /// Gets the <see cref="NetTerminal"/> associated with this connection.
    /// </summary>
    public NetTerminal NetTerminal { get; }

    /// <summary>
    /// Gets the destination node for this connection.
    /// </summary>
    public NetNode DestinationNode { get; }

    /// <summary>
    /// Gets or sets the time (in microseconds) after the end of an attempt during which <see cref="Get"/> does not connect again. 0 disables the suppression, and an attempt that was canceled does not start it.
    /// </summary>
    public long DurationToSuppressReconnection { get; set; } = Mics.FromSeconds(1);

    private readonly AuthenticationDelegate? authenticationDelegate;
    private readonly SemaphoreLock semaphore = new();
    private ClientConnection? connection;
    private long? lastConnectionMics;

    #endregion

    /// <summary>
    /// Initializes a new instance of the <see cref="RobustConnection"/> class.
    /// </summary>
    /// <param name="netTerminal">The <see cref="NetTerminal"/> used for creating connections.</param>
    /// <param name="netNode">The destination node for the connection.</param>
    /// <param name="authenticationDelegate">An optional delegate for authenticating the connection.</param>
    private RobustConnection(NetTerminal netTerminal, NetNode netNode, AuthenticationDelegate? authenticationDelegate)
    {
        this.NetTerminal = netTerminal;
        this.DestinationNode = netNode;
        this.authenticationDelegate = authenticationDelegate;
    }

    /// <summary>
    /// Authenticates a connection with a key, unless it is already authenticated with this key.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="seedKey">The key that signs the authentication token.</param>
    /// <returns><see langword="true"/> if the connection is authenticated with the key.</returns>
    public static async Task<bool> SetAuthenticationToken(ClientConnection connection, SeedKey seedKey)
    {
        var context = connection.GetContext();
        if (context.AuthenticationTokenEquals(seedKey.GetSignaturePublicKey()))
        {
            return true;
        }

        var token = AuthenticationToken.CreateAndSign(seedKey, connection);
        var result = await connection.SetAuthenticationToken(token).ConfigureAwait(false);
        return result == NetResult.Success;
    }

    /// <summary>
    /// Gets the active connection, or connects again. This object owns the connection, so the caller does not dispose it.
    /// </summary>
    /// <param name="cancellationToken">The token of the caller. It ends the wait for the attempt of another caller. The own attempt to connect cannot be interrupted, but the new connection is then closed and not authenticated.</param>
    /// <returns>The connection, or <see langword="null"/> if the connection or the authentication failed or was canceled, or if the last attempt ended less than <see cref="DurationToSuppressReconnection"/> ago.</returns>
    public async ValueTask<ClientConnection?> Get(CancellationToken cancellationToken = default)
    {
        var currentConnection = this.connection; // Since it is outside the lock statement, the reference to connection is not safe.
        if (currentConnection?.IsActive == true)
        {
            return currentConnection;
        }

        ClientConnection? newConnection = default;
        var attempted = false;
        if (!await this.semaphore.EnterAsync(cancellationToken).ConfigureAwait(false))
        {// Canceled while another caller connects
            return default;
        }

        try
        {
            if (this.connection?.IsActive == true)
            {// Safe
                return this.connection;
            }

            // Suppress frequent reconnection.
            if (this.lastConnectionMics is { } lastMics &&
                Mics.GetSystem() - lastMics < this.DurationToSuppressReconnection)
            {
                return default;
            }

            attempted = true;

            if (this.connection is not null)
            {
                this.connection.Dispose();
                this.connection = null;
            }

            newConnection = await this.NetTerminal.Connect(this.DestinationNode, Connection.ConnectMode.NoReuse).ConfigureAwait(false);
            if (newConnection is null || cancellationToken.IsCancellationRequested)
            {// Failed to connect, or canceled while connecting. Do not send a token after the cancellation.
                return default;
            }

            if (this.authenticationDelegate is not null)
            {// Authenticate delegate
                if (!await this.authenticationDelegate(newConnection, cancellationToken).ConfigureAwait(false))
                {
                    return default;
                }
            }

            this.connection = newConnection;
        }
        finally
        {
            if (newConnection is not null && !ReferenceEquals(this.connection, newConnection))
            {
                newConnection.Dispose();
            }

            if (attempted && !cancellationToken.IsCancellationRequested)
            {// Measured from the end: an attempt can take longer than the suppression, and other callers wait for it.
                this.lastConnectionMics = Mics.GetSystem();
            }

            this.semaphore.Exit();
        }

        return newConnection;
    }

    public bool IsConnected => this.connection?.IsActive == true;

    /// <summary>
    /// Closes the current connection (a connection is created again by <see cref="Get"/> if needed).
    /// </summary>
    public void Dispose()
    {
        using (this.semaphore.EnterScope())
        {
            this.connection?.Dispose();
            this.connection = null;
        }
    }
}
