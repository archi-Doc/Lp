// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

[NetObject]
internal class RelayMergerServiceAgent : MergerServiceAgentBase, IRelayMergerService
{
    public RelayMergerServiceAgent(RelayMerger merger)
        : base(merger)
    {
        this.relayMerger = merger;
    }

    private readonly RelayMerger relayMerger;

    Task<RelayStatus?> IRelayMergerService.GetRelayStatus(Lp.T3cs.Credit relayCredit)
        => this.relayMerger.GetRelayStatus(relayCredit);
}
