// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.T3cs.Domain;

/// <summary>
/// The command <c>remove-domain</c>: removes all domains with the specified name from this node. The case of the name is ignored.
/// </summary>
[SimpleCommand("remove-domain")]
public class RemoveDomainSubcommand : ISimpleCommand<RemoveDomainSubcommand.Options>
{// Control -> context.AddSubcommand(typeof(Lp.Subcommands.SetCreditPeerSubcommand));
    /** <summary>The options of <c>remove-domain</c>.</summary> */
    public record Options
    {
        [SimpleOption("Name", Description = "Domain name", IsRequired = true)]
        public string Name { get; init; } = string.Empty;
    }

    private readonly DomainControl domainControl;

    public RemoveDomainSubcommand(DomainControl domainControl)
    {
        this.domainControl = domainControl;
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        this.domainControl.TryRemoveDomain(options.Name);
    }
}
