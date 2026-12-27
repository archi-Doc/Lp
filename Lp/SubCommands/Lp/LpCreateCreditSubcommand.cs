// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("lp-create-credit", Alias = "lpcc")]
public class LpCreateCreditSubcommand : ISimpleCommand<LpCreateCreditOptions>
{// lpcc A#Point@Identifier/Mergers: LpPublicKey#0@LpIdentifier/LpPublicKey -> A#InitialPoint@Identifier/Mergers
    public LpCreateCreditSubcommand(IUserInterfaceService userInterfaceService, ILogger<LpCreateCreditOptions> logger, LpService lpService)
    {
        this.userInterfaceService = userInterfaceService;
        this.logger = logger;
        this.lpService = lpService;
    }

    public async Task Execute(LpCreateCreditOptions options, string[] args, CancellationToken cancellationToken)
    {
        var lpSeedKey = await this.lpService.AuthorityControl.GetLpSeedKey(this.logger, cancellationToken);
        if (lpSeedKey is null)
        {
            return;
        }

        var r = await this.lpService.ParseAuthorityAndCredit(options.Source, cancellationToken);
        if (!r.IsSuccess)
        {
            this.userInterfaceService.WriteLine(HashedString.FromEnum(r.Code));
            return;
        }

        var publicKey = r.SeedKey.GetSignaturePublicKey();

        // LpPublicKey#0@LpIdentifier/LpPublicKey -> A#InitialPoint@Identifier/Mergers
        var value = new Value(LpConstants.LpPublicKey, 0, LpConstants.LpCredit);
        var targetIdentity = new CreditIdentity(default, publicKey, r.Credit.Mergers);
        var targetCredit = new Credit(targetIdentity.GetIdentifier(), targetIdentity.Mergers);
        var targetValue = new Value(targetIdentity.Originator, r.Point, targetCredit);

        this.userInterfaceService.WriteLine($"{this.GetType().Name}");
        this.userInterfaceService.WriteLine($"Credit:{r.Credit}");
        this.userInterfaceService.WriteLine($"Target value:{targetValue}");

        var evolProof = new EvolProof(default, value, targetValue, targetIdentity);
        if (!lpSeedKey.TrySignAndValidate(evolProof, 10))
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidEvolProof);
            return;
        }

        var b = evolProof.ValidateAndVerify();

        using (var connectionAndService = await this.lpService.ConnectAndAuthenticate<IMergerService>(r.Credit, r.SeedKey, default))
        {
            if (connectionAndService.IsFailure)
            {
                this.userInterfaceService.WriteLine(HashedString.FromEnum(connectionAndService.Result));
                return;
            }
        }
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly ILogger logger;
    private readonly LpService lpService;
}

public record LpCreateCreditOptions
{
    [SimpleOption("Source", Description = "Authority@Identifier/Mergers", IsRequired = true)]
    public string Source { get; init; } = string.Empty;
}
