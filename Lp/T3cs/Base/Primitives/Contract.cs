// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.T3cs;

#pragma warning disable SA1202 // Elements should be ordered by access

/// <summary>
/// One side of a <see cref="Linkage"/>: a proof with its partial and total points.<br/>
/// The proof can be replaced by its hash (<see cref="StripProof"/>) to hide it from the other side. The default value contains neither.
/// </summary>
[TinyhandObject]
public readonly partial struct Contract : IEquatable<Contract>, ITinyhandSerializable<Contract>
{
    #region FieldAndProperty

    [Key(0)]
    private readonly object? proofOrIdentifier; // null or ContractableProof or byte[32]

    [Key(1)]
    public readonly Point Partial;

    [Key(2)]
    public readonly Point Total;

    /// <summary>
    /// Gets the proof, or <see cref="EmptyProof.Instance"/> if the contract is empty or the proof is hidden.
    /// </summary>
    public ContractableProof Proof => this.proofOrIdentifier is ContractableProof proof ? proof : EmptyProof.Instance;

    public bool IsEmpty => this.proofOrIdentifier is null;

    public bool IsProof => this.proofOrIdentifier is ContractableProof;

    public bool IsIdentifier => this.proofOrIdentifier is byte[];

    #endregion

    public Contract(ContractableProof proof, Point partial, Point total)
    {
        this.proofOrIdentifier = proof;
        this.Partial = partial;
        this.Total = total;
    }

    public Contract(ContractableProof proof)
    {
        this.proofOrIdentifier = proof;
    }

    private Contract(byte[] identifier, Point partial, Point total)
    {
        this.proofOrIdentifier = identifier;
        this.Partial = partial;
        this.Total = total;
    }

    static void ITinyhandSerializable<Contract>.Serialize(ref TinyhandWriter writer, scoped ref Contract value, TinyhandSerializerOptions options)
    {
        if (options.IsSignatureMode)
        {
            if (value.proofOrIdentifier is ContractableProof)
            {
                // value.GetIdentifier(writer.Level); // Cannot use a thread static buffer.
                Span<byte> span = stackalloc byte[Identifier.Length];
                value.GetHash(span);
                writer.WriteRaw(span);
            }
            else if (value.proofOrIdentifier is byte[] identifier)
            {
                writer.WriteRaw(identifier);
            }
        }
        else
        {
            writer.WriteArrayHeader(3);

            if (value.proofOrIdentifier is byte[] identifier)
            {
                writer.Write(identifier);
            }
            else if (value.proofOrIdentifier is Proof proof)
            {
                TinyhandSerializer.SerializeObject(ref writer, proof, options);
            }
            else
            {
                writer.WriteNil();
            }

            writer.Write(value.Partial);
            writer.Write(value.Total);
        }
    }

    static unsafe void ITinyhandSerializable<Contract>.Deserialize(ref TinyhandReader reader, scoped ref Contract value, TinyhandSerializerOptions options)
    {
        var numberOfData = reader.ReadArrayHeader();
        options.Security.IncrementDepth(ref reader);
        try
        {
            if (numberOfData-- > 0 && !reader.TryReadNil())
            {
                var c = reader.NextCode;
                if (c == (byte)MessagePackCode.Bin8 || c == (byte)MessagePackCode.Bin16 || c == (byte)MessagePackCode.Bin32)
                {// byte[] Identifier
                    var identifier = reader.ReadBytesToArray();
                    if (identifier.Length != Identifier.Length)
                    {// The identifier is signed without its length, so another length would change the members that follow it.
                        throw new TinyhandException("The length of the contract identifier is invalid.");
                    }

                    Unsafe.AsRef(in value.proofOrIdentifier) = identifier;
                }
                else
                {// Proof
                    var proof = TinyhandSerializer.DeserializeAndReconstructObject<Proof>(ref reader, options);
                    if (proof is not ContractableProof)
                    {// Any other proof would not be signed.
                        throw new TinyhandException("The proof of the contract is not contractable.");
                    }

                    Unsafe.AsRef(in value.proofOrIdentifier) = proof;
                }
            }

            if (numberOfData-- > 0 && !reader.TryReadNil())
            {
                long vd;
                vd = reader.ReadInt64();
                fixed (long* ptr = &value.Partial)
                {
                    *ptr = vd;
                }
            }

            if (numberOfData-- > 0 && !reader.TryReadNil())
            {
                long vd;
                vd = reader.ReadInt64();
                fixed (long* ptr = &value.Total)
                {
                    *ptr = vd;
                }
            }

            while (numberOfData-- > 0)
            {
                reader.Skip();
            }
        }
        finally
        {
            reader.Depth--;
        }
    }

    static Contract ITinyhandCloneable<Contract>.Clone(scoped ref Contract value, TinyhandSerializerOptions options)
    {// The generated method ignores the members of a type with custom serialization, so a deep copy is implemented here.
        var clone = value;
        if (value.proofOrIdentifier is Proof proof)
        {// Proof is a union (abstract) type that does not support Clone(), so it is copied through serialization.
            var writer = TinyhandWriter.CreateFromBytePool();
            try
            {
                TinyhandSerializer.SerializeObject(ref writer, proof, options);
                writer.FlushAndGetReadOnlySpan(out var span, out _);
                var reader = new TinyhandReader(span);
                Unsafe.AsRef(in clone.proofOrIdentifier) = TinyhandSerializer.DeserializeObject<Proof>(ref reader, options);
            }
            finally
            {
                writer.Dispose();
            }
        }
        else if (value.proofOrIdentifier is byte[] identifier)
        {
            Unsafe.AsRef(in clone.proofOrIdentifier) = identifier.AsSpan().ToArray();
        }

        return clone;
    }

    public bool TryGetProof([MaybeNullWhen(false)] out ContractableProof proof)
    {
        if (this.proofOrIdentifier is ContractableProof p)
        {
            proof = p;
            return true;
        }

        proof = default;
        return false;
    }

    /// <summary>
    /// Gets a copy of the contract in which the proof is replaced by its hash.
    /// </summary>
    /// <returns>The copy, or the same contract if it contains no proof.</returns>
    public Contract StripProof()
    {
        if (!this.IsProof)
        {// Identifier or null
            return this;
        }

        var identifier = new byte[Identifier.Length];
        this.GetHash(identifier);
        return new(identifier, this.Partial, this.Total);
    }

    /// <summary>
    /// Gets the hash that identifies the contract. It covers the proof with its signature, and both amounts, and does not change if the proof is hidden.
    /// </summary>
    /// <param name="span32">The destination of 32 bytes. It is set to zero if the contract is empty.</param>
    public void GetHash(Span<byte> span32)
    {
        if (this.proofOrIdentifier is byte[] identifier)
        {
            identifier.AsSpan().CopyTo(span32);
        }
        else if (this.proofOrIdentifier is Proof proof)
        {
            var writer = TinyhandWriter.CreateFromBytePool();
            try
            {
                TinyhandSerializer.SerializeObject(ref writer, proof, TinyhandSerializerOptions.Signature);
                writer.Write(this.Partial);
                writer.Write(this.Total);

                writer.FlushAndGetReadOnlySpan(out var span, out _);
                Blake3.Get256Span(span, span32);
            }
            finally
            {
                writer.Dispose();
            }
        }
        else
        {
            span32.Clear();
        }
    }

    /// <summary>
    /// Determines whether the specified contract has the same amounts, and the same proof or identifier.<br/>
    /// Two proofs are the same if their whole content is, including the members that their signature does not cover.
    /// </summary>
    /// <param name="other">The contract to compare with the current contract.</param>
    /// <returns><c>true</c> if the contracts are equal; otherwise, <c>false</c>.</returns>
    public bool Equals(Contract other)
    {
        if (this.Partial != other.Partial ||
            this.Total != other.Total)
        {
            return false;
        }

        if (this.proofOrIdentifier is ContractableProof proof1 && other.proofOrIdentifier is ContractableProof proof2)
        {// The equality of proofs relies on their signatures, which are not verified yet, so the content is compared, too.
            return ReferenceEquals(proof1, proof2) ||
                (proof1.Equals(proof2) && HashEquals(this, other));
        }
        else if (this.proofOrIdentifier is byte[] identifier1 && other.proofOrIdentifier is byte[] identifier2)
        {
            return identifier1.AsSpan().SequenceEqual(identifier2.AsSpan());
        }
        else if (this.proofOrIdentifier is null && other.proofOrIdentifier is null)
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    public override bool Equals(object? obj)
        => obj is Contract other && this.Equals(other);

    public override int GetHashCode()
        => this.proofOrIdentifier switch
        {
            ContractableProof proof => HashCode.Combine(this.Partial, this.Total, proof),
            byte[] identifier => HashCode.Combine(this.Partial, this.Total, BitConverter.ToInt64(identifier)), // The identifier is a hash.
            _ => HashCode.Combine(this.Partial, this.Total),
        };

    private static bool HashEquals(Contract contract1, Contract contract2)
    {
        Span<byte> hash1 = stackalloc byte[Identifier.Length];
        Span<byte> hash2 = stackalloc byte[Identifier.Length];
        contract1.GetHash(hash1);
        contract2.GetHash(hash2);
        return hash1.SequenceEqual(hash2);
    }
}
