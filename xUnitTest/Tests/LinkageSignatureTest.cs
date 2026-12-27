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

    private static (ContractableEvidence Evidence1, ContractableEvidence Evidence2, SeedKey Linker) CreateEvidences()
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
