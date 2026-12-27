// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Netsphere.Crypto;
using Netsphere.Interfaces;
using Netsphere.Packet;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("restart-remote-container")]
public class RestartRemoteContainerSubcommand : ISimpleCommand<RestartRemoteContainerOptions>
{
    private const int WaitIntervalInSeconds = 10;
    private const int PingIntervalInSeconds = 1;
    private const int PingRetries = 5;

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
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, options.RunnerNode);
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
        if (options.IsValidContainerPort && await this.Ping() == false)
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
            if (connection == null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, netNode.ToString());
                return;
            }

            var token = AuthenticationToken.CreateAndSign(seedKey, connection);
            var result = await connection.SetAuthenticationToken(token).ConfigureAwait(false);
            if (result != NetResult.Success)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Authorization);
                return;
            }

            var service = connection.GetService<IRemoteControl>();
            result = await service.Restart();
            this.logger.GetWriter()?.Write($"Restart: {result}");
            if (result != NetResult.Success)
            {
                return;
            }
        }

        // Wait
        this.logger.GetWriter()?.Write($"Waiting...");
        if (!await Task.TryDelay(TimeSpan.FromSeconds(WaitIntervalInSeconds), cancellationToken))
        {// Canceled
            return;
        }

        if (options.IsValidContainerPort)
        {// Ping container
            var sec = PingIntervalInSeconds;
            for (var i = 0; i < PingRetries; i++)
            {
                if (await this.Ping())
                {
                    return;
                }

                if (i == PingRetries - 1 ||
                    !await Task.TryDelay(TimeSpan.FromSeconds(sec), cancellationToken))
                {// No more retries, or canceled
                    return;
                }

                sec *= 2;
            }
        }
    }

    private async Task<bool> Ping()
    {
        var r = await this.netTerminal.PacketTerminal.SendAndReceive<PingPacket, PingPacketResponse>(this.containerAddress, new());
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
