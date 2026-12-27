// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The public service of a <see cref="RelayMerger"/>: that of a merger, and the status of its relay credits. Nothing sets a status yet.
/// </summary>
[NetService]
public partial interface IRelayMergerService : IMergerService
{
    Task<RelayStatus?> GetRelayStatus(Credit relayCredit);
}
