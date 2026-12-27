// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests the equality of the value types, proofs and domain assignments of T3cs: a copy is equal and has the same hash code, also if members are missing.
/// </summary>
public class ObjectEqualityTest
{// Equals(T), Equals(object) and GetHashCode() must agree.
    private readonly SeedKey seedKey = SeedKey.NewSignature();
    private readonly SignaturePublicKey publicKey;
    private readonly Credit credit;
    private readonly Value value;

    public ObjectEqualityTest()
    {
        this.publicKey = this.seedKey.GetSignaturePublicKey();
        this.credit = new Credit(default, [this.publicKey]);
        this.value = new Value(this.publicKey, 1, this.credit);
    }

    public static TheoryData<ProofKey> ProofKeys => new(Enum.GetValues<ProofKey>());

    [Fact]
    public void Primitives()
    {
        Check(this.credit, new Credit(default, [this.publicKey, this.publicKey]));
        Check(this.value, new Value(this.publicKey, 2, this.credit));
        Check(this.value, new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, this.credit));
        Check(this.value, new Value(this.publicKey, 1, new Credit(default, [this.publicKey, this.publicKey])));
        Check(new CodeAndCredit("Code", this.credit), new CodeAndCredit("Code2", this.credit));
        Check(new CodeAndCredit("Code", this.credit), new CodeAndCredit("Code", new Credit(default, [this.publicKey, this.publicKey])));

        var order = new Order();
        typeof(Order).GetProperty(nameof(Order.Credit))!.SetValue(order, this.credit);
        Check(order, new Order());
    }

    [Fact]
    public void CryptoKeys()
    {
        var publicKey = this.publicKey;
        var mergerKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var otherPublicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var key = new CryptoKey(ref publicKey);
        Check(key, new CryptoKey(ref otherPublicKey));
        Check(key, new CryptoKey(ref publicKey, true)); // Another sub key

        var encryptedKey = new CryptoKey(this.seedKey, ref mergerKey);
        Check(encryptedKey, new CryptoKey(SeedKey.NewSignature(), ref mergerKey));
        Check(encryptedKey, key);

        var ownership = new CryptoOwnership(key, this.credit);
        Check(ownership, new CryptoOwnership(encryptedKey, this.credit));
        Check(ownership, new CryptoOwnership(key, new Credit(default, [this.publicKey, this.publicKey])));
    }

    [Fact]
    public void OwnerTokens()
    {
        var token = OwnerToken.UnsafeConstructor();
        token.PublicKey = this.publicKey;
        token.Signature = [1, 2, 3];
        token.SignedMics = 123;
        token.Salt = 456;
        typeof(OwnerToken).GetProperty(nameof(OwnerToken.Credit))!.SetValue(token, this.credit);
        Check(token, OwnerToken.UnsafeConstructor());
    }

    [Fact]
    public void Proofs()
    {
        var peerProof = new PeerProof(this.publicKey);
        Assert.True(this.seedKey.TrySign(peerProof, 60));
        Check(peerProof, new PeerProof(this.publicKey), static (x, y) => x.Equals(y));

        var linkProof = this.CreateLinkProof();
        Check(linkProof, new LinkProof(this.publicKey, this.value), static (x, y) => x.Equals(y));

        // The linker is compared, too.
        var otherKey = SeedKey.NewSignature().GetSignaturePublicKey();
        Check(new LinkProof(this.publicKey, this.value), new LinkProof(otherKey, this.value), static (x, y) => x.Equals(y));
    }

    [Fact]
    public void ProofsOfDifferentTypesAreDifferentObjects()
    {// Without a signature, the proofs of one owner have the same key and times.
        var otherKey = SeedKey.NewSignature().GetSignaturePublicKey();
        Proof[] proofs =
        [
            new ValueProof(this.value),
            new TransferProof(this.value),
            new PeerProof(this.publicKey),
            new OrderProof(this.publicKey),
            new LinkProof(this.publicKey, this.value),
            new LinkProof(otherKey, this.value),
            new EvolProof(this.publicKey, this.value, this.value, null),
            new TestLinkageProof(this.publicKey, this.value),
        ];

        foreach (var x in proofs)
        {
            foreach (var y in proofs)
            {
                Assert.Equal(ReferenceEquals(x, y), x.Equals((object)y));
            }
        }
    }

    [Theory]
    [MemberData(nameof(ProofKeys))]
    public void ProofsWithoutMembers(ProofKey key)
    {// A received proof may lack each of its members, or contain nil instead (the copy in Check).
        var proof = TinyhandSerializer.Deserialize<Proof>([0x81, (byte)key, 0x90])!; // { key: [] }
        Assert.Equal(default, proof.GetSignatureKey());
        Assert.True(proof.Equals((object)proof));
        Check(proof, new PeerProof(this.publicKey), static (x, y) => x.Equals(y));
    }

    [Fact]
    public void Contracts()
    {
        var contract = new Contract(this.CreateLinkProof(), 1, 2);
        Check(contract, new Contract(contract.Proof, 1, 3));
        Check(contract.StripProof(), contract);
        Check(default(Contract), contract);
        Check(new Contract(LinkProof.UnsafeConstructor(), 1, 2), contract);
    }

    [Fact]
    public void ADomainAssignmentEqualsItsCopy()
    {
        var assignment = TestDomain.Create("name", this.seedKey, "code");
        Check(assignment, TestDomain.Create("name", SeedKey.NewSignature(), "code"));

        var empty = StringHelper.DeserializeFromString<DomainAssignment>("{}")!; // The certificate has no members.
        Check(empty, assignment);
        Check(empty with { CertificateProof = new(MergedProof.UnsafeConstructor(), null!) }, assignment);
    }

    private static void Check<T>(T value, T other)
        where T : IEquatable<T>
        => Check(value, other, static (x, y) => x.Equals(y));

    private static void Check<T>(T value, T other, Func<T, T, bool> equals)
        where T : notnull
    {
        var copy = TinyhandSerializer.Deserialize<T>(TinyhandSerializer.Serialize(value))!;
        Assert.True(equals(value, copy));
        Assert.True(value.Equals((object)copy));
        Assert.Equal(value.GetHashCode(), copy.GetHashCode());
        Assert.Contains(copy, new HashSet<T> { value });

        Assert.False(equals(value, other));
        Assert.False(value.Equals((object)other));
        Assert.DoesNotContain(other, new HashSet<T> { value });

        Assert.False(value.Equals((object?)null));
        Assert.False(value.Equals(new object()));
    }

    private LinkProof CreateLinkProof()
    {
        var proof = new LinkProof(this.publicKey, this.value);
        Assert.True(this.seedKey.TrySign(proof, 60));
        return proof;
    }
}
