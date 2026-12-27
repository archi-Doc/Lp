// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Creates the assignments of domains for tests.
/// </summary>
internal static class TestDomain
{
    /// <summary>
    /// Creates a domain with a valid certificate. The key is the owner and the only merger of its credit, so a node that has the key gets the root role.
    /// </summary>
    /// <param name="name">The name of the domain.</param>
    /// <param name="seedKey">The key.</param>
    /// <param name="code">The code that specifies the key of the domain.</param>
    /// <returns>The domain.</returns>
    public static DomainAssignment Create(string name, SeedKey seedKey, string code)
        => Create(name, seedKey, [seedKey], code);

    /// <summary>
    /// Creates a domain with a valid certificate.
    /// </summary>
    /// <param name="name">The name of the domain.</param>
    /// <param name="owner">The key of the owner, which signs the certificate.</param>
    /// <param name="mergers">The keys of the mergers of the credit. The holder of the first one has the root role.</param>
    /// <param name="code">The code that specifies the key of the domain.</param>
    /// <returns>The domain.</returns>
    public static DomainAssignment Create(string name, SeedKey owner, SeedKey[] mergers, string code)
    {
        var credit = new Credit(default, [.. mergers.Select(x => x.GetSignaturePublicKey())]);
        var mergedProof = new MergedProof(new Value(owner.GetSignaturePublicKey(), 1, credit));
        Assert.True(mergers[0].TrySignAndValidate(mergedProof, 60));

        var netNode = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_000), Alternative.PublicKey); // A certificate needs a public address. Nothing connects to it.
        var certificateProof = new CertificateProof(mergedProof, netNode);
        Assert.True(owner.TrySignAndValidate(certificateProof, 60));
        return new DomainAssignment(name, code, certificateProof);
    }

    /// <summary>
    /// Creates a domain whose certificate is neither signed nor valid.
    /// </summary>
    /// <param name="name">The name of the domain.</param>
    /// <param name="seedKey">The key.</param>
    /// <param name="code">The code that specifies the key of the domain.</param>
    /// <returns>The domain.</returns>
    public static DomainAssignment CreateUnsigned(string name, SeedKey seedKey, string code)
    {
        var publicKey = seedKey.GetSignaturePublicKey();
        var value = new Value(publicKey, 1, new Credit(default, [publicKey]));
        return new DomainAssignment(name, code, new CertificateProof(new MergedProof(value), new NetNode()));
    }
}
