// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.MergerRemote;

/// <summary>
/// <c>create-credit</c> in <c>merger-admin</c>: creates the credit of the <see cref="CreditIdentity"/> given as the first argument.
/// </summary>
[SimpleCommand("create-credit")]
public class CreateCreditSubcommand : ISimpleCommand
{
    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly NestedCommand nestedcommand;

    public CreateCreditSubcommand(ILogger<CreateCreditSubcommand> logger, IUserInterfaceService userInterfaceService, NestedCommand nestedcommand)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.nestedcommand = nestedcommand;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        if (await this.nestedcommand.RobustConnection.Get(this.logger, cancellationToken) is not { } connection)
        {
            return;
        }

        var creditIdentity = args.Length > 0 ? StringHelper.DeserializeFromString<CreditIdentity>(args[0]) : default;
        if (creditIdentity is null)
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidCreditIdentity);
            return;
        }

        this.userInterfaceService.WriteLine($"CreditIdentity: {creditIdentity.ToString()}");

        var service = connection.GetService<IMergerAdministration>();
        var r = await service.CreateCredit(creditIdentity);
        this.logger.GetWriter(r == T3csResult.Success ? LogLevel.Information : LogLevel.Error)?.Write($"{r.ToString()}");
    }
}
