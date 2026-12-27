// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.T3cs.Domain;

/// <summary>
/// The command <c>show-domain-machine</c>. It only parses the kind, and shows nothing yet.
/// </summary>
[SimpleCommand("show-domain-machine")]
public class ShowDomainMachineSubcommand : ISimpleCommand<ShowDomainMachineOptions>
{// DomainMachine: CreditPeer, RelayPeer, DataPeer
    private readonly BigMachine bigMachine;

    public ShowDomainMachineSubcommand(BigMachine bigMachine)
    {
        this.bigMachine = bigMachine;
    }

    public async Task Execute(ShowDomainMachineOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!DomainMachineHelper.TryParseDomainMachineKind(options.Kind, out var kind))
        {
            return;
        }

        /*if (this.bigMachine.DomainMachine.TryGet(kind, out var machineInterface))
        {
            await machineInterface.Command.Show();
        }*/
    }
}

/// <summary>
/// The options of <c>show-domain-machine</c>.
/// </summary>
public record ShowDomainMachineOptions
{
    [SimpleOption("Kind", Description = "Domain machine kind (CreditMerger, CreditPeer...)", IsRequired = true)]
    public string Kind { get; init; } = string.Empty;
}
