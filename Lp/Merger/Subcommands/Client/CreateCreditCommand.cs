// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.MergerClient;

[SimpleCommand("create-credit")]
public class CreateCreditCommand : ISimpleCommand<CreateCreditOptions>
{
    public CreateCreditCommand(ILogger<CreateCreditCommand> logger, NetTerminal netTerminal, NestedCommand nestedcommand, AuthorityControl authorityControl, RobustConnection.Factory robustConnectionFactory)
    {
        this.logger = logger;
        this.netTerminal = netTerminal;
        this.nestedcommand = nestedcommand;
        this.authorityControl = authorityControl;
        this.robustConnectionFactory = robustConnectionFactory;
    }

    public async Task Execute(CreateCreditOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (this.nestedcommand.RobustConnection is not { } robustConnection ||
            this.nestedcommand.Authority is not { } authority)
        {
            return;
        }

        this.logger.GetWriter()?.Write(string.Empty);
        if (await robustConnection.Get(this.logger) is not { } connection)
        {
            return;
        }

        var service = connection.GetService<IMergerService>();

        var proof = new CreateCreditProof(default);
        authority.GetSeedKey().TrySign(proof, Seconds.FromDays(1));
        var param = new Merger.CreateCreditParams(proof);

        var response2 = await service.CreateCredit(param);
        if (response2.IsSuccess && response2.Value is { } result2)
        {
            this.logger.GetWriter()?.Write(result2.ToString());
        }
        else
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(response2.ToString() ?? string.Empty);
        }
    }

    private readonly ILogger logger;
    private readonly NetTerminal netTerminal;
    private readonly NestedCommand nestedcommand;
    private readonly AuthorityControl authorityControl;
    private readonly RobustConnection.Factory robustConnectionFactory;
}

public record CreateCreditOptions
{
}
