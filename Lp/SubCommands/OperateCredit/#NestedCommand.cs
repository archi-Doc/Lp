// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;
using SimpleCommandLine;
using SimplePrompt;

namespace Lp.Subcommands.OperateCredit;

/// <summary>
/// The nested console of <see cref="OperateCreditCommand"/>, which sets the properties before it opens the console.
/// </summary>
public class NestedCommand : NestedCommand<NestedCommand>
{
    public static void Configure(IUnitConfigurationContext context)
    {
        var t = typeof(NestedCommand);
        context.TryAddScoped(t);

        var group = context.GetCommandGroup(t);
        group.AddCommand(typeof(InspectSubcommand));
        group.AddCommand(typeof(TestSubcommand));
    }

    public NestedCommand(UnitContext context, IServiceProvider serviceProvider)
        : base(context, serviceProvider)
    {
        this.Prompt = "operate-credit > ";
    }

    public SeedKey? SeedKey { get; set; }

    public CreditIdentity? CreditIdentity { get; set; }

    public Credit? Credit { get; set; }
}

/// <summary>
/// Opens a nested console for the credit of a <see cref="CreditIdentity"/>, with the key that the code specifies.
/// </summary>
[SimpleCommand("operate-credit")]
public class OperateCreditCommand : ISimpleCommand<OperateCreditCommand.Options>
{
    private readonly IUserInterfaceService userInterfaceService;
    private readonly NestedCommand nestedcommand;
    private readonly LpService lpService;

    /// <summary>
    /// The options of <see cref="OperateCreditCommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Code", Description = LpConstants.CodeDescription, IsRequired = true)]
        public string Code { get; init; } = string.Empty;

        [SimpleOption("CreditIdentity", Description = "CreditIdentity", IsRequired = true)]
        public CreditIdentity CreditIdentity { get; init; } = CreditIdentity.UnsafeConstructor();
    }

    public OperateCreditCommand(IUserInterfaceService userInterfaceService, NestedCommand nestedcommand, LpService lpService)
    {
        this.userInterfaceService = userInterfaceService;
        this.nestedcommand = nestedcommand;
        this.lpService = lpService;
    }

    public async Task Execute(OperateCreditCommand.Options options, string[] args, CancellationToken cancellationToken)
    {
        // Code
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken);
        if (seedKey is null)
        {
            return;
        }

        this.nestedcommand.SeedKey = seedKey;
        this.nestedcommand.CreditIdentity = options.CreditIdentity;
        this.nestedcommand.Credit = options.CreditIdentity.ToCredit();
        if (this.nestedcommand.Credit is null)
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidCreditIdentity);
            return;
        }

        this.userInterfaceService.WriteLine($"Credit: {this.nestedcommand.Credit}");
        this.userInterfaceService.WriteLine($"Seed key: {seedKey.GetSignaturePublicKey()}");

        await this.nestedcommand.MainAsync(cancellationToken);
    }
}
