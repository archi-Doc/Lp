// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Crypto;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="SeedKeyExtensions"/>: which key can sign a proof, an evidence or a linkage, and which evidences form a linkage.
/// </summary>
public class SeedKeySigningTest
{
    [Fact]
    public void SigningAProofWithAPublicKeyRebindsItToTheSigner()
    {
        var owner = SeedKey.NewSignature();
        var stranger = SeedKey.NewSignature();
        var proof = new PeerProof(owner.GetSignaturePublicKey());

        // ProofWithPublicKey identifies its signer, so any key may sign and takes ownership.
        Assert.True(stranger.TrySign(proof, 60));
        Assert.Equal(stranger.GetSignaturePublicKey(), proof.GetSignatureKey());
        Assert.True(proof.ValidateAndVerify());

        Assert.True(owner.TrySign(proof, 60));
        Assert.Equal(owner.GetSignaturePublicKey(), proof.GetSignatureKey());
        Assert.True(owner.TrySignAndValidate(new PeerProof(owner.GetSignaturePublicKey()), 60));
    }

    [Fact]
    public void SigningAProofBoundToAValueRequiresAPermittedSigner()
    {
        var owner = SeedKey.NewSignature();
        var stranger = SeedKey.NewSignature();
        var ownerKey = owner.GetSignaturePublicKey();
        var value = new Value(ownerKey, 1, new Credit(default, [ownerKey]));

        Assert.False(stranger.TrySign(new TestLinkageProof(default, value), 60));
        Assert.True(owner.TrySign(new TestLinkageProof(default, value), 60));
    }

    [Fact]
    public void OnlyTheResponsibleKeyCanSignAProofOfAValue()
    {// Each role has its own key, so that a mistaken role is noticed.
        var owner = SeedKey.NewSignature();
        var recipient = SeedKey.NewSignature();
        SeedKey[] mergers = [SeedKey.NewSignature(), SeedKey.NewSignature()];
        var ownerKey = owner.GetSignaturePublicKey();
        var recipientKey = recipient.GetSignaturePublicKey();
        var credit = new Credit(default, [.. mergers.Select(x => x.GetSignaturePublicKey())]);
        var value = new Value(ownerKey, 1, credit);

        Check(new ValueProof(value), owner);
        Check(new TransferProof(value), owner);
        Check(new TransferProof2(credit, new CryptoKey(ref ownerKey), new CryptoKey(ref recipientKey)), owner);
        Check(new EvolProof(default, value, new Value(recipientKey, 1, credit), default), owner);
        Check(TestDomain.Create("n", owner, mergers, string.Empty).CertificateProof, owner);
        Check(new MergedProof(value), mergers);
        Check(new LinkProof(default, value), mergers);

        void Check(Proof proof, params SeedKey[] signers)
        {
            foreach (var x in new[] { owner, recipient, mergers[0], mergers[1], })
            {
                if (signers.Contains(x))
                {
                    Assert.True(x.TrySignAndValidate(proof, 60));
                    Assert.Equal(x.GetSignaturePublicKey(), proof.GetSignatureKey());
                }
                else
                {
                    var signature = proof.Signature;
                    Assert.False(x.TrySign(proof, 60));
                    Assert.Same(signature, proof.Signature);
                }
            }
        }
    }

    [Fact]
    public void SigningACertificateRequiresTheOwner()
    {
        var owner = SeedKey.NewSignature();
        var proof = TestDomain.Create("n", owner, string.Empty).CertificateProof;
        var signature = proof.Signature;

        Assert.False(SeedKey.NewSignature().TrySign(proof, 60));
        Assert.Same(signature, proof.Signature); // The valid signature is kept.
        Assert.True(proof.ValidateAndVerify());

        Assert.True(owner.TrySignAndValidate(proof, 60));
        Assert.NotSame(signature, proof.Signature);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void SigningRejectsAValidityOutsideTheAllowedRange(int validitySeconds)
    {
        var key = SeedKey.NewSignature();
        var proof = new PeerProof(key.GetSignaturePublicKey());
        Assert.False(key.TrySign(proof, validitySeconds));
        Assert.False(key.TrySignAndValidate(proof, validitySeconds));
    }

    [Fact]
    public void SigningEvidenceRequiresAMergerOfTheCredit()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var stranger = SeedKey.NewSignature();
        var evidence = CreateEvidence(owner, merger);

        Assert.False(stranger.TrySign(evidence));
        Assert.False(stranger.TrySign(evidence, 0));
        Assert.True(merger.TrySign(evidence, 0));
        Assert.NotNull(evidence.GetSignature(0));
    }

    [Fact]
    public void AReceivedEvidenceWithoutAProofCannotBeSigned()
    {// A remote node can send nil as the proof.
        Check(new CredentialEvidence(null!));
        Check(new MergeableEvidence(null!));
        Check(new MergedEvidence(null!, 1));

        static void Check<TEvidence>(TEvidence evidence)
            where TEvidence : Evidence
        {
            var received = TinyhandSerializer.Deserialize<TEvidence>(TinyhandSerializer.Serialize(evidence));
            Assert.NotNull(received);
            Assert.Null(received.BaseProof);

            var key = SeedKey.NewSignature();
            Assert.False(key.TrySign(received));
            Assert.False(key.TrySign(received, 0));
            Assert.Null(received.GetSignature(0));
            Assert.Equal("{  }", received.ToString());
        }
    }

    [Fact]
    public void SigningEvidenceIsIdempotent()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var evidence = CreateEvidence(owner, merger);

        Assert.True(merger.TrySign(evidence));
        var signature = evidence.GetSignature(0);
        Assert.NotNull(signature);

        // A second attempt keeps the existing signature instead of producing a new one.
        Assert.True(merger.TrySign(evidence));
        Assert.Same(signature, evidence.GetSignature(0));
    }

    [Fact]
    public void MergersSignEvidenceInOrder()
    {
        var owner = SeedKey.NewSignature();
        var merger0 = SeedKey.NewSignature();
        var merger1 = SeedKey.NewSignature();
        var evidence = CreateEvidence(owner, merger0, merger1);

        // A signature covers the signatures of the preceding mergers, so it cannot be created without them.
        Assert.False(merger1.TrySign(evidence));
        Assert.False(merger1.TrySign(evidence, 1));
        Assert.Null(evidence.GetSignature(1));

        Assert.True(merger0.TrySign(evidence));
        Assert.True(merger1.TrySign(evidence));
        Assert.True(evidence.ValidateAndVerify());
    }

    [Fact]
    public void AnEvidenceNeedsTheSignatureOfEveryMerger()
    {
        var owner = SeedKey.NewSignature();
        var mergers = Enumerable.Range(0, LpConstants.MaxMergers).Select(_ => SeedKey.NewSignature()).ToArray();
        var evidence = CreateEvidence(owner, mergers);
        for (var i = 0; i < mergers.Length; i++)
        {
            Assert.False(evidence.ValidateAndVerify());
            Assert.True(evidence.ValidateAndVerify(mergerIndex: i)); // Only the mergers before this one.
            Assert.False(evidence.ValidateAndVerify(mergerIndex: i + 1));

            Assert.True(mergers[i].TrySign(evidence));
            Assert.True(evidence.ValidateAndVerify(mergerIndex: i + 1));

            evidence.GetSignature(i)![0] ^= 1;
            Assert.False(evidence.ValidateAndVerify(mergerIndex: i + 1));
            evidence.GetSignature(i)![0] ^= 1;
        }

        Assert.True(evidence.ValidateAndVerify());
    }

    [Fact]
    public void AnEvidenceNeedsASignedProof()
    {// The signatures of the mergers do not replace the signature of the owner.
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var proof = new RequestMergeProof(new Credit(default, [merger.GetSignaturePublicKey()]), owner.GetSignaturePublicKey());
        Assert.True(owner.TrySign(proof, 60));
        proof.Signature[0] ^= 1;
        var evidence = new MergedEvidence(proof, 100);
        Assert.True(merger.TrySign(evidence));
        Assert.True(evidence.ValidateAndVerifyExceptProof(default));
        Assert.False(evidence.ValidateAndVerify());
    }

    [Fact]
    public void TheSignatureOfAMergerCoversTheContentOfTheEvidence()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var requestMergeProof = new RequestMergeProof(new Credit(default, [merger.GetSignaturePublicKey()]), owner.GetSignaturePublicKey());
        Assert.True(owner.TrySign(requestMergeProof, 60));
        Check(new MergedEvidence(requestMergeProof, 100), nameof(MergedEvidence.Point));

        var evidence = CreateEvidence(owner, [merger]);
        Check(evidence, nameof(ContractableEvidence.LinkedMicsId));
        Check(evidence, nameof(ContractableEvidence.ExpirationMics));

        void Check(Evidence evidence, string name)
        {
            Assert.True(merger.TrySign(evidence));
            Assert.True(evidence.ValidateAndVerify());
            var property = evidence.GetType().GetProperty(name)!;
            var value = (long)property.GetValue(evidence)!;
            property.SetValue(evidence, value + 1);
            Assert.False(evidence.ValidateAndVerify(), name);
            property.SetValue(evidence, value);
        }
    }

    [Fact]
    public void SigningEvidenceReplacesASignatureThatCannotBeVerified()
    {
        var owner = SeedKey.NewSignature();
        var merger0 = SeedKey.NewSignature();
        var merger1 = SeedKey.NewSignature();
        var evidence = CreateEvidence(owner, merger0, merger1);

        Assert.True(evidence.SetSignInternal(0, new byte[CryptoSign.SignatureSize]));
        Assert.True(merger1.TrySign(evidence)); // Covers the signature that is replaced next.
        Assert.True(merger0.TrySign(evidence));
        Assert.False(evidence.ValidateAndVerify());

        Assert.True(merger1.TrySign(evidence));
        Assert.True(evidence.ValidateAndVerify());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void SigningEvidenceRejectsAnOutOfRangeMergerIndex(int mergerIndex)
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        Assert.False(merger.TrySign(CreateEvidence(owner, merger), mergerIndex));
    }

    [Fact]
    public void SigningALinkageRequiresTheLinkerKey()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var linker = SeedKey.NewSignature();
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);

        var proof1 = new TestLinkageProof(linker.GetSignaturePublicKey(), new Value(ownerKey, 1, credit));
        var proof2 = new TestLinkageProof(linker.GetSignaturePublicKey(), new Value(ownerKey, 2, credit));
        Assert.True(owner.TrySign(proof1, 60));
        Assert.True(owner.TrySign(proof2, 60));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        var evidence1 = new ContractableEvidence(true, proof1, proof2, now, expiration);
        var evidence2 = new ContractableEvidence(false, proof1, proof2, now, expiration);
        Assert.True(merger.TrySign(evidence1));
        Assert.True(merger.TrySign(evidence2));
        Assert.True(Linkage.TryCreate(evidence1, evidence2, out var linkage));

        Assert.False(owner.TrySign(linkage));
        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());
    }

    [Fact]
    public void LinkageCreationRequiresExactlyOnePrimaryEvidence()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var linker = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);

        var proof = new TestLinkageProof(linker, new Value(ownerKey, 1, credit));
        Assert.True(owner.TrySign(proof, 60));
        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);

        var primary = new ContractableEvidence(true, proof, proof, now, expiration);
        var secondary = new ContractableEvidence(false, proof, proof, now, expiration);
        Assert.True(merger.TrySign(primary));
        Assert.True(merger.TrySign(secondary));

        Assert.False(Linkage.TryCreate(primary, primary, out _));
        Assert.False(Linkage.TryCreate(secondary, secondary, out _));

        // The order of the arguments does not matter.
        Assert.True(Linkage.TryCreate(secondary, primary, out var linkage));
        Assert.True(Linkage.TryCreate(primary, secondary, out var linkage2));
        Assert.Equal(linkage.LinkedMics, linkage2.LinkedMics);
    }

    [Fact]
    public void LinkageCreationRejectsMismatchedTimestamps()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var linker = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);

        var proof = new TestLinkageProof(linker, new Value(ownerKey, 1, credit));
        Assert.True(owner.TrySign(proof, 60));
        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);

        var primary = new ContractableEvidence(true, proof, proof, now, expiration);
        var secondary = new ContractableEvidence(false, proof, proof, now + 1, expiration);
        Assert.True(merger.TrySign(primary));
        Assert.True(merger.TrySign(secondary));
        Assert.False(Linkage.TryCreate(primary, secondary, out _));

        var differentExpiration = new ContractableEvidence(false, proof, proof, now, expiration + 1);
        Assert.True(merger.TrySign(differentExpiration));
        Assert.False(Linkage.TryCreate(primary, differentExpiration, out _));
    }

    [Fact]
    public void EvidenceReportsTheMergerIndexOfAKnownMerger()
    {
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var evidence = CreateEvidence(owner, merger);

        var mergerKey = merger.GetSignaturePublicKey();
        var (proof, index) = evidence.GetMergerIndex(ref mergerKey);
        Assert.NotNull(proof);
        Assert.Equal(0, index);

        var strangerKey = SeedKey.NewSignature().GetSignaturePublicKey();
        (proof, index) = evidence.GetMergerIndex(ref strangerKey);
        Assert.Null(proof);
        Assert.Equal(0, index);
    }

    private static ContractableEvidence CreateEvidence(SeedKey owner, params SeedKey[] mergers)
    {
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [.. mergers.Select(x => x.GetSignaturePublicKey())]);
        var proof = new TestLinkageProof(default, new Value(ownerKey, 1, credit));
        Assert.True(owner.TrySign(proof, 60));
        var now = Mics.GetCorrected();
        return new ContractableEvidence(true, proof, proof, now, now + Mics.FromSeconds(60));
    }
}
