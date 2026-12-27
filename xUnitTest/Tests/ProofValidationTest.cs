// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Arc;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests the validation of proofs, evidences and linkages: the validity period, the permitted signers, and the values and members that a proof requires.
/// </summary>
public class ProofValidationTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void InvalidValidityIsRejectedBeforeSigning(int validity)
    {
        var key = SeedKey.NewSignature();
        var proof = new PeerProof(key.GetSignaturePublicKey());
        Assert.False(key.TrySign(proof, validity));
        Assert.Empty(proof.Signature);
        Assert.Equal(0, proof.SignedMics);
        var probe = new ProofProbe(validity);
        Assert.False(probe.Validate(ValidationOption.IgnoreSignatureBeforeSigning | ValidationOption.IgnoreExpiration));
    }

    [Theory]
    [InlineData(-30, true)]
    [InlineData(-120, false)] // Expired a minute ago.
    [InlineData(60, false)] // Signed in the future.
    public void AProofIsValidOnlyDuringItsPeriod(int signedSeconds, bool expected)
    {// The margin for different clocks is 5 seconds.
        var proof = new ProofProbe(60, 1, Mics.GetCorrected() + Mics.FromSeconds(signedSeconds));
        Assert.Equal(expected, proof.Validate(default));
        Assert.True(proof.Validate(ValidationOption.IgnoreExpiration));
    }

    [Fact]
    public void AProofNeedsASigningTimeAndAPermittedValidity()
    {
        var now = Mics.GetCorrected();
        Assert.True(new ProofProbe(LpConstants.DefaultProofMaxValiditySeconds, 1, now).Validate(default));
        Assert.False(new ProofProbe(LpConstants.DefaultProofMaxValiditySeconds + 1, 1, now).Validate(ValidationOption.IgnoreExpiration));

        Assert.False(new ProofProbe(60).Validate(ValidationOption.IgnoreExpiration));
        Assert.True(new ProofProbe(60).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
    }

    [Fact]
    public void TheProofsOfTheNodesAreValidForADayAtMost()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        foreach (var x in new Proof[] { new MergerProof(publicKey), new PeerProof(publicKey), new CredentialProof(publicKey, CredentialKind.Merger, CredentialProofTest.CreateState("Name")), })
        {
            Assert.False(key.TrySign(x, Seconds.FromDays(1) + 1));
            Assert.True(key.TrySignAndValidate(x, Seconds.FromDays(1)));
        }
    }

    [Fact]
    public void AProofAcceptsOnlyItsOwnSignature()
    {
        var key = SeedKey.NewSignature();
        var proof = new PeerProof(key.GetSignaturePublicKey());
        Assert.True(key.TrySign(proof, 60));
        Assert.False(proof.SetSignature(new(1, new byte[64]))); // For an evidence with several signatures.
        Assert.False(proof.SetSignature(new(0, null)));
        Assert.False(proof.SetSignature(default));
        Assert.True(proof.ValidateAndVerify());
    }

    [Fact]
    public void SigningAssignsAUniqueIdOnlyIfThereIsNone()
    {
        SignaturePublicKey publicKey = default;
        var proof = new ProofProbe(60);
        Assert.True(proof.PrepareForSigning(ref publicKey, 60));
        Assert.False(proof.SignId is 0 or Proof.ReusableSignId);

        foreach (var x in new[] { proof.SignId, Proof.ReusableSignId, 1, })
        {
            proof = new(60, x);
            Assert.True(proof.PrepareForSigning(ref publicKey, 60));
            Assert.Equal(x, proof.SignId);
        }
    }

    [Theory]
    [InlineData(-1d, true)]
    [InlineData(0d, true)]
    [InlineData(1d, true)]
    [InlineData(-1.01d, false)]
    [InlineData(1.01d, false)]
    [InlineData(double.NaN, false)]
    public void ADimensionOutsideTheRangeIsRejected(double dimension, bool expected)
    {
        var key = SeedKey.NewSignature();
        var proof = new DimensionProof(key.GetSignaturePublicKey());
        typeof(DimensionProof).GetProperty(nameof(DimensionProof.Dimension))!.SetValue(proof, dimension); // Only the deserializer sets it.
        Assert.True(key.TrySign(proof, 60));

        var received = TinyhandSerializer.DeserializeObject<Proof>(TinyhandSerializer.SerializeObject<Proof>(proof));
        Assert.Equal(expected, received!.ValidateAndVerify());
    }

    [Fact]
    public void TamperedProofFailsVerification()
    {
        var key = SeedKey.NewSignature();
        var proof = new PeerProof(key.GetSignaturePublicKey());
        Assert.True(key.TrySign(proof, 60));
        Assert.True(proof.ValidateAndVerify());
        proof.Signature[0] ^= 1;
        Assert.False(proof.ValidateAndVerify());
    }

    [Fact]
    public void UnrelatedSignerWithTwoMergersIsRejectedWithoutThrowing()
    {
        var owner = SeedKey.NewSignature().GetSignaturePublicKey();
        var mergers = new[] { SeedKey.NewSignature().GetSignaturePublicKey(), SeedKey.NewSignature().GetSignaturePublicKey() };
        var value = new Value(owner, 1, new Credit(default, mergers));
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(new SignerProbe(value, 0).PrepareForSigning(ref publicKey, 60));
        Assert.False(new ContractSignerProbe(value, 0).PrepareForSigning(ref publicKey, 60));
        publicKey = mergers[1];
        var proof = new SignerProbe(value, 0);
        Assert.True(proof.PrepareForSigning(ref publicKey, 60));
        Assert.True(proof.Validate(ValidationOption.IgnoreExpiration));
        Assert.Equal(publicKey, proof.GetSignatureKey());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EachMergerCanSign(int count)
    {
        var mergers = Enumerable.Range(0, count).Select(_ => SeedKey.NewSignature().GetSignaturePublicKey()).ToArray();
        var value = new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, count == 0 ? Credit.UnsafeConstructor() : new Credit(default, mergers));
        for (var i = 0; i < count; i++)
        {
            var proof = new SignerProbe(value, 0);
            Assert.True(proof.PrepareForSigning(ref mergers[i], 60));
            Assert.Equal(i + 1, proof.Signer);
            Assert.Equal(mergers[i], proof.GetSignatureKey());

            var contractableProof = new ContractSignerProbe(value, 0);
            Assert.True(contractableProof.PrepareForSigning(ref mergers[i], 60));
            Assert.Equal(i + 1, contractableProof.Signer);
            Assert.Equal(mergers[i], contractableProof.GetSignatureKey());
        }

        var stranger = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(new SignerProbe(value, 0).PrepareForSigning(ref stranger, 60));
        Assert.False(new ContractSignerProbe(value, 0).PrepareForSigning(ref stranger, 60));
    }

    [Theory]
    [InlineData(PermittedSigner.Owner)]
    [InlineData(PermittedSigner.Merger)]
    [InlineData(PermittedSigner.LpKey)]
    public void OnlyAPermittedSignerIsAccepted(PermittedSigner permittedSigner)
    {
        var owner = SeedKey.NewSignature().GetSignaturePublicKey();
        var merger = SeedKey.NewSignature().GetSignaturePublicKey();
        var value = new Value(owner, 1, new Credit(default, [merger]));
        Check(PermittedSigner.Owner, 0, owner);
        Check(PermittedSigner.Merger, 1, merger);
        Check(PermittedSigner.LpKey, -1, LpConstants.LpPublicKey);

        void Check(PermittedSigner kind, int signer, SignaturePublicKey publicKey)
        {
            var expected = kind == permittedSigner;
            var proof = new SignerProbe(value, 0, permittedSigner);
            Assert.Equal(expected, proof.PrepareForSigning(ref publicKey, 60));
            var contractableProof = new ContractSignerProbe(value, 0, permittedSigner);
            Assert.Equal(expected, contractableProof.PrepareForSigning(ref publicKey, 60));
            if (expected)
            {
                Assert.Equal((signer, publicKey), (proof.Signer, proof.GetSignatureKey()));
                Assert.Equal((signer, publicKey), (contractableProof.Signer, contractableProof.GetSignatureKey()));
            }

            // A received proof names its signer itself.
            proof = new(value, signer, permittedSigner);
            Assert.Equal(expected, proof.Validate(ValidationOption.IgnoreSignatureBeforeSigning));
            contractableProof = new(value, signer, permittedSigner);
            Assert.Equal(expected, contractableProof.Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(-2)]
    [InlineData(int.MaxValue)]
    public void SignerMustReferenceAnExistingMergerOrTheLpKey(int signer)
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var value = new Value(key, 1, new Credit(default, [key]));
        Assert.False(new SignerProbe(value, signer).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        Assert.False(new ContractSignerProbe(value, signer).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void ProofsWithoutAValueHaveASignatureKeyAndAreEqual(int signer)
    {// A missing value has no owner and no mergers.
        var key = signer == 0 ? default : LpConstants.LpPublicKey;
        Check(new SignerProbe(null!, signer), new SignerProbe(null!, signer), key);
        Check(new ContractSignerProbe(null!, signer), new ContractSignerProbe(null!, signer), key);
        Check(new ContractValueProbe(null!), new ContractValueProbe(null!), default);

        static void Check(Proof proof, Proof other, SignaturePublicKey key)
        {
            Assert.Equal(key, proof.GetSignatureKey());
            Assert.True(proof.Equals(other));
            Assert.True(proof.Equals((object)other));
        }
    }

    [Fact]
    public void MergedProofRejectsMissingMergerAndInvalidValue()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var value = new Value(key, 1, new Credit(default, [key]));
        Assert.False(new MergedProbe(value, 1).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        Assert.True(new MergedProbe(value, 0).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        Assert.False(new MergedProbe(new Value(key, 1, Credit.Default), 0).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
    }

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(LpConstants.MaxPoint, 1, true)]
    [InlineData(-5, 1, false)]
    [InlineData(LpConstants.MaxPoint + 1, 1, false)]
    [InlineData(1, 0, false)]
    public void AProofWithAValueFollowsItsValue(long point, int mergerCount, bool expected)
    {
        var owner = SeedKey.NewSignature();
        var publicKey = owner.GetSignaturePublicKey();
        var value = new Value(publicKey, point, mergerCount == 0 ? Credit.UnsafeConstructor() : new Credit(default, [publicKey]));
        Assert.Equal(expected, value.Validate());

        Assert.Equal(expected, owner.TrySignAndValidate(new ValueProof(value), 60));
        Assert.Equal(expected, owner.TrySignAndValidate(new TransferProof(value), 60));
        Assert.Equal(expected, new ContractValueProbe(value).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
    }

    [Fact]
    public void AValueNeedsAnOwner()
    {
        var credit = new Credit(default, [SeedKey.NewSignature().GetSignaturePublicKey()]);
        Assert.False(new Value(default, 1, credit).Validate());
    }

    [Fact]
    public void OnlyTheOwnerSignsAContractableProofWithAValue()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var otherKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var proof = new ContractValueProbe(new Value(publicKey, 1, new Credit(default, [otherKey])));
        Assert.False(proof.PrepareForSigning(ref otherKey, 60));
        Assert.True(proof.PrepareForSigning(ref publicKey, 60));
        Assert.Equal(publicKey, proof.GetSignatureKey());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void AProofWithACreditFollowsItsCredit(int mergerCount, bool expected)
    {
        var owner = SeedKey.NewSignature();
        var publicKey = owner.GetSignaturePublicKey();
        var credit = mergerCount == 0 ? Credit.UnsafeConstructor() : new Credit(default, [publicKey]);
        Assert.Equal(expected, credit.Validate());

        Assert.Equal(expected, owner.TrySignAndValidate(new RequestMergeProof(credit, publicKey), 60));
        Assert.Equal(expected, owner.TrySignAndValidate(new TransferProof2(credit, new CryptoKey(ref publicKey), new CryptoKey(ref publicKey)), 60));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public void ATransferRequiresEveryMember(bool hasCredit, bool hasSender, bool hasRecipient, bool expected)
    {// The deserializer leaves a missing member null, also if its type is not nullable.
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var proof = new TransferProof2(
            hasCredit ? new Credit(default, [publicKey]) : default!,
            hasSender ? new CryptoKey(ref publicKey) : default!,
            hasRecipient ? new CryptoKey(ref publicKey) : default!);
        var signatureKey = proof.GetSignatureKey();
        Assert.True(proof.PrepareForSigning(ref signatureKey, 60));
        Assert.Equal(expected, proof.Validate(default));
    }

    [Fact]
    public void ATransferFollowsItsKeys()
    {
        var owner = SeedKey.NewSignature();
        var recipient = SeedKey.NewSignature();
        var ownerKey = owner.GetSignaturePublicKey();
        var recipientKey = recipient.GetSignaturePublicKey();
        var mergerKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var defaultKey = default(SignaturePublicKey);
        var credit = new Credit(default, [ownerKey]);

        Check(new(ref ownerKey), new(ref recipientKey), true);
        Check(new(ref ownerKey, true), new(ref recipientKey, true), true);
        Check(new(ref ownerKey), new(recipient, ref mergerKey), true); // Encrypted
        Check(new(ref ownerKey), new(recipient, ref mergerKey, true), true);
        Check(new(ref ownerKey), new(ref defaultKey), false);
        Check(new(ref ownerKey), CryptoKey.UnsafeConstructor(), false);
        Check(new(ref ownerKey), WithInvalidSubKey(new(ref recipientKey)), false);
        Check(WithInvalidSubKey(new(ref ownerKey)), new(ref recipientKey), false);

        void Check(CryptoKey sender, CryptoKey recipient, bool expected)
        {
            var proof = new TransferProof2(credit, sender, recipient);
            Assert.Equal(expected, owner.TrySignAndValidate(proof, 60));
            var received = TinyhandSerializer.DeserializeObject<Proof>(TinyhandSerializer.SerializeObject<Proof>(proof));
            Assert.Equal(expected, received!.ValidateAndVerify());
        }

        static CryptoKey WithInvalidSubKey(CryptoKey key)
        {
            SubKey(key) = 316; // The lower 10 bits are not the hash of the upper bits.
            return key;
        }
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public void AnEvolProofFollowsItsDestinationIdentity(bool hasOriginator, bool hasMerger, bool expected)
    {// No credit can be created from an invalid identity.
        var owner = SeedKey.NewSignature();
        var publicKey = owner.GetSignaturePublicKey();
        var identity = new CreditIdentity(default, hasOriginator ? publicKey : default, hasMerger ? [publicKey] : []);
        Assert.Equal(expected, identity.Validate());
        Assert.Equal(expected, Credit.TryCreate(identity, out _));

        var value = new Value(publicKey, 1, new Credit(identity.GetIdentifier(), [publicKey]));
        Assert.True(owner.TrySignAndValidate(new EvolProof(default, value, value, null), 60));
        Assert.Equal(expected, owner.TrySignAndValidate(new EvolProof(default, value, value, identity), 60));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void AMergerProofOfTheLpKeyFollowsItsMerger(bool hasMerger, bool expected)
    {// A merger that signs its own proof is checked by the signature.
        var lpPublicKey = LpConstants.LpPublicKey;
        var proof = new MergerProof(hasMerger ? SeedKey.NewSignature().GetSignaturePublicKey() : default, true);
        Assert.True(proof.PrepareForSigning(ref lpPublicKey, 60));
        Assert.Equal(expected, proof.Validate(default));
    }

    [Fact]
    public void TheBaseClassesWithoutARegisteredProofRequireAValue()
    {// The proofs of the union are tested in ProofUnionTest.
        Assert.False(new SignerProbe(default!, 0).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        Assert.False(new SignerProbe(default!, 0).TryGetCredit(out _));
        Assert.False(new ContractValueProbe(default!).Validate(ValidationOption.IgnoreSignatureBeforeSigning));
        Assert.False(new ContractValueProbe(default!).TryGetCredit(out _));
    }

    [Theory]
    [InlineData("MergedProof={0}, NetNode=\"{1}\"", true)]
    [InlineData("NetNode=\"{1}\"", false)]
    [InlineData("MergedProof=null, NetNode=\"{1}\"", false)]
    [InlineData("MergedProof={0}", false)]
    [InlineData("MergedProof={0}, NetNode=null", false)]
    public void ACertificateRequiresBothMembers(string members, bool expected)
    {
        var certificate = TestDomain.Create("n", SeedKey.NewSignature(), string.Empty).CertificateProof;
        var text = string.Format(members, StringHelper.SerializeToString(certificate.MergedProof), certificate.NetNode);
        var proof = StringHelper.DeserializeFromString<CertificateProof>($"{{SignedMics=1, ValiditySeconds=60, {text}}}");
        Assert.NotNull(proof);
        Assert.Equal(expected, proof.Validate(ValidationOption.IgnoreExpiration));
        Assert.False(proof.ValidateAndVerify(ValidationOption.IgnoreExpiration)); // Not signed
    }

    [Fact]
    public void ANodeProofFollowsItsNode()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        Assert.False(key.TrySignAndValidate(new NodeProof(publicKey, new NetNode()), 60));
        Assert.True(key.TrySignAndValidate(new NodeProof(publicKey, TestDomain.Create("n", key, string.Empty).CertificateProof.NetNode), 60));
    }

    [Fact]
    public void EvidenceRejectsNegativeMergerIndices()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        var proof = new TestLinkageProof(publicKey, new Value(publicKey, 1, new Credit(default, [publicKey])));
        Assert.True(key.TrySign(proof, 60));
        var evidence = new ContractableEvidence(true, proof, proof, Mics.GetCorrected(), Mics.GetCorrected() + Mics.FromSeconds(60));
        Assert.False(key.TrySign(evidence, -1));
        Assert.False(key.TrySign(evidence, 1));
        Assert.False(evidence.ValidateAndVerifyExceptProof(default, -1));
    }

    [Fact]
    public void LinkageVerifiesBothCreditsWhenReusingPooledEvidence()
    {
        var owner1 = SeedKey.NewSignature();
        var owner2 = SeedKey.NewSignature();
        var merger1 = SeedKey.NewSignature();
        var merger2 = SeedKey.NewSignature();
        var linker = SeedKey.NewSignature();
        var proof1 = new TestLinkageProof(linker.GetSignaturePublicKey(), new Value(owner1.GetSignaturePublicKey(), 1, new Credit(default, [merger1.GetSignaturePublicKey()])));
        var proof2 = new TestLinkageProof(linker.GetSignaturePublicKey(), new Value(owner2.GetSignaturePublicKey(), 2, new Credit(default, [merger2.GetSignaturePublicKey()])));
        Assert.True(owner1.TrySign(proof1, 60));
        Assert.True(owner2.TrySign(proof2, 60));
        var now = Mics.GetCorrected();
        var evidence1 = new ContractableEvidence(true, proof1, proof2, now, now + Mics.FromSeconds(60));
        var evidence2 = new ContractableEvidence(false, proof1, proof2, now, now + Mics.FromSeconds(60));
        Assert.True(merger1.TrySign(evidence1, 0));
        Assert.True(merger2.TrySign(evidence2, 0));
        Assert.True(Linkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));
        for (var i = 0; i < 10; i++)
        {
            Assert.True(linkage.ValidateAndVerify());
        }

        var copy = TinyhandSerializer.Deserialize<Linkage>(TinyhandSerializer.Serialize(linkage));
        Assert.True(copy!.ValidateAndVerify());
        copy.MergerSignature10![0] ^= 1;
        Assert.False(copy.ValidateAndVerify());
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "subKey")]
    private static extern ref uint SubKey(CryptoKey key);

    private sealed class ProofProbe : Proof
    {
        public ProofProbe(int validity, int signId = 0, long signedMics = 0)
        {
            this.ValiditySeconds = validity;
            this.SignId = signId;
            this.SignedMics = signedMics;
        }

        public override SignaturePublicKey GetSignatureKey() => default;
    }

    private sealed class SignerProbe : ProofWithSigner
    {
        public SignerProbe(Value value, int signer, PermittedSigner permittedSigner = PermittedSigner.Merger | PermittedSigner.LpKey)
            : base(value)
        {
            this.Signer = signer;
            this.ValiditySeconds = 60;
            this.PermittedSigner = permittedSigner;
        }

        public override PermittedSigner PermittedSigner { get; }
    }

    private sealed class ContractSignerProbe : ContractableProofWithSigner
    {
        public ContractSignerProbe(Value value, int signer, PermittedSigner permittedSigner = PermittedSigner.Merger | PermittedSigner.LpKey)
            : base(default, value)
        {
            this.Signer = signer;
            this.ValiditySeconds = 60;
            this.PermittedSigner = permittedSigner;
        }

        public override PermittedSigner PermittedSigner { get; }
    }

    private sealed class ContractValueProbe : ContractableProofWithValue
    {
        public ContractValueProbe(Value value)
            : base(default, value)
        {
            this.ValiditySeconds = 60;
        }
    }

    private sealed class MergedProbe : MergedProof
    {
        public MergedProbe(Value value, byte index)
            : base(value)
        {
            this.MergerIndex = index;
            this.ValiditySeconds = 60;
        }
    }
}
