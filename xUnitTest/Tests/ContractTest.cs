// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Tinyhand.IO;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="Contract"/>, which is empty or has a proof or its identifier: hash, equality, serialization, copies, and the rejection of invalid data.
/// </summary>
public class ContractTest
{
    [Fact]
    public void AnEmptyContractExposesTheEmptyProofAndAZeroHash()
    {
        var contract = default(Contract);
        Assert.True(contract.IsEmpty);
        Assert.False(contract.IsProof);
        Assert.False(contract.IsIdentifier);
        Assert.Same(EmptyProof.Instance, contract.Proof);
        Assert.False(contract.TryGetProof(out _));

        Span<byte> hash = stackalloc byte[32];
        hash.Fill(0xff);
        contract.GetHash(hash);
        Assert.True(hash.TrimStart((byte)0).IsEmpty);
    }

    [Fact]
    public void StrippingAProofKeepsTheHashAndTheAmounts()
    {
        var contract = new Contract(CreateProof(), 12, 34);
        Assert.True(contract.IsProof);
        Assert.True(contract.TryGetProof(out var proof));
        Assert.NotNull(proof);

        Span<byte> expected = stackalloc byte[32];
        contract.GetHash(expected);

        var stripped = contract.StripProof();
        Assert.True(stripped.IsIdentifier);
        Assert.False(stripped.IsProof);
        Assert.Equal(12, stripped.Partial);
        Assert.Equal(34, stripped.Total);

        Span<byte> actual = stackalloc byte[32];
        stripped.GetHash(actual);
        Assert.True(expected.SequenceEqual(actual));

        // Stripping again is a no-op.
        Assert.True(stripped.Equals(stripped.StripProof()));
        Assert.True(default(Contract).Equals(default(Contract).StripProof()));
    }

    [Fact]
    public void TheHashCoversThePartialAndTotalAmounts()
    {
        var proof = CreateProof();
        Span<byte> first = stackalloc byte[32];
        Span<byte> second = stackalloc byte[32];
        new Contract(proof, 1, 2).GetHash(first);
        new Contract(proof, 1, 3).GetHash(second);
        Assert.False(first.SequenceEqual(second));
        new Contract(proof, 2, 2).GetHash(second);
        Assert.False(first.SequenceEqual(second));
    }

    [Fact]
    public void EqualityComparesAmountsAndKind()
    {
        var proof = CreateProof();
        Assert.True(new Contract(proof, 1, 2).Equals(new Contract(proof, 1, 2)));
        Assert.False(new Contract(proof, 1, 2).Equals(new Contract(proof, 9, 2)));
        Assert.False(new Contract(proof, 1, 2).Equals(new Contract(proof, 1, 9)));
        Assert.False(new Contract(proof, 1, 2).Equals(new Contract(proof, 1, 2).StripProof()));
        Assert.False(new Contract(proof, 1, 2).Equals(default(Contract)));
        Assert.True(new Contract(proof, 1, 2).StripProof().Equals(new Contract(proof, 1, 2).StripProof()));
        Assert.False(new Contract(proof, 1, 2).StripProof().Equals(new Contract(CreateProof(), 1, 2).StripProof()));
    }

    [Fact]
    public void EqualityComparesTheContentThatTheSignatureDoesNotCover()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        var identity = new CreditIdentity(default, publicKey, [publicKey]);
        var value = new Value(publicKey, 1, identity.ToCredit()!);
        var proof = new EvolProof(publicKey, value, value, identity);
        Assert.True(key.TrySign(proof, 60));

        var copy = TinyhandSerializer.Deserialize<EvolProof>(TinyhandSerializer.Serialize(proof))!;
        Assert.True(new Contract(proof).Equals(new Contract(copy)));

        typeof(EvolProof).GetProperty(nameof(EvolProof.DestinationIdentity))!.SetValue(copy, null);
        Assert.True(copy.ValidateAndVerify());
        Assert.False(new Contract(proof).Equals(new Contract(copy)));
        Assert.False(new Contract(copy).Equals(new Contract(proof)));
    }

    [Fact]
    public void SerializationRoundTripsBothProofAndIdentifierContracts()
    {
        var contract = new Contract(CreateProof(), 5, 6);
        var restored = TinyhandSerializer.Deserialize<Contract>(TinyhandSerializer.Serialize(contract));
        Assert.True(restored.IsProof);
        Assert.Equal(5, restored.Partial);
        Assert.Equal(6, restored.Total);

        var stripped = contract.StripProof();
        var restoredStripped = TinyhandSerializer.Deserialize<Contract>(TinyhandSerializer.Serialize(stripped));
        Assert.True(restoredStripped.IsIdentifier);
        Assert.True(stripped.Equals(restoredStripped));

        var restoredEmpty = TinyhandSerializer.Deserialize<Contract>(TinyhandSerializer.Serialize(default(Contract)));
        Assert.True(restoredEmpty.IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(40)]
    [InlineData(48)]
    public void AnIdentifierOfAnotherLengthIsRejected(int length)
    {
        var restored = TinyhandSerializer.Deserialize<Contract>(Serialize(new byte[32], null));
        Assert.True(restored.IsIdentifier);
        Assert.Equal(5, restored.Partial);
        Assert.Equal(6, restored.Total);

        Assert.Throws<TinyhandException>(() => TinyhandSerializer.Deserialize<Contract>(Serialize(new byte[length], null)));
    }

    [Fact]
    public void AProofThatIsNotContractableIsRejected()
    {
        var restored = TinyhandSerializer.Deserialize<Contract>(Serialize(null, CreateProof()));
        Assert.True(restored.IsProof);
        Assert.Equal(5, restored.Partial);
        Assert.Equal(6, restored.Total);

        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        foreach (var proof in new Proof[] { new ValueProof(new Value(publicKey, 1, new Credit(default, [publicKey]))), new PeerProof(publicKey), })
        {
            Assert.True(key.TrySign(proof, 60));
            Assert.Throws<TinyhandException>(() => TinyhandSerializer.Deserialize<Contract>(Serialize(null, proof)));
        }
    }

    [Fact]
    public void AdditionalMembersOfANewerVersionAreSkipped()
    {
        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteArrayHeader(2);
            for (var i = 0; i < 2; i++)
            {
                writer.WriteArrayHeader(5);
                writer.Write(new byte[32].AsSpan());
                writer.Write(5L + i);
                writer.Write(6L);
                writer.WriteArrayHeader(1);
                writer.Write(7L);
                writer.Write(8L);
            }

            var contracts = TinyhandSerializer.Deserialize<Contract[]>(writer.FlushAndGetArray())!;
            Assert.Equal([(5L, 6L), (6L, 6L)], contracts.Select(x => (x.Partial, x.Total)));
            Assert.All(contracts, x => Assert.True(x.IsIdentifier));
        }
        finally
        {
            writer.Dispose();
        }
    }

    [Fact]
    public void CloningKeepsTheProofOrIdentifierAndTheAmounts()
    {
        var contract = new Contract(CreateProof(), 5, 6);
        var clone = TinyhandSerializer.CloneObject(contract);
        Assert.True(clone.IsProof);
        Assert.Equal(5, clone.Partial);
        Assert.Equal(6, clone.Total);
        Assert.True(clone.Equals(contract));
        Assert.NotSame(contract.Proof, clone.Proof); // Deep copy

        var stripped = contract.StripProof();
        var strippedClone = TinyhandSerializer.CloneObject(stripped);
        Assert.True(strippedClone.IsIdentifier);
        Assert.True(strippedClone.Equals(stripped));

        Assert.True(TinyhandSerializer.CloneObject(default(Contract)).IsEmpty);
    }

    private static byte[] Serialize(byte[]? identifier, Proof? proof)
    {// The constructors of Contract accept neither an identifier nor a proof that is not contractable.
        var writer = TinyhandWriter.CreateFromBytePool();
        try
        {
            writer.WriteArrayHeader(3);
            if (identifier is not null)
            {
                writer.Write(identifier.AsSpan());
            }
            else
            {
                TinyhandSerializer.SerializeObject(ref writer, proof, TinyhandSerializerOptions.Standard);
            }

            writer.Write(5L);
            writer.Write(6L);
            return writer.FlushAndGetArray();
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static TestLinkageProof CreateProof()
    {
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        var proof = new TestLinkageProof(publicKey, new Value(publicKey, 1, new Credit(default, [publicKey])));
        Assert.True(key.TrySign(proof, 60));
        return proof;
    }
}
