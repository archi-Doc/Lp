// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Arc.Crypto;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Tinyhand.IO;
using ValueLink.Integrality;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="Linkage"/>, <see cref="AccountableLinkage"/> and <see cref="LinkLinkage"/>: which evidences form a linkage, the signature of the linker, and linkages with a hidden proof.
/// </summary>
public class LinkageSignatureTest
{
    private static readonly FieldInfo LinkerSignatureField = typeof(Linkage).GetField("linkerSignature", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public void DerivedLinkagesAreVerifiedWithTheLinkerSignature()
    {
        var (evidence1, evidence2, linker) = CreateEvidences();

        Assert.True(AccountableLinkage.TryCreate(evidence1, evidence2, out var accountable));
        Assert.True(linker.TrySign(accountable));
        Assert.True(accountable.ValidateAndVerify());

        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var link));
        Assert.True(linker.TrySign(link));
        Assert.True(link.ValidateAndVerify());

        Assert.True(MergeableLinkage.TryCreate(evidence1, evidence2, out var mergeable));
        Assert.True(linker.TrySign(mergeable));
        Assert.True(mergeable.ValidateAndVerify());

        Assert.True(EvolLinkage.TryCreate(evidence1, evidence2, out var evol));
        Assert.True(linker.TrySign(evol));
        Assert.True(evol.ValidateAndVerify());
    }

    [Fact]
    public void ALinkageNeedsTheSignaturesOfAllMergersOfBothSides()
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, mergers1, mergers2) = CreateEvidencesOfTwoCredits(linker);
        Assert.All(mergers1, x => Assert.True(x.TrySign(evidence1)));
        Assert.All(mergers2, x => Assert.True(x.TrySign(evidence2)));
        Assert.True(Linkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());

        foreach (var x in new[]
        {
            nameof(Linkage.MergerSignature10), nameof(Linkage.MergerSignature11), nameof(Linkage.MergerSignature12),
            nameof(Linkage.MergerSignature20), nameof(Linkage.MergerSignature21), nameof(Linkage.MergerSignature22),
        })
        {
            var property = typeof(Linkage).GetProperty(x)!;
            var signature = (byte[])property.GetValue(linkage)!;
            byte[] tampered = [.. signature];
            tampered[0] ^= 1;
            foreach (var y in new[] { null, tampered, })
            {
                property.SetValue(linkage, y);
                Assert.True(linker.TrySign(linkage)); // The signature of the linker does not replace the missing one.
                Assert.False(linkage.ValidateAndVerify(), x);
            }

            property.SetValue(linkage, signature);
        }

        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());
    }

    [Fact]
    public void EvidencesThatAreNotSignedByAllMergersDoNotCreateALinkage()
    {
        for (var side = 0; side < 2; side++)
        {// Only this side is incomplete.
            var (evidence1, evidence2, mergers1, mergers2) = CreateEvidencesOfTwoCredits(SeedKey.NewSignature());
            var (evidence, mergers) = side == 0 ? (evidence1, mergers1) : (evidence2, mergers2);
            var (otherEvidence, otherMergers) = side == 0 ? (evidence2, mergers2) : (evidence1, mergers1);
            Assert.All(otherMergers, x => Assert.True(x.TrySign(otherEvidence)));
            foreach (var x in mergers)
            {
                Assert.False(Linkage.TryCreate(evidence1, evidence2, out _));
                Assert.True(x.TrySign(evidence));
            }

            Assert.True(Linkage.TryCreate(evidence1, evidence2, out _));
        }
    }

    [Fact]
    public void TheOrderOfTheEvidencesDoesNotMatter()
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, mergers1, mergers2) = CreateEvidencesOfTwoCredits(linker);
        Assert.All(mergers1, x => Assert.True(x.TrySign(evidence1)));
        Assert.All(mergers2, x => Assert.True(x.TrySign(evidence2)));
        Assert.True(Linkage.TryCreate(evidence2, evidence1, out var linkage));
        Assert.Same(evidence1.Proof1, linkage.Proof1);
        Assert.Same(evidence2.Proof2, linkage.Proof2);
        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());
    }

    [Fact]
    public void ALinkerSignatureIsBoundToTheLinkageType()
    {
        var (evidence1, evidence2, linker) = CreateEvidences();
        Assert.True(AccountableLinkage.TryCreate(evidence1, evidence2, out var accountable));
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var link));
        Assert.True(linker.TrySign(accountable));

        link.SetSignInternal((byte[])LinkerSignatureField.GetValue(accountable)!);
        Assert.False(link.ValidateAndVerify());
    }

    [Fact]
    public void SignaturesOnBaseLinkagesAreUnchanged()
    {// Reproduce the previous signing (the static Linkage serializer at SignatureLevel - 1).
        var (evidence1, evidence2, linker) = CreateEvidences();
        Assert.True(Linkage.TryCreate(evidence1, evidence2, out var linkage));

        var signature = new byte[CryptoSign.SignatureSize];
        var writer = TinyhandWriter.CreateFromBytePool();
        writer.Level = Linkage.SignatureLevel - 1;
        try
        {
            TinyhandSerializer.SerializeObject<Linkage>(ref writer, linkage, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);
            linker.Sign(span, signature);
        }
        finally
        {
            writer.Dispose();
        }

        linkage.SetSignInternal(signature);
        Assert.True(linkage.ValidateAndVerify());

        Assert.True(linker.TrySign(linkage));
        Assert.Equal(signature, (byte[])LinkerSignatureField.GetValue(linkage)!); // Ed25519 signatures are deterministic.
    }

    [Fact]
    public void AClonedLinkageRemainsValid()
    {
        var (evidence1, evidence2, linker) = CreateEvidences();
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var link));
        Assert.True(linker.TrySign(link));

        var clone = TinyhandSerializer.CloneObject(link);
        Assert.NotNull(clone);
        Assert.True(clone.Contract1.IsProof);
        Assert.True(clone.Contract2.IsProof);
        Assert.True(clone.ValidateAndVerify());
    }

    [Fact]
    public void EvidencesWithACopyOfTheSameProofsCreateALinkage()
    {
        var (evidence1, evidence2, linker) = CreateEvidences();
        evidence2 = TinyhandSerializer.Deserialize<ContractableEvidence>(TinyhandSerializer.Serialize(evidence2))!;
        Assert.NotSame(evidence1.Proof2, evidence2.Proof2);
        Assert.True(Linkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EvidencesWithDifferentProofsDoNotCreateALinkage(bool secondProof)
    {// An evidence does not verify the proof of the other side.
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var linkerKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);

        var proof1 = new LinkProof(linkerKey, new Value(ownerKey, 1, credit));
        var proof2 = new LinkProof(linkerKey, new Value(ownerKey, 2, credit));
        Assert.True(merger.TrySign(proof1, 60));
        Assert.True(merger.TrySign(proof2, 60));
        var tampered = TinyhandSerializer.Deserialize<LinkProof>(TinyhandSerializer.Serialize(secondProof ? proof2 : proof1))!;
        typeof(ContractableProofWithSigner).GetProperty(nameof(LinkProof.Value))!.SetValue(tampered, new Value(ownerKey, 1_000_000, credit));
        Assert.False(tampered.ValidateAndVerify());
        Assert.False(new Contract(secondProof ? proof2 : proof1).Equals(new Contract(tampered)));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        var evidence1 = new ContractableEvidence(true, proof1, secondProof ? tampered : proof2, now, expiration);
        var evidence2 = new ContractableEvidence(false, secondProof ? proof1 : tampered, proof2, now, expiration);
        Assert.True(merger.TrySign(evidence1));
        Assert.True(merger.TrySign(evidence2));
        Assert.True(evidence1.ValidateAndVerify());
        Assert.True(evidence2.ValidateAndVerify());
        Assert.False(Linkage.TryCreate(evidence1, evidence2, out _));
    }

    [Theory]
    [InlineData(8)] // LinkedMics except for its last byte.
    [InlineData(16)] // LinkedMics, and ExpirationMics except for its last byte.
    public void AnIdentifierCannotTakeTheBytesOfTheTimes(int extraLength)
    {
        const long Mics1 = 0x00E3_0000_0000_0005; // 0xCF and 8 bytes. The last byte alone is a valid integer.
        const long Mics2 = 0x00E3_0000_0000_0106;
        var (evidence1, evidence2, linker) = CreateEvidences(Mics1, Mics2);
        Assert.True(AccountableLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));

        var stripped = TinyhandSerializer.Deserialize<AccountableLinkage>(ReplaceContract2(linkage, 0));
        Assert.NotNull(stripped);
        Assert.True(stripped.Contract2.IsIdentifier);
        Assert.Equal(Mics1, stripped.LinkedMics);
        Assert.Equal(Mics2, stripped.ExpirationMics);
        Assert.True(stripped.ValidateAndVerify());

        // The signed bytes are the same, but not the times.
        Assert.Throws<TinyhandException>(() => TinyhandSerializer.Deserialize<AccountableLinkage>(ReplaceContract2(linkage, extraLength)));
    }

    [Fact]
    public void ALinkageRequiresTheSameLinkerOnBothSides()
    {
        var linker1 = SeedKey.NewSignature();
        var linker2 = SeedKey.NewSignature();
        var (evidence1, evidence2, _, _) = CreateLinkEvidences(linker1, linker2);

        Assert.False(Linkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.Null(linkage);
        Assert.False(LinkLinkage.TryCreate(evidence1, evidence2, out var link));
        Assert.Null(link);
    }

    [Fact]
    public void ALinkageWithDifferentLinkersCannotBeSigned()
    {
        var linker1 = SeedKey.NewSignature();
        var linker2 = SeedKey.NewSignature();
        var (evidence1, _, _, _) = CreateLinkEvidences(linker1, linker2);

        var probe = new LinkageProbe(evidence1.Contract1, evidence1.Contract2);
        Assert.False(probe.Validate());
        Assert.False(linker1.TrySign(probe));
        Assert.False(linker2.TrySign(probe));
    }

    [Fact]
    public void ALinkageWithoutALinkerIsNotCreated()
    {// The proofs are valid, but the default key can never verify a signature.
        var merger = SeedKey.NewSignature();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);
        var proof = new LinkProof(default, new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, credit));
        Assert.True(merger.TrySignAndValidate(proof, 60));

        var now = Mics.GetCorrected();
        var evidence1 = new ContractableEvidence(true, proof, proof, now, now + Mics.FromSeconds(60));
        var evidence2 = new ContractableEvidence(false, proof, proof, now, now + Mics.FromSeconds(60));
        Assert.True(merger.TrySign(evidence1));
        Assert.True(merger.TrySign(evidence2));
        Assert.True(evidence1.ValidateAndVerify());
        Assert.True(evidence2.ValidateAndVerify());

        Assert.False(Linkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.Null(linkage);
        Assert.False(new LinkageProbe(evidence1.Contract1, evidence1.Contract2).Validate());
        Assert.False(new LinkageProbe(evidence1.Contract1.StripProof(), evidence1.Contract2).Validate());
        Assert.False(new LinkageProbe(evidence1.Contract1, evidence1.Contract2.StripProof()).Validate());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkageWithAHiddenProofIsSignedByItsLinker(bool hideProof1)
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, signer1, signer2) = CreateLinkEvidences(linker, linker);
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));

        var owner = hideProof1 ? signer2 : signer1;
        linkage.StripProof(ref owner);
        Assert.Equal(hideProof1, linkage.Contract1.IsIdentifier);
        Assert.Equal(!hideProof1, linkage.Contract2.IsIdentifier);

        Assert.False(SeedKey.NewSignature().TrySign(linkage));
        Assert.True(linker.TrySign(linkage));
        Assert.True(linkage.ValidateAndVerify());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkLinkageWithAHiddenProofCanBeStored(bool hideProof1)
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, signer1, signer2) = CreateLinkEvidences(linker, linker);
        Assert.True(evidence1.Proof1.TryGetCredit(out var credit));
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));
        Assert.Equal(credit, linkage.Credit1);
        Assert.Equal(credit, linkage.Credit2);

        var owner = hideProof1 ? signer2 : signer1;
        linkage.StripProof(ref owner);
        Assert.True(linkage.ValidateAndVerify());
        Assert.Equal(linker.GetSignaturePublicKey(), linkage.LinkerPublicKey);
        Assert.Equal(hideProof1 ? Credit.Default : credit, linkage.Credit1);
        Assert.Equal(hideProof1 ? credit : Credit.Default, linkage.Credit2);

        var goshujin = new LinkLinkage.GoshujinClass();
        Assert.Equal(IntegralityResult.Success, LinkLinkage.Integrality.Default.IntegrateObject(goshujin, linkage));

        var restored = TinyhandSerializer.Deserialize<LinkLinkage.GoshujinClass>(TinyhandSerializer.Serialize(goshujin));
        Assert.True(Assert.Single(restored!.GetArray()).ValidateAndVerify());
    }

    [Fact]
    public void ALinkLinkageWithoutProofsIsRejectedWithoutThrowing()
    {
        var linker = SeedKey.NewSignature();
        var (evidence1, evidence2, _, _) = CreateLinkEvidences(linker, linker);
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));

        var stranger = SeedKey.NewSignature().GetSignaturePublicKey();
        linkage.StripProof(ref stranger);
        Assert.Equal(default, linkage.LinkerPublicKey);
        Assert.Equal(IntegralityResult.InvalidData, LinkLinkage.Integrality.Default.IntegrateObject(new(), linkage));
    }

    [Fact]
    public void TheKeysOfALinkLinkageDoNotDependOnTheProofType()
    {
        var (evidence1, evidence2, linker) = CreateEvidences();
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        Assert.True(linker.TrySign(linkage));

        Assert.Equal(linker.GetSignaturePublicKey(), linkage.LinkerPublicKey);
        Assert.Equal(((TestLinkageProof)evidence1.Proof1).Value.Credit, linkage.Credit1);
        Assert.Equal(IntegralityResult.Success, LinkLinkage.Integrality.Default.IntegrateObject(new(), linkage));
    }

    internal static (ContractableEvidence Evidence1, ContractableEvidence Evidence2, SignaturePublicKey Signer1, SignaturePublicKey Signer2) CreateLinkEvidences(SeedKey linker1, SeedKey linker2)
    {// Each proof is signed by a different merger of the same credit, so that StripProof() can hide one of them.
        var merger1 = SeedKey.NewSignature();
        var merger2 = SeedKey.NewSignature();
        var credit = new Credit(default, [merger1.GetSignaturePublicKey(), merger2.GetSignaturePublicKey()]);
        var value = new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, credit);

        var proof1 = new LinkProof(linker1.GetSignaturePublicKey(), value);
        var proof2 = new LinkProof(linker2.GetSignaturePublicKey(), value);
        Assert.True(merger1.TrySign(proof1, 60));
        Assert.True(merger2.TrySign(proof2, 60));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        var evidence1 = new ContractableEvidence(true, proof1, proof2, now, expiration);
        var evidence2 = new ContractableEvidence(false, proof1, proof2, now, expiration);
        foreach (var x in new[] { evidence1, evidence2, })
        {
            Assert.True(merger1.TrySign(x));
            Assert.True(merger2.TrySign(x));
        }

        return (evidence1, evidence2, merger1.GetSignaturePublicKey(), merger2.GetSignaturePublicKey());
    }

    private static (ContractableEvidence Evidence1, ContractableEvidence Evidence2, SeedKey[] Mergers1, SeedKey[] Mergers2) CreateEvidencesOfTwoCredits(SeedKey linker)
    {// The mergers have not signed the evidences.
        var mergers1 = Enumerable.Range(0, LpConstants.MaxMergers).Select(_ => SeedKey.NewSignature()).ToArray();
        var mergers2 = Enumerable.Range(0, LpConstants.MaxMergers).Select(_ => SeedKey.NewSignature()).ToArray();
        var proof1 = CreateProof(mergers1);
        var proof2 = CreateProof(mergers2);
        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        return (new(true, proof1, proof2, now, expiration), new(false, proof1, proof2, now, expiration), mergers1, mergers2);

        LinkProof CreateProof(SeedKey[] mergers)
        {
            var credit = new Credit(default, [.. mergers.Select(x => x.GetSignaturePublicKey())]);
            var proof = new LinkProof(linker.GetSignaturePublicKey(), new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, credit));
            Assert.True(mergers[^1].TrySignAndValidate(proof, 60));
            return proof;
        }
    }

    private static byte[] ReplaceContract2(AccountableLinkage linkage, int extraLength)
    {// Replace the second contract by its identifier and the following bytes.
        byte[] times = [.. TinyhandSerializer.Serialize(linkage.LinkedMics), .. TinyhandSerializer.Serialize(linkage.ExpirationMics)];
        Assert.Equal(18, times.Length);
        var identifier = new byte[32 + extraLength];
        linkage.Contract2.GetHash(identifier.AsSpan(0, 32));
        times.AsSpan(0, extraLength).CopyTo(identifier.AsSpan(32));

        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            var source = TinyhandSerializer.Serialize(linkage);
            var reader = new TinyhandReader(source);
            var count = reader.ReadArrayHeader();
            writer.WriteArrayHeader(count);
            for (var i = 0; i < count; i++)
            {
                var start = reader.Consumed;
                reader.Skip();
                if (i == 1)
                {
                    writer.WriteArrayHeader(3);
                    writer.Write(identifier.AsSpan());
                    writer.Write(linkage.Contract2.Partial);
                    writer.Write(linkage.Contract2.Total);
                }
                else if (i == 2 && extraLength > 0)
                {
                    writer.Write((long)times[extraLength]);
                }
                else if (i == 3 && extraLength > 9)
                {
                    writer.Write((long)times[extraLength + 1]);
                }
                else
                {
                    writer.WriteRaw(source.AsSpan(start, reader.Consumed - start));
                }
            }

            return writer.FlushAndGetArray();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static (ContractableEvidence Evidence1, ContractableEvidence Evidence2, SeedKey Linker) CreateEvidences()
    {
        var now = Mics.GetCorrected();
        return CreateEvidences(now, now + Mics.FromSeconds(60));
    }

    private static (ContractableEvidence Evidence1, ContractableEvidence Evidence2, SeedKey Linker) CreateEvidences(long linkedMics, long expirationMics)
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

        var evidence1 = new ContractableEvidence(true, proof1, proof2, linkedMics, expirationMics);
        var evidence2 = new ContractableEvidence(false, proof1, proof2, linkedMics, expirationMics);
        Assert.True(merger.TrySign(evidence1));
        Assert.True(merger.TrySign(evidence2));
        return (evidence1, evidence2, linker);
    }

    private sealed class LinkageProbe : Linkage
    {
        public LinkageProbe(Contract contract1, Contract contract2)
        {
            this.Contract1 = contract1;
            this.Contract2 = contract2;
        }
    }
}
