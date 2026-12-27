// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.T3cs;

/// <summary>
/// Signs an <see cref="EvolProof"/> with a validity of one day, and shows the signed proof.
/// </summary>
[SimpleCommand("sign-evolproof")]
public class SignEvolProofSubcommand : ISimpleCommand<SignOptions>
{
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;

    public SignEvolProofSubcommand(IUserInterfaceService userInterfaceService, LpService lpService)
    {
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;
    }

    public async Task Execute(SignOptions options, string[] args, CancellationToken cancellationToken)
    {
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.KeyCode, cancellationToken);
        if (seedKey is null)
        {
            return;
        }

        // proof = TinyhandSerializer.DeserializeFromString<EvolProof>(SimpleParserHelper.TrimQuotesAndBracket(options.Proof));
        var proof = StringHelper.DeserializeFromString<EvolProof>(options.Proof);
        if (proof is null ||
            !seedKey.TrySignAndValidate(proof, Seconds.FromDays(1)))
        {// Signing sets the validity, so an unsigned proof can only be validated afterwards.
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidEvolProof);
            return;
        }

        // this.userInterfaceService.WriteLine($"Proof: {proof.ToString()}");
        var st = StringHelper.SerializeToString(proof);

        this.userInterfaceService.WriteLine();
        this.userInterfaceService.WriteLine(st);

        /*var credit = creditIdentity.ToCredit();
        if (credit is not null)
        {
            this.userInterfaceService.WriteLine($"Credit: {credit.ToString()}");
        }*/
    }
}

/// <summary>
/// The options of <see cref="SignEvolProofSubcommand"/>.
/// </summary>
public record SignOptions
{
    [SimpleOption("KeyCode", Description = "Key code (secret key, vault, authority)", IsRequired = true)]
    public string KeyCode { get; init; } = string.Empty;

    [SimpleOption("Proof", Description = "Proof", IsRequired = true)]
    public string Proof { get; init; } = string.Empty;
}
