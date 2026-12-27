// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.T3cs;

public static class SeedKeyExtensions
{
    public static bool TrySign(this SeedKey seedKey, Proof proof, int validitySeconds)
    {
        if (validitySeconds <= 0 || validitySeconds > proof.MaxValiditySeconds)
        {
            return false;
        }

        var writer = TinyhandWriter.CreateFromThreadStaticBuffer();
        writer.Level = TinyhandWriter.DefaultSignatureLevel;
        try
        {
            var publicKey = seedKey.GetSignaturePublicKey();
            if (!proof.PrepareForSigning(ref publicKey, validitySeconds))
            {
                return false;
            }

            TinyhandSerializer.SerializeObject<Proof>(ref writer, proof, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);

            var signature = new byte[CryptoSign.SignatureSize];
            seedKey.Sign(span, signature);
            return proof.SetSignature(new(0, signature));
        }
        finally
        {
            writer.Dispose();
        }
    }

    public static bool TrySignAndValidate(this SeedKey seedKey, Proof proof, int validitySeconds)
    {
        if (!TrySign(seedKey, proof, validitySeconds))
        {
            return false;
        }

        return proof.ValidateAndVerify();
    }

    /// <summary>
    /// Signs the evidence as the merger with the specified index.<br/>
    /// A signature covers the signatures of the preceding mergers, so they must sign first.
    /// </summary>
    /// <param name="seedKey">The key of the merger.</param>
    /// <param name="evidence">The evidence to be signed.</param>
    /// <param name="mergerIndex">The index of the merger in the credit of the proof.</param>
    /// <returns><see langword="true"/> if the evidence has the signature of the merger for its current content;<br/>
    /// <see langword="false"/> if the key does not belong to that merger, or a preceding merger has not signed yet.</returns>
    public static bool TrySign(this SeedKey seedKey, Evidence evidence, int mergerIndex)
    {
        if (!evidence.BaseProof.TryGetCredit(out var credit))
        {
            return false;
        }

        if ((uint)mergerIndex >= (uint)credit.MergerCount ||
            !credit.Mergers[mergerIndex].Equals(seedKey.GetSignaturePublicKey()))
        {
            return false;
        }

        for (var i = 0; i < mergerIndex; i++)
        {
            if (evidence.GetSignature(i) is null)
            {// A signature without the preceding ones can never be verified.
                return false;
            }
        }

        var writer = TinyhandWriter.CreateFromThreadStaticBuffer();
        writer.Level = TinyhandWriter.DefaultSignatureLevel + mergerIndex;
        try
        {
            ((ITinyhandSerializable)evidence).Serialize(ref writer, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);

            var sign = new byte[CryptoSign.SignatureSize];
            seedKey.Sign(span, sign);
            if (evidence.GetSignature(mergerIndex).AsSpan().SequenceEqual(sign))
            {// Signatures are deterministic, so the evidence is already signed.
                return true;
            }

            return evidence.SetSignInternal(mergerIndex, sign);
        }
        finally
        {
            writer.Dispose();
        }
    }

    /// <summary>
    /// Signs the evidence as the merger to which the key belongs. See <see cref="TrySign(SeedKey, Evidence, int)"/>.
    /// </summary>
    /// <param name="seedKey">The key of the merger.</param>
    /// <param name="evidence">The evidence to be signed.</param>
    /// <returns><see langword="true"/> if the evidence has the signature of the merger for its current content; otherwise, <see langword="false"/>.</returns>
    public static bool TrySign(this SeedKey seedKey, Evidence evidence)
    {
        if (!evidence.BaseProof.TryGetCredit(out var credit))
        {
            return false;
        }

        var publicKey = seedKey.GetSignaturePublicKey();
        var mergerIndex = credit.GetMergerIndex(ref publicKey);
        return TrySign(seedKey, evidence, mergerIndex);
    }

    public static bool TrySign(this SeedKey seedKey, ContractableEvidence evidence)
        => TrySign(seedKey, (Evidence)evidence);

    public static bool TrySign(this SeedKey seedKey, Linkage linkage)
    {
        if (!linkage.Proof1.TryGetLinkerPublicKey(out var linkerPublicKey))
        {
            return false;
        }

        if (!seedKey.GetSignaturePublicKey().Equals(linkerPublicKey))
        {
            return false;
        }

        var writer = TinyhandWriter.CreateFromThreadStaticBuffer();
        writer.Level = Linkage.SignatureLevel;
        try
        {// Serialize the runtime type at the same level as Linkage.ValidateAndVerify(), so that derived linkages can be verified.
            ((ITinyhandSerializable)linkage).Serialize(ref writer, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);

            var signature = new byte[CryptoSign.SignatureSize];
            seedKey.Sign(span, signature);
            linkage.SetSignInternal(signature);
            return true;
        }
        finally
        {
            writer.Dispose();
        }
    }
}
