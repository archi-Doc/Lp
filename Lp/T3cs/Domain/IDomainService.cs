// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp.Net;

/// <summary>
/// The result of <see cref="IDomainService.GetOverview"/>: the number of peers in a domain, and the proof of one of them. No node returns it yet.
/// </summary>
[TinyhandObject]
public readonly partial record struct DomainOverview(
    [property: Key(0)] int NumberOfPeers,
    [property: Key(1)] PeerProof? peerProof);

/// <summary>
/// The network service for the domains of a node. The hash of its certificate identifies a domain.<br/>
/// Only <see cref="Scout"/> is implemented: the root of a domain returns a signed proof of the points of the owner who signed the token. The other methods return no data.
/// </summary>
[NetService]
public interface IDomainService : INetService
{
    Task<NetResultAndValue<DomainOverview>> GetOverview(ulong domainHash);

    Task<(bool IsPeer, MergedProof? NewProof)> Scout(ulong domainHash, CertificateToken<SignaturePublicKey>? token);

    Task<CertificateProof?> Exchange(ulong domainHash, CertificateProof? proof);

    void Radiate(ulong domainHash, CertificateProof proof, ref ResponseChannel<int> channel);
}
