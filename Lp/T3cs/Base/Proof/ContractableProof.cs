// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A proof that names a linker, so that a <see cref="Linkage"/> can join it to another proof.
/// </summary>
public abstract partial class ContractableProof : Proof
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public new const int ReservedKeyCount = Proof.ReservedKeyCount + 1;

    #region FieldAndProperty

    [Key(Proof.ReservedKeyCount + 0)]
    public SignaturePublicKey LinkerPublicKey { get; protected set; }

    #endregion

    public ContractableProof(SignaturePublicKey linkerPublicKey)
    {
        this.LinkerPublicKey = linkerPublicKey;
    }

    /// <summary>
    /// Tries to get the public key of the linker.
    /// </summary>
    /// <param name="linkerPublicKey">The key of the linker, which is not validated, or the default key if the method returns <c>false</c>.</param>
    /// <returns><c>true</c>, or <c>false</c> if the proof names no linker (<see cref="EmptyProof"/>).</returns>
    public virtual bool TryGetLinkerPublicKey(out SignaturePublicKey linkerPublicKey)
    {
        linkerPublicKey = this.LinkerPublicKey;
        return true;
    }

    /// <summary>
    /// Determines whether the proofs have the same signature, signature identifier, signing time, validity period, signature key and linker.<br/>
    /// The other content is not compared, so proofs that are not signed can be equal although they differ.
    /// </summary>
    /// <param name="other">The proof to compare with the current proof.</param>
    /// <returns><c>true</c> if the specified proof is equal to the current proof; otherwise, <c>false</c>.</returns>
    public bool Equals(ContractableProof? other)
    {
        if (other == null)
        {
            return false;
        }

        return this.SignId == other.SignId &&
            this.SignedMics == other.SignedMics &&
            this.ValiditySeconds == other.ValiditySeconds &&
            this.Signature.AsSpan().SequenceEqual(other.Signature) &&
            this.GetSignatureKey().Equals(other.GetSignatureKey()) &&
            this.LinkerPublicKey.Equals(other.LinkerPublicKey);
    }

    public override bool Equals(object? obj)
        => obj is ContractableProof other && other.GetType() == this.GetType() && this.Equals(other);

    public override int GetHashCode()
        => base.GetHashCode();
}
