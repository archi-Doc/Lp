// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Stats;
using SimpleCommandLine;

namespace Lp.Subcommands.T3cs;

/// <summary>
/// Creates a <see cref="CertificateProof"/>, in which a merger of a credit certifies the address of this node, and logs it.<br/>
/// The code must be the key of a merger of the credit.
/// </summary>
[SimpleCommand("new-certificate-proof")]
public partial class NewCertificateProofSubcommand : ISimpleCommand<NewCertificateProofSubcommand.Options>
{
    /// <summary>
    /// The options of <see cref="NewCertificateProofSubcommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Code", Description = "Code", IsRequired = false)]
        public string Code { get; init; } = string.Empty;

        [SimpleOption("Credit", Description = "Credit", IsRequired = true)]
        public Credit Credit { get; init; } = Credit.UnsafeConstructor();
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly ILogger logger;
    private readonly LpService lpService;
    private readonly NetStats netStats;

    public NewCertificateProofSubcommand(IUserInterfaceService userInterfaceService, ILogger<NewCertificateProofSubcommand> logger, LpService lpService, NetStats netStats)
    {
        this.userInterfaceService = userInterfaceService;
        this.logger = logger;
        this.lpService = lpService;
        this.netStats = netStats;
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        var node = this.netStats.GetOwnNetNode();
        if (!node.Validate())
        {// Failed to retrieve the IP address.
            this.userInterfaceService.WriteLineError(Hashed.Error.NoOwnAddress);
            return;
        }

        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken).ConfigureAwait(false);
        if (seedKey is null)
        {
            return;
        }

        this.userInterfaceService.WriteLine($"NetNode: {node}");

        MergedProof? mergedProof = default;
        var publicKey = seedKey.GetSignaturePublicKey();
        var mergerIndex = options.Credit.GetMergerIndex(ref publicKey);
        if (mergerIndex >= 0)
        {// Since the Merger's SeedKey is specified, create a MergedProof and self-sign it.
            this.userInterfaceService.WriteLine(Hashed.Subcommands.SelfSignMergedProof, mergerIndex);
            mergedProof = new MergedProof(new(publicKey, 1, options.Credit));
            if (!seedKey.TrySignAndValidate(mergedProof, 60))
            {
                mergedProof = default;
            }
        }

        if (mergedProof is null)
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.CertificateProofNotCreated);
            return;
        }

        // this.logger.GetWriter(LogLevel.Information)?.Write(StringHelper.SerializeToString(mergedProof));

        var certificateProof = new CertificateProof(mergedProof, node);
        if (!seedKey.TrySignAndValidate(certificateProof, 60))
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.CertificateProofNotCreated);
            return;
        }

        // this.userInterfaceService.WriteLine($"New certificate proof");
        var st = StringHelper.SerializeToString(certificateProof);
        this.logger.GetWriter(LogLevel.Information)?.Write(st);
        // var bin = TinyhandSerializer.SerializeObject(certificateProof);
        // this.logger.GetWriter(LogLevel.Information)?.Write($"{st.Length} {bin.Length}");
    }
}
