// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using ValueLink.Integrality;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="CredentialNodes"/>, <see cref="CredentialLinks"/> and <see cref="CredentialEvidence"/>: only a valid entry is added, and an alias is removed with the evidence that added it.
/// </summary>
public class CredentialNodesTest
{
    [Fact]
    public void AnEmptyCreditIsNotAuthorized()
    {
        var nodes = new CredentialNodes();
        Assert.Equal(0, Credit.Default.MergerCount);
        Assert.False(nodes.CheckAuthorization(Credit.Default));
    }

    [Fact]
    public void AnUnknownMergerIsNotAuthorized()
    {
        var nodes = new CredentialNodes();
        var merger = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(nodes.CheckAuthorization(merger));
        Assert.False(nodes.CheckAuthorization(new Credit(default, [merger])));
        Assert.False(nodes.TryGet(merger, out _));
    }

    [Fact]
    public void ADefaultPublicKeyIsNotAuthorized()
    {
        var nodes = new CredentialNodes();
        Assert.False(nodes.CheckAuthorization(default(SignaturePublicKey)));
    }

    [Fact]
    public void UnsignedEvidenceIsRejected()
    {
        var nodes = new CredentialNodes();
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var proof = new CredentialProof(key, CredentialKind.Merger, new MergerState());
        Assert.False(nodes.TryAdd(new CredentialEvidence(proof)));
        Assert.Empty(nodes.ToArray());
    }

    [Fact]
    public void AnEvidenceWithoutAProofIsRejectedWithoutThrowing()
    {// A remote node can send nil as the proof.
        var evidence = TinyhandSerializer.Deserialize<CredentialEvidence>(TinyhandSerializer.Serialize(new CredentialEvidence(null!)));
        Assert.NotNull(evidence);
        Assert.Null(evidence.Proof);

        Assert.False(evidence.Validate(default));
        Assert.False(evidence.ValidateAndVerify());
        Assert.False(evidence.ValidateAndVerifyExceptProof(default));
        Assert.Equal(IntegralityResult.InvalidData, CredentialEvidence.Integrality.Default.IntegrateObject(new(), evidence));
        Assert.False(new CredentialNodes().TryAdd(evidence));
    }

    [Fact]
    public void AMergeableEvidenceWithoutAProofIsRejectedWithoutThrowing()
    {
        var evidence = TinyhandSerializer.Deserialize<MergeableEvidence>(TinyhandSerializer.Serialize(new MergeableEvidence(null!)));
        Assert.NotNull(evidence);
        Assert.Null(evidence.Proof);

        Assert.False(evidence.ValidateAndVerify());
        Assert.Equal(IntegralityResult.InvalidData, MergeableEvidence.Integrality.Default.IntegrateObject(new(), evidence));
    }

    [Fact]
    public void RemovingAnEvidenceKeepsAnAliasItDidNotAdd()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var existingAlias = "A" + Guid.NewGuid().ToString("N").Substring(0, 12);
        Alias.Instance.Add(existingAlias, key);
        try
        {
            var goshujin = new CredentialEvidence.GoshujinClass() { SyncAlias = true, };
            var evidence = new CredentialEvidence(new CredentialProof(key, CredentialKind.Merger, new MergerState() { Name = "B" + Guid.NewGuid().ToString("N").Substring(0, 12), }));
            using (goshujin.LockObject.EnterScope())
            {
                evidence.Goshujin = goshujin; // The key already has an alias, so none is added.
                evidence.Goshujin = null;
            }

            Assert.True(Alias.Instance.TryGetAliasFromPublicKey(key, out var alias));
            Assert.Equal(existingAlias, alias);
        }
        finally
        {
            Alias.Instance.Remove(key);
        }
    }

    [Fact]
    public void AnAliasAddedByAnEvidenceIsRemovedWithIt()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var name = "C" + Guid.NewGuid().ToString("N").Substring(0, 12);
        var goshujin = new CredentialEvidence.GoshujinClass() { SyncAlias = true, };
        var evidence = new CredentialEvidence(new CredentialProof(key, CredentialKind.Merger, new MergerState() { Name = name, }));
        using (goshujin.LockObject.EnterScope())
        {
            evidence.Goshujin = goshujin;
            Assert.True(Alias.Instance.TryGetAliasFromPublicKey(key, out var alias));
            Assert.Equal(name, alias);

            evidence.Goshujin = null;
        }

        Assert.False(Alias.Instance.TryGetAliasFromPublicKey(key, out _));
    }

    [Fact]
    public void ValidateLeavesAnEmptyCollectionUntouched()
    {
        var nodes = new CredentialNodes();
        nodes.Validate();
        Assert.Empty(nodes.ToArray());
    }

    [Fact]
    public void LinksStartEmptyAndReportUnknownLinkers()
    {
        var links = new CredentialLinks();
        links.Validate();
        Assert.Empty(links.ToArray());
        Assert.False(links.TryGet(SeedKey.NewSignature().GetSignaturePublicKey(), out _));
    }

    [Fact]
    public async Task AValidEvidenceIsAddedOnce()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var name = "D" + Guid.NewGuid().ToString("N").Substring(0, 12);
        var nodes = new CredentialNodes();
        var evidence = new VerifiedEvidence(new CredentialProof(key, CredentialKind.Merger, new MergerState() { Name = name, }));
        try
        {
            Assert.True(await RunWithTimeout(() => nodes.TryAdd(evidence)));
            Assert.True(nodes.TryGet(key, out var result));
            Assert.Same(evidence, result);
            Assert.False(nodes.TryAdd(evidence)); // Not newer than the stored one.
            Assert.Equal([evidence], nodes.ToArray());
        }
        finally
        {
            Alias.Instance.Remove(key);
        }
    }

    [Fact]
    public async Task AValidLinkageIsAddedOnce()
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, _, _) = LinkageSignatureTest.CreateLinkEvidences(linker, linker);
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));

        var links = new CredentialLinks();
        Assert.False(links.TryAdd(linkage)); // Not signed by the linker.
        Assert.True(linker.TrySign(linkage));
        Assert.True(await RunWithTimeout(() => links.TryAdd(linkage)));
        Assert.True(links.TryGet(linker.GetSignaturePublicKey(), out var result));
        Assert.Same(linkage, result);
        Assert.False(links.TryAdd(linkage)); // Not newer than the stored one.
        Assert.Equal([linkage], links.ToArray());

        var restored = TinyhandSerializer.Deserialize<CredentialLinks>(TinyhandSerializer.Serialize(links));
        Assert.True(Assert.Single(restored!.ToArray()).ValidateAndVerify());
    }

    [Fact]
    public void ALinkageWithoutProofsIsNotAdded()
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, _, _) = LinkageSignatureTest.CreateLinkEvidences(linker, linker);
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));

        var stranger = SeedKey.NewSignature().GetSignaturePublicKey();
        linkage.StripProof(ref stranger);
        var links = new CredentialLinks();
        Assert.False(links.TryAdd(linkage));
        Assert.Empty(links.ToArray());
    }

    private static Task<bool> RunWithTimeout(Func<bool> func) // A deadlock fails the test instead of blocking the run.
        => Task.Run(func, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    /// <summary>
    /// An evidence that always passes the verification. The verification of a <see cref="CredentialEvidence"/> fails until the authorization of credentials is decided (B8).
    /// </summary>
    private sealed class VerifiedEvidence : CredentialEvidence
    {
        public VerifiedEvidence(CredentialProof proof)
            : base(proof)
        {
        }

        public override bool ValidateAndVerify(ValidationOption validationOptions = default, int mergerIndex = LpConstants.MaxMergers)
            => true;
    }
}
