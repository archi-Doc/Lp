// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Lets the holder of the remote key administrate a relay merger. There is no implementation yet.
/// </summary>
[NetService]
public partial interface IRelayMergerAdministration : IMergerAdministration
{
}

// Not a [NetObject]: it does not implement IRelayMergerAdministration, and IMergerAdministration is served by MergerAdministrationAgent.
internal class RelayMergerAdministrationAgent : MergerAdministrationAgent
{
    public RelayMergerAdministrationAgent(LpBase lpBase, RelayMerger merger)
        : base(lpBase, merger)
    {
    }
}
