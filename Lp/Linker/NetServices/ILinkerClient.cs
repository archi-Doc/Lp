// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

[NetService]
public partial interface ILinkerClient : INetService
{
    Task<T3csResultAndValue<MergeableLinkage>> Evol(EvolProof evolProof);
}

[NetObject]
internal class LinkerClientAgent : ILinkerClient
{
    Task<T3csResultAndValue<MergeableLinkage>> ILinkerClient.Evol(EvolProof evolProof)
    {
        throw new NotImplementedException();
    }
}
