// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.MergerClient;

/// <summary>
/// <c>create-credit</c> in <c>merger-client</c>: asks the merger to create a credit for the authority.
/// </summary>
[SimpleCommand("create-credit")]
public class CreateCreditCommand : ISimpleCommand<CreateCreditOptions>
{
    public CreateCreditCommand(ILogger<CreateCreditCommand> logger, NestedCommand nestedcommand)
    {
        this.logger = logger;
        this.nestedcommand = nestedcommand;
    }

    public async Task Execute(CreateCreditOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (this.nestedcommand.RobustConnection is not { } robustConnection ||
            this.nestedcommand.Authority is not { } authority)
        {
            return;
        }

        this.logger.GetWriter()?.Write(string.Empty);
        if (await robustConnection.Get(this.logger, cancellationToken) is not { } connection)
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
    private readonly NestedCommand nestedcommand;
}

/// <summary>
/// The options of <c>create-credit</c> in <c>merger-client</c>. There are none yet.
/// </summary>
public record CreateCreditOptions
{
}
