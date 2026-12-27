// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Netsphere.Crypto;
using Netsphere.Interfaces;
using Netsphere.Packet;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Asks the runner of a container (Netsphere.Runner) to restart it.<br/>
/// If the port of the container is specified, the command then pings the container, up to five times, until it answers.
/// </summary>
[SimpleCommand("restart-remote-container")]
public class RestartRemoteContainerSubcommand : ISimpleCommand<RestartRemoteContainerOptions>
{
    private const int PingRetries = 5;

    /// <summary>
    /// Gets or sets the time from the restart to the first ping.
    /// </summary>
    internal TimeSpan WaitInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the time from the first ping to the second one. It doubles after each ping.
    /// </summary>
    internal TimeSpan PingInterval { get; set; } = TimeSpan.FromSeconds(1);

    public RestartRemoteContainerSubcommand(ILogger<RestartRemoteContainerSubcommand> logger, LpService lpService, NetTerminal terminal)
    {
        this.logger = logger;
        this.lpService = lpService;
        this.netTerminal = terminal;
    }

    public async Task Execute(RestartRemoteContainerOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (await NetHelper.TryGetNetNode(this.netTerminal, options.RunnerNode) is not { } netNode)
        {
            if (!cancellationToken.IsCancellationRequested)
            {// Otherwise, canceled while waiting for the response
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, options.RunnerNode);
            }

            return;
        }

        SeedKey? seedKey;
        if (!string.IsNullOrEmpty(options.RemotePrivault))
        {// Do not use the key of the environment instead of the specified key.
            seedKey = await this.lpService.GetSeedKeyFromCode(options.RemotePrivault, cancellationToken);
            if (seedKey is null)
            {
                return;
            }
        }
        else if (!BaseHelper.TryParseFromEnvironmentVariable<SeedKey>(NetConstants.RemoteSecretKeyName, out seedKey))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidPrivateKey);
            return;
        }

        // Ping container
        this.containerAddress = new(netNode.Address, options.ContainerPort);
        var isRunning = !options.IsValidContainerPort || await this.Ping(cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {// Do not restart the container.
            return;
        }

        if (!isRunning)
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.NoPingFromContainer);
        }

        /*var authority = await this.authorityControl.GetAuthority(options.Authority);
        if (authority == null)
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Authority.NotFound, options.Authority);
            return;
        }*/

        // Restart
        using (var connection = await this.netTerminal.Connect(netNode))
        {
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while connecting. Do not send a token of the remote key.
                return;
            }

            if (connection == null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, netNode.ToString());
                return;
            }

            var token = AuthenticationToken.CreateAndSign(seedKey, connection);
            var result = await connection.SetAuthenticationToken(token).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while authenticating. Do not restart the container.
                return;
            }

            if (result != NetResult.Success)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(HashedString.FromEnum(result));
                return;
            }

            var service = connection.GetService<IRemoteControl>();
            result = await service.Restart();
            this.logger.GetWriter(result == NetResult.Success ? LogLevel.Information : LogLevel.Error)?.Write($"Restart: {result}");
            if (result != NetResult.Success)
            {
                return;
            }
        }

        // Wait
        this.logger.GetWriter()?.Write($"Waiting...");
        if (!await Task.TryDelay(this.WaitInterval, cancellationToken))
        {// Canceled
            return;
        }

        if (options.IsValidContainerPort)
        {// Ping container
            var interval = this.PingInterval;
            for (var i = 0; i < PingRetries; i++)
            {
                if (await this.Ping(cancellationToken))
                {
                    return;
                }

                if (!cancellationToken.IsCancellationRequested && i == PingRetries - 1)
                {// No more retries
                    this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.NoPingFromContainer);
                    return;
                }

                if (!await Task.TryDelay(interval, cancellationToken))
                {// Canceled
                    return;
                }

                interval *= 2;
            }
        }
    }

    private async Task<bool> Ping(CancellationToken cancellationToken)
    {
        var r = await this.netTerminal.PacketTerminal.SendAndReceive<PingPacket, PingPacketResponse>(this.containerAddress, new(), cancellationToken: cancellationToken);
        this.logger.GetWriter()?.Write($"Ping {this.containerAddress.ToString()}: {r.Result}");

        if (r.Result == NetResult.Success)
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    private readonly ILogger logger;
    private readonly LpService lpService;
    private readonly NetTerminal netTerminal;
    private NetAddress containerAddress;
}

/// <summary>
/// The options of <see cref="RestartRemoteContainerSubcommand"/>.
/// </summary>
public record RestartRemoteContainerOptions
{
    [SimpleOption("RunnerNode", Description = "Runner node", IsRequired = true)]
    public string RunnerNode { get; init; } = string.Empty;

    [SimpleOption("RemotePrivault", Description = "Private key or vault name for remote operation")]
    public string RemotePrivault { get; init; } = string.Empty;

    [SimpleOption("ContainerPort", Description = "Port number associated with the container")]
    public ushort ContainerPort { get; init; } = 0;

    public bool IsValidContainerPort => this.ContainerPort > 0;
}
