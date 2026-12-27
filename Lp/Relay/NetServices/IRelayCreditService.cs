// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// Lets a client set the address that belongs to a relay credit. There is no implementation yet.
/// </summary>
[NetService]
public partial interface IRelayCreditService : INetService
{
    Task<RelayStatus?> SetRelayStatus(Credit relayCredit, NetAddress address);
}
