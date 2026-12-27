// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.T3cs.Domain;

[SimpleCommand(CommandName)]
public class AddDomainSubcommand : ISimpleCommand<AddDomainSubcommand.Options>
{// Control -> context.AddSubcommand(typeof(Lp.Subcommands.SetCreditPeerSubcommand));
    private const string CommandName = "add-domain";
    private const string OptionName = "CertificateProof";

    public record Options
    {
        [SimpleOption("Name", Description = "Domain name", IsRequired = true)]
        public string Name { get; init; } = string.Empty;

        [SimpleOption("Code", Description = "Domain name", IsRequired = true)]
        public string Code { get; init; } = string.Empty;

        [SimpleOption("CertificateProof", Description = "", IsRequired = true)]
        public CertificateProof CertificateProof { get; init; } = CertificateProof.UnsafeConstructor();
    }

    // private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;
    private readonly DomainControl domainControl;

    public AddDomainSubcommand(IUserInterfaceService userInterfaceService, LpService lpService, DomainControl domainControl, SimpleParser parser)
    {
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;
        this.domainControl = domainControl;

        if (parser.TryGetOption(CommandName, OptionName, out var option))
        {
            option.Description = StringHelper.SerializeToString(Example.CertificateProof);
        }
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken).ConfigureAwait(false);
        if (seedKey is null)
        {
            return;
        }

        if (!options.CertificateProof.ValidateAndVerify(ValidationOption.IgnoreExpiration))
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidCertificateProof);
            return;
        }

        var assignment = new DomainAssignment(options.Name, options.Code, options.CertificateProof);
        var result = await this.domainControl.AddDomain(assignment, true, cancellationToken).ConfigureAwait(false);
    }
}
