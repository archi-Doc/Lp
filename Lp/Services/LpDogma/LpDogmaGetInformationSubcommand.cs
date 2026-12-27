// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// <c>lp-dogma-get-information</c>: shows the public keys of a node and its roles. Only the holder of the Lp key can execute it.
/// </summary>
[SimpleCommand("lp-dogma-get-information")]
public class LpDogmaGetInformationSubcommand : ISimpleCommand<ConnectNetNodeOptions>
{
    public LpDogmaGetInformationSubcommand(ILogger<LpDogmaGetInformationSubcommand> logger, AuthorityControl authorityControl, NetTerminal netTerminal)
    {
        this.logger = logger;
        this.authorityControl = authorityControl;
        this.netTerminal = netTerminal;
    }

    public async Task Execute(ConnectNetNodeOptions options, string[] args, CancellationToken cancellationToken)
    {
        using (var connectionAndService = await LpDogmaHelper.TryConnect(this.logger, this.authorityControl, this.netTerminal, options.NetNode, cancellationToken))
        {
            if (connectionAndService.IsFailure)
            {
                return;
            }

            var info = await connectionAndService.Service.GetInformation();
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while waiting for the response
                return;
            }

            if (info is null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, options.NetNode);
                return;
            }

            this.logger.GetWriter()?.Write($"Success");

            if (info.NodeKey.IsValid)
            {
                this.logger.GetWriter()?.Write($"NodeKey: {info.NodeKey}");
            }

            if (info.MergerKey.IsValid)
            {
                this.logger.GetWriter()?.Write($"MergerKey: {info.MergerKey}");
            }

            if (info.RelayMergerKey.IsValid)
            {
                this.logger.GetWriter()?.Write($"RelayMergerKey: {info.RelayMergerKey}");
            }

            if (info.LinkerKey.IsValid)
            {
                this.logger.GetWriter()?.Write($"LinkerKey: {info.LinkerKey}");
            }
        }
    }

    private readonly ILogger logger;
    private readonly AuthorityControl authorityControl;
    private readonly NetTerminal netTerminal;
}

/// <summary>
/// The node to which a command connects.
/// </summary>
public record ConnectNetNodeOptions
{
    [SimpleOption("NetNode", Description = "Net node", IsRequired = true)]
    public string NetNode { get; init; } = string.Empty;
}
