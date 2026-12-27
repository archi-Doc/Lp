// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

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
    /// Tries to get the linker public key associated with the proof.
    /// </summary>
    /// <param name="linkerPublicKey"> When this method returns, contains the linker public key if available; otherwise, <c>null</c>.</param>
    /// <returns><c>true</c> if the linker public key is available; otherwise, <c>false</c>.</returns>
    public virtual bool TryGetLinkerPublicKey(out SignaturePublicKey linkerPublicKey)
    {
        linkerPublicKey = this.LinkerPublicKey;
        return true;
    }

    /// <summary>
    /// Determines whether the specified <see cref="Proof"/> is equal to the current <see cref="Proof"/>.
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
