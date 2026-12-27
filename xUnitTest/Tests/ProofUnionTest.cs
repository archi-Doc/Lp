// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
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

/// <summary>
/// Tests the union of <see cref="Proof"/>: every type is registered, so that its signature covers its content, and a proof without its members is rejected.
/// </summary>
public class ProofUnionTest
{
    private static readonly string[] MembersNotChecked =
    [// Not signed, except for the last one.
        nameof(Proof.Signature),
        nameof(EvolProof.DestinationIdentity), // Compared with the signed credit.
        nameof(CryptoTransferProof.SenderOriginalKey), // For the owner of the proof only.
        nameof(CryptoTransferProof.RecipientOriginalKey),
        nameof(NodeProof.IsAuthorized), // Signed at present, but it is not decided whether this stays so.
    ];

    public static TheoryData<ProofKey> ValidatedProofs { get; } = new(Enum.GetValues<ProofKey>().Where(x => x != ProofKey.TestLinkageProof)); // TestLinkageProof is always valid.

    [Fact]
    public void EveryProofTypeIsRegisteredInTheProofUnion()
    {// Signing serializes a proof as Proof. An unregistered type is written as a constant, so its signature would not cover its content.
        var registered = typeof(Proof).GetCustomAttributes<TinyhandUnionAttribute>(false).Select(x => x.SubType).ToHashSet();
        var types = typeof(Proof).Assembly.GetTypes()
            .Where(x => x.IsSubclassOf(typeof(Proof)) && !x.IsAbstract && x.IsDefined(typeof(TinyhandObjectAttribute), false))
            .ToArray();

        Assert.Contains(typeof(MergerProof), types);
        Assert.All(types, x => Assert.True(registered.Contains(x), $"{x.Name} is not registered in the Proof union."));
    }

    [Theory]
    [MemberData(nameof(ValidatedProofs))]
    public void AProofWithoutItsMembersIsRejected(ProofKey key)
    {// The deserializer leaves a missing member null, also if its type is not nullable.
        var proof = DeserializeWithoutMembers(key);
        Assert.Equal(key.ToString(), proof.GetType().Name);
        Assert.False(proof.ValidateAndVerify(ValidationOption.IgnoreExpiration));
        Assert.False(proof.TryGetCredit(out _));
        Assert.StartsWith(key.ToString(), proof.ToString());
    }

    [Fact]
    public void EveryProofTypeIsValidUntilItExpires()
    {
        var key = SeedKey.NewSignature();
        var proofs = CreateProofs(key);
        Assert.Equal(Enum.GetNames<ProofKey>().Order(), proofs.Select(x => x.GetType().Name).Order()); // Add a new proof type to CreateProofs().
        foreach (var x in proofs)
        {
            Assert.True(key.TrySign(x, 60), x.GetType().Name);
            var proof = TinyhandSerializer.DeserializeObject<Proof>(TinyhandSerializer.SerializeObject<Proof>(x))!;
            Assert.IsType(x.GetType(), proof);
            Assert.True(proof.ValidateAndVerify(), x.GetType().Name);
            if (proof is TestLinkageProof)
            {// Always valid
                continue;
            }

            Set(proof, nameof(Proof.SignedMics), proof.SignedMics - Mics.FromSeconds(120));
            Assert.False(proof.Validate(default), x.GetType().Name);
            Assert.True(proof.Validate(ValidationOption.IgnoreExpiration), x.GetType().Name);
        }
    }

    [Fact]
    public void TheSignatureCoversEveryMemberOfAProof()
    {
        var key = SeedKey.NewSignature();
        foreach (var proof in CreateProofs(key))
        {
            Assert.True(key.TrySignAndValidate(proof, 60));
            foreach (var x in proof.GetType().GetProperties().Where(x => x.IsDefined(typeof(KeyAttribute)) && !MembersNotChecked.Contains(x.Name)))
            {
                var name = $"{proof.GetType().Name}.{x.Name}";
                var original = x.GetValue(proof);
                Set(proof, x.Name, Change(original));
                Assert.True(proof.Validate(default) || proof is MergerProof, name); // Only the signature reveals the change. A merger cannot confirm its own validity.
                Assert.False(proof.ValidateAndVerify(), name);

                Set(proof, x.Name, original);
                Assert.True(proof.ValidateAndVerify(), name);
            }
        }
    }

    [Fact]
    public void EvidenceForAProofWithoutItsMembersIsRejected()
    {
        var proof = (ContractableProof)DeserializeWithoutMembers(ProofKey.LinkProof);
        var evidence = new ContractableEvidence(true, proof, proof, 1, 2);
        Assert.False(evidence.ValidateAndVerify(ValidationOption.IgnoreExpiration));
        Assert.False(SeedKey.NewSignature().TrySign(evidence));
        Assert.False(SeedKey.NewSignature().TrySign(evidence, 0));
    }

    [Fact]
    public void AMergerProofSignatureCoversTheProofContent()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        var signed = new MergerProof(publicKey);
        Assert.True(key.TrySign(signed, 60));
        Assert.True(signed.ValidateAndVerify());

        // Another proof with a copied signature must not be verified.
        var forged = new MergerProof(publicKey);
        Assert.True(forged.PrepareForSigning(ref publicKey, 3600));
        Assert.True(forged.SetSignature(new SignaturePair(0, signed.Signature)));
        Assert.False(forged.ValidateAndVerify());

        // A proof stored as Proof keeps its type and signature.
        var restored = TinyhandSerializer.DeserializeObject<Proof>(TinyhandSerializer.SerializeObject<Proof>(signed));
        Assert.IsType<MergerProof>(restored);
        Assert.True(restored.ValidateAndVerify());
    }

    [Fact]
    public void EvidenceForACreditWithoutMergersIsRejected()
    {// TestLinkageProof does not validate its value, so the evidence has to check the credit.
        var owner = SeedKey.NewSignature();
        var ownerKey = owner.GetSignaturePublicKey();
        var proof = new TestLinkageProof(ownerKey, new Value(ownerKey, 1, Credit.UnsafeConstructor()));
        Assert.True(owner.TrySign(proof, 60));
        Assert.True(proof.ValidateAndVerify());

        var now = Mics.GetCorrected();
        var evidence = new ContractableEvidence(true, proof, proof, now, now + Mics.FromSeconds(60));
        Assert.False(evidence.ValidateAndVerify()); // No merger signature would be required otherwise.
    }

    private static Proof[] CreateProofs(SeedKey key)
    {// The key is the owner, the first merger and the linker.
        var publicKey = key.GetSignaturePublicKey();
        var credit = new Credit(default, [publicKey, SeedKey.NewSignature().GetSignaturePublicKey()]);
        var value = new Value(publicKey, 10, credit);
        var node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2001:4860:4860::8888"), 50_000), Alternative.PublicKey);
        var mergedProof = new MergedProof(value);
        Assert.True(key.TrySign(mergedProof, 60));

        return
        [
            new EvolProof(publicKey, value, value, default),
            new MergedProof(value),
            new CertificateProof(mergedProof, node),
            new CredentialProof(publicKey, CredentialKind.Merger, new MergerState() { NetNode = node, Name = "name", }),
            new LinkProof(publicKey, value),
            new ValueProof(value),
            new CreateCreditProof(publicKey),
            new TransferProof(value),
            new DimensionProof(publicKey),
            new IdentificationProof(publicKey),
            new NodeProof(publicKey, node),
            new PeerProof(publicKey),
            new RequestMergeProof(credit, publicKey),
            new TestLinkageProof(publicKey, value),
            new TemplateProof(publicKey),
            new MergerProof(publicKey),
            new OrderProof(publicKey),
            new CryptoTransferProof(publicKey),
            new TransferProof2(credit, new CryptoKey(ref publicKey), new CryptoKey(ref publicKey)),
        ];
    }

    private static object Change(object? value)
    {// Another valid value. The owner and the mergers stay the same.
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        return value switch
        {
            null => new byte[] { 1, },
            bool x => !x,
            byte x => (byte)(x + 1),
            int x => x + 1,
            uint x => x + 1,
            long x => x + 1,
            double x => x + 0.1,
            string x => x + "a",
            Enum x => Enum.ToObject(x.GetType(), Convert.ToInt32(x) + 1),
            SignaturePublicKey => publicKey,
            CryptoKey => new CryptoKey(ref publicKey),
            Credit x => new Credit(LpConstants.LpIdentifier, x.MergerCount == 0 ? [publicKey] : x.Mergers),
            Value x => new Value(x.Owner, x.Point + 1, x.Credit),
            MergedProof x => new MergedProof((Value)Change(x.Value)),
            NetNode x => new NetNode(new NetAddress(IPAddress.Parse("8.8.4.4"), IPAddress.Parse("2001:4860:4860::8844"), 50_001), x.PublicKey),
            MergerState x => new MergerState() { NetNode = x.NetNode, Name = x.Name + "a", },
            _ => throw new NotSupportedException(value.GetType().Name),
        };
    }

    private static void Set(Proof proof, string name, object? value)
        => proof.GetType().GetProperty(name)!.DeclaringType!.GetProperty(name)!.SetValue(proof, value); // Only the deserializer and the signer set the members.

    private static Proof DeserializeWithoutMembers(ProofKey key)
    {// Only the members of Proof
        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteMapHeader(1);
            writer.Write((int)key);
            writer.WriteArrayHeader(4);
            writer.Write(new byte[CryptoSign.SignatureSize]); // Signature
            writer.Write(1); // SignId
            writer.Write(1L); // SignedMics
            writer.Write(60); // ValiditySeconds
            return TinyhandSerializer.DeserializeObject<Proof>(writer.FlushAndGetArray())!;
        }
        finally
        {
            writer.Dispose();
        }
    }
}
