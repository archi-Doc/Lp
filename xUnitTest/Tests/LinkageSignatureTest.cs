// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Arc.Crypto;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Tinyhand.IO;
using Xunit;

namespace xUnitTest;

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

    [Fact]
    public void EvidencesWithDifferentProofsDoNotCreateALinkage()
    {// The first evidence does not verify the second proof.
        var owner = SeedKey.NewSignature();
        var merger = SeedKey.NewSignature();
        var linkerKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownerKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);

        var proof1 = new LinkProof(linkerKey, new Value(ownerKey, 1, credit));
        var proof2 = new LinkProof(linkerKey, new Value(ownerKey, 2, credit));
        Assert.True(merger.TrySign(proof1, 60));
        Assert.True(merger.TrySign(proof2, 60));
        var tampered = TinyhandSerializer.Deserialize<LinkProof>(TinyhandSerializer.Serialize(proof2))!;
        typeof(ContractableProofWithSigner).GetProperty(nameof(LinkProof.Value))!.SetValue(tampered, new Value(ownerKey, 1_000_000, credit));
        Assert.False(tampered.ValidateAndVerify());
        Assert.False(new Contract(proof2).Equals(new Contract(tampered)));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        var evidence1 = new ContractableEvidence(true, proof1, tampered, now, expiration);
        var evidence2 = new ContractableEvidence(false, proof1, proof2, now, expiration);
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
}
