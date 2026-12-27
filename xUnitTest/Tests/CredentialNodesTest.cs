// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere;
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
    public void ACreditIsAuthorizedIfEachMergerHasACredential()
    {
        var nodes = new CredentialNodes();
        var merger1 = SeedKey.NewSignature();
        var merger2 = SeedKey.NewSignature();
        var key1 = merger1.GetSignaturePublicKey();
        var key2 = merger2.GetSignaturePublicKey();
        try
        {
            Assert.True(nodes.TryAdd(CreateEvidence(merger1)));
            Assert.True(nodes.CheckAuthorization(key1));
            Assert.False(nodes.CheckAuthorization(key2));
            Assert.True(nodes.CheckAuthorization(new Credit(default, [key1])));
            Assert.False(nodes.CheckAuthorization(new Credit(default, [key1, key2])));
            Assert.False(nodes.CheckAuthorization(new Credit(default, [key2, key1])));

            Assert.True(nodes.TryAdd(CreateEvidence(merger2)));
            Assert.True(nodes.CheckAuthorization(new Credit(default, [key1, key2])));
            foreach (var x in new[] { key1, key2, })
            {
                Assert.True(nodes.TryGet(x, out var evidence));
                Assert.Equal(x, evidence.CredentialKey);
            }
        }
        finally
        {
            Alias.Instance.Remove(key1);
            Alias.Instance.Remove(key2);
        }
    }

    [Fact]
    public void ValidateRemovesInvalidEvidencesWithTheirAliases()
    {
        var nodes = new CredentialNodes();
        var key = SeedKey.NewSignature();
        var unsignedKey = SeedKey.NewSignature();
        var evidence = CreateEvidence(key);
        try
        {
            Assert.True(nodes.TryAdd(evidence));
            Assert.True(nodes.TryAdd(CreateEvidence(unsignedKey, sign: false)));
            Assert.True(Alias.Instance.TryGetAliasFromPublicKey(unsignedKey.GetSignaturePublicKey(), out _));

            nodes.Validate();
            Assert.Equal([evidence], nodes.ToArray());
            Assert.True(Alias.Instance.TryGetAliasFromPublicKey(key.GetSignaturePublicKey(), out _));
            Assert.False(Alias.Instance.TryGetAliasFromPublicKey(unsignedKey.GetSignaturePublicKey(), out _));
        }
        finally
        {
            Alias.Instance.Remove(key.GetSignaturePublicKey());
            Alias.Instance.Remove(unsignedKey.GetSignaturePublicKey());
        }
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

    [Fact]
    public void ANewerLinkageOfTheSameLinkerReplacesTheOlderOne()
    {
        var linker = SeedKey.NewSignature();
        var older = CreateLinkage(linker);
        var newer = CreateLinkage(linker);
        while (newer.LinkedMics <= older.LinkedMics)
        {
            newer = CreateLinkage(linker);
        }

        var links = new CredentialLinks();
        Assert.True(links.TryAdd(older));
        Assert.True(links.TryAdd(newer));
        Assert.Equal([newer], links.ToArray());
        Assert.False(links.TryAdd(older));
        Assert.Equal([newer], links.ToArray());
    }

    [Fact]
    public void TheLinkageOfEachLinkerIsFound()
    {
        var links = new CredentialLinks();
        SeedKey[] linkers = [SeedKey.NewSignature(), SeedKey.NewSignature()];
        Assert.All(linkers, x => Assert.True(links.TryAdd(CreateLinkage(x))));
        foreach (var x in linkers)
        {
            Assert.True(links.TryGet(x.GetSignaturePublicKey(), out var linkage));
            Assert.Equal(x.GetSignaturePublicKey(), linkage.LinkerPublicKey);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnotherNodeGetsOnlyAValidLinkage(bool valid)
    {
        var linker = SeedKey.NewSignature();
        var linkage = CreateLinkage(linker);
        var source = new CredentialLinks();
        Assert.True(source.TryAdd(linkage));
        if (!valid)
        {
            linkage.MergerSignature10![0] ^= 1;
        }

        var links = new CredentialLinks();
        var result = await links.Integrate((request, _) => Task.FromResult(source.Differentiate(request)));
        Assert.Equal(valid, result.Result == IntegralityResult.Success);
        Assert.Equal(valid ? 1 : 0, links.ToArray().Length);
        Assert.Equal(valid, links.TryGet(linker.GetSignaturePublicKey(), out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidateRemovesALinkageWithAnExpiredProof(bool secondProof)
    {
        var linkage = CreateLinkage(SeedKey.NewSignature());
        var expired = CreateLinkage(SeedKey.NewSignature());
        var links = new CredentialLinks();
        Assert.True(links.TryAdd(linkage));
        Assert.True(links.TryAdd(expired));
        links.Validate();
        Assert.Equal(2, links.ToArray().Length);

        Expire(secondProof ? expired.Proof2 : expired.Proof1);
        links.Validate();
        Assert.Equal([linkage], links.ToArray());
    }

    [Fact]
    public void InvalidCredentialsAreRemovedWhenTheyAreLoaded()
    {
        var credentials = new Credentials();
        var key = SeedKey.NewSignature();
        var expiredKey = SeedKey.NewSignature();
        var linkage = CreateLinkage(key);
        var expiredLinkage = CreateLinkage(expiredKey);
        try
        {
            Assert.True(credentials.Nodes.TryAdd(CreateEvidence(key)));
            var evidence = CreateEvidence(expiredKey);
            Assert.True(credentials.Nodes.TryAdd(evidence));
            Assert.True(credentials.Links.TryAdd(linkage));
            Assert.True(credentials.Links.TryAdd(expiredLinkage));
            Expire(evidence.Proof);
            Expire(expiredLinkage.Proof1);

            var loaded = new Credentials(); // The service, which the deserializer uses.
            TinyhandSerializer.DeserializeObject(TinyhandSerializer.SerializeObject(credentials), ref loaded!);
            Assert.Equal([key.GetSignaturePublicKey()], loaded.Nodes.ToArray().Select(x => x.CredentialKey));
            Assert.Equal([linkage.LinkedMics], loaded.Links.ToArray().Select(x => x.LinkedMics));
        }
        finally
        {
            Alias.Instance.Remove(key.GetSignaturePublicKey());
            Alias.Instance.Remove(expiredKey.GetSignaturePublicKey());
        }
    }

    private static void Expire(Proof proof)
        => typeof(Proof).GetProperty(nameof(Proof.SignedMics))!.SetValue(proof, proof.SignedMics - Mics.FromSeconds(120)); // The proofs are valid for 60 seconds.

    private static LinkLinkage CreateLinkage(SeedKey linker)
    {
        var (evidence1, evidence2, _, _) = LinkageSignatureTest.CreateLinkEvidences(linker, linker);
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));
        return linkage;
    }

    private static VerifiedEvidence CreateEvidence(SeedKey seedKey, bool sign = true)
    {
        var name = "F" + Guid.NewGuid().ToString("N").Substring(0, 12);
        var proof = new CredentialProof(seedKey.GetSignaturePublicKey(), CredentialKind.Merger, CredentialProofTest.CreateState(name));
        if (sign)
        {
            Assert.True(seedKey.TrySignAndValidate(proof, 60));
        }

        return new(proof);
    }

    private static Task<bool> RunWithTimeout(Func<bool> func) // A deadlock fails the test instead of blocking the run.
        => Task.Run(func, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    /// <summary>
    /// An evidence that always passes the verification. The verification of a <see cref="CredentialEvidence"/> fails until the authorization of credentials is decided (B8).
    /// </summary>
    internal sealed class VerifiedEvidence : CredentialEvidence
    {
        public VerifiedEvidence(CredentialProof proof)
            : base(proof)
        {
        }

        public override bool ValidateAndVerify(ValidationOption validationOptions = default, int mergerIndex = LpConstants.MaxMergers)
            => true;
    }
}
