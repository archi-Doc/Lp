// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("get-netnode")]
public class GetNetNodeSubcommand : ISimpleCommand<GetNetNodeOptions>
{
    public GetNetNodeSubcommand(ILogger<GetNetNodeSubcommand> logger, NetTerminal netTerminal)
    {
        this.logger = logger;
        this.netTerminal = netTerminal;
    }

    public async Task Execute(GetNetNodeOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!NetAddress.TryParse(this.logger, options.Address, out var address))
        {
            return;
        }

        var node = await this.netTerminal.UnsafeGetNetNode(address);
        if (node is not null)
        {
            this.logger.GetWriter()?.Write($"{node.ToString()}");
        }
        else
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, options.Address);
        }
    }

    private readonly ILogger logger;
    private readonly NetTerminal netTerminal;
}

public record GetNetNodeOptions
{
    [SimpleOption("Address", Description = "Node address", IsRequired = true)]
    public string Address { get; init; } = string.Empty;
}
