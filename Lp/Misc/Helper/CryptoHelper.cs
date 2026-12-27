// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Tinyhand.IO;

namespace Lp;

/// <summary>
/// Validates proofs and verifies their signatures.
/// </summary>
public static class CryptoHelper
{
    /// <summary>
    /// Validates the members of a proof, and verifies its signature.
    /// </summary>
    /// <param name="proof">The proof.</param>
    /// <param name="validationOptions">The checks of <see cref="Proof.Validate"/> to skip. The signature is always verified.</param>
    /// <returns><see langword="true"/> if the proof is valid and its signature is correct.</returns>
    public static bool ValidateAndVerify(this Proof proof, ValidationOption validationOptions = default)
    {
        if (!proof.Validate(validationOptions))
        {
            return false;
        }

        var writer = TinyhandWriter.CreateFromBytePool();
        writer.Level = TinyhandWriter.DefaultSignatureLevel;
        try
        {
            TinyhandSerializer.SerializeObject<Proof>(ref writer, proof, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);
            return proof.GetSignatureKey().Verify(span, proof.Signature);
        }
        finally
        {
            writer.Dispose();
        }
    }
}
