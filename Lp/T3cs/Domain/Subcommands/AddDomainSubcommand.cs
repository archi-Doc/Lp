// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.T3cs.Domain;

/// <summary>
/// The command <c>add-domain</c>: verifies the certificate of a domain, and adds the domain to this node.
/// </summary>
[SimpleCommand(CommandName)]
public class AddDomainSubcommand : ISimpleCommand<AddDomainSubcommand.Options>
{// Control -> context.AddSubcommand(typeof(Lp.Subcommands.SetCreditPeerSubcommand));
    private const string CommandName = "add-domain";
    private const string OptionName = "CertificateProof";

    /// <summary>
    /// The options of <c>add-domain</c>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Name", Description = "Domain name", IsRequired = true)]
        public string Name { get; init; } = string.Empty;

        [SimpleOption("Code", Description = LpConstants.CodeDescription, IsRequired = true)]
        public string Code { get; init; } = string.Empty;

        [SimpleOption("CertificateProof", Description = "", IsRequired = true)]
        public CertificateProof CertificateProof { get; init; } = CertificateProof.UnsafeConstructor();
    }

    // private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly DomainControl domainControl;

    public AddDomainSubcommand(IUserInterfaceService userInterfaceService, DomainControl domainControl, SimpleParser parser)
    {
        this.userInterfaceService = userInterfaceService;
        this.domainControl = domainControl;

        if (parser.TryGetOption(CommandName, OptionName, out var option))
        {
            option.Description = StringHelper.SerializeToString(Example.CertificateProof);
        }
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(options.Code))
        {// DomainControl would add the domain without its key.
            this.userInterfaceService.WriteLineError(Hashed.Error.NoPrivateKey);
            return;
        }

        if (!options.CertificateProof.ValidateAndVerify(ValidationOption.IgnoreExpiration))
        {
            this.userInterfaceService.WriteLineError(Hashed.Subcommands.InvalidCertificateProof);
            return;
        }

        var assignment = new DomainAssignment(options.Name, options.Code, options.CertificateProof);
        var result = await this.domainControl.AddDomain(assignment, true, cancellationToken).ConfigureAwait(false);
        if (result == T3csResult.Success)
        {// A failure has already been reported.
            this.userInterfaceService.WriteLine(Hashed.Domain.Added, options.Name);
        }
    }
}
