// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Net;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Asks the node in the first argument for its name, and shows it.
/// </summary>
[SimpleCommand("get-node-information")]
public class GetNodeInformationSubcommand : ISimpleCommand
{
    /// <summary>
    /// The maximum length of the text that is shown. The node decides what it sends.
    /// </summary>
    public const int MaxTextLength = 256;

    public GetNodeInformationSubcommand(ILogger<GetNodeInformationSubcommand> logger, IUserInterfaceService userInterfaceService, NetTerminal netTerminal)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.netTerminal = netTerminal;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        var nodeText = args.Length > 0 ? args[0] : string.Empty;
        if (!NetNode.TryParseNetNode(this.logger, nodeText, out var node))
        {
            return;
        }

        using (var connection = await this.netTerminal.Connect(node))
        {
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while connecting
                return;
            }

            if (connection == null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, node.ToString());
                return;
            }

            var service = connection.GetService<IBasalService>();
            var result = await service.GetNodeInformation();
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while waiting for the response
                return;
            }

            if (result is null)
            {// The request failed, or the node does not provide the service.
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, node.ToString());
                return;
            }

            result = result.CleanupInput();
            this.userInterfaceService.WriteLine(result.Length > MaxTextLength ? result.Substring(0, MaxTextLength) : result);
        }
    }

    private readonly NetTerminal netTerminal;
    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
}
