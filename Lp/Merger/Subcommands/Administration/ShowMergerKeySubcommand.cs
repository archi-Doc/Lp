// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.MergerRemote;

/// <summary>
/// <c>show-merger-key</c> in <c>merger-admin</c>: shows the public key of the merger.
/// </summary>
[SimpleCommand("show-merger-key")]
public class ShowMergerKeySubcommand : ISimpleCommand
{
    private readonly ILogger logger;
    private readonly NestedCommand nestedcommand;

    public ShowMergerKeySubcommand(ILogger<ShowMergerKeySubcommand> logger, NestedCommand nestedcommand)
    {
        this.logger = logger;
        this.nestedcommand = nestedcommand;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        if (await this.nestedcommand.RobustConnection.Get(this.logger, cancellationToken) is not { } connection)
        {
            return;
        }

        var service = connection.GetService<IMergerAdministration>();
        var r = await service.GetMergerKey();
        if (cancellationToken.IsCancellationRequested)
        {// Canceled while waiting for the response
            return;
        }

        if (!r.IsValid)
        {// The call failed, or the connection is not authenticated.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, connection.DestinationNode.ToString());
            return;
        }

        this.logger.GetWriter()?.Write($"{r.ToString()}");
    }
}
