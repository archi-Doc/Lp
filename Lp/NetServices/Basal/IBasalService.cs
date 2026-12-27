// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Collections;

namespace Lp.Net;

/// <summary>
/// The basic service that every node offers: the exchange of active nodes and credentials, and the name of the node.<br/>
/// The returned memory is rented from a pool, and the receiver has to return it.
/// </summary>
[NetService]
public interface IBasalService : INetService
{
    Task<BytePool.RentedMemory> GetActiveNodes();

    Task<BytePool.RentedMemory> DifferentiateNodes(ReadOnlyMemory<byte> memory);

    Task<string?> GetNodeInformation();
}
