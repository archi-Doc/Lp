// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A <see cref="ContractableProof"/> about a value, signed by the owner of the value, a merger of its credit, or the Lp key.<br/>
/// The derived class selects which of them are permitted (<see cref="PermittedSigner"/>). Signing sets <see cref="Signer"/>, and fails with any other key.
/// </summary>
public abstract partial class ContractableProofWithSigner : ContractableProof
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public new const int ReservedKeyCount = ContractableProof.ReservedKeyCount + 2;

    #region FieldAndProperty

    public abstract PermittedSigner PermittedSigner { get; }

    [Key(ContractableProof.ReservedKeyCount + 0)]
    public Value Value { get; protected set; }

    /// <summary>
    /// Gets or sets the signer, which determines the key of the signature.<br/>
    /// <c>0</c>: the owner (<see cref="Value.Owner"/>).<br/>
    /// <c>1</c> to <c>Value.Credit.MergerCount</c>: the merger with the index <c>Signer - 1</c>.<br/>
    /// <c>-1</c>: the Lp key (<see cref="LpConstants.LpPublicKey"/>).<br/>
    /// Other values are not valid.
    /// </summary>
    [Key(ContractableProof.ReservedKeyCount + 1)]
    public int Signer { get; protected set; }

    #endregion

    public ContractableProofWithSigner(SignaturePublicKey linkerPublicKey, Value value)
        : base(linkerPublicKey)
    {
        this.Value = value;
    }

    public override SignaturePublicKey GetSignatureKey()
    {
        if (this.Signer == 0)
        {
            return this.Value?.Owner ?? default;
        }
        else if (this.Signer > 0 && this.Signer <= this.Value?.Credit.MergerCount)
        {
            return this.Value.Credit.Mergers[this.Signer - 1];
        }

        return LpConstants.LpPublicKey;
    }

    public override bool TryGetCredit([MaybeNullWhen(false)] out Credit credit)
    {
        credit = this.Value?.Credit;
        return credit is not null;
    }

    /*public override bool TryGetValue([MaybeNullWhen(false)] out Value value)
    {
        value = this.Value;
        return true;
    }*/

    public override bool Validate(ValidationOption validationOptions)
    {
        if (!base.Validate(validationOptions))
        {
            return false;
        }

        if (this.Value is null || !this.Value.Validate())
        {
            return false;
        }

        if (this.Signer == 0)
        {
            return this.PermittedSigner.HasFlag(PermittedSigner.Owner);
        }
        else if (this.Signer > 0 && this.Signer <= this.Value.Credit.MergerCount)
        {
            return this.PermittedSigner.HasFlag(PermittedSigner.Merger);
        }
        else if (this.Signer == -1)
        {
            return this.PermittedSigner.HasFlag(PermittedSigner.LpKey);
        }

        return false;
    }

    public override bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds)
    {
        var permittedSigner = this.PermittedSigner;

        if (permittedSigner.HasFlag(PermittedSigner.Owner) &&
            this.Value.Owner.Equals(ref publicKey))
        {// Owner
            this.Signer = 0;
            goto Success;
        }

        if (permittedSigner.HasFlag(PermittedSigner.LpKey) &&
                LpConstants.LpPublicKey.Equals(ref publicKey))
        {// LpKey
            this.Signer = -1;
            goto Success;
        }

        if (permittedSigner.HasFlag(PermittedSigner.Merger))
        {// Mergers
            var mergerIndex = this.Value.Credit.GetMergerIndex(ref publicKey);
            if (mergerIndex >= 0)
            {
                this.Signer = mergerIndex + 1;
                goto Success;
            }
        }

        return false;

Success:
        return base.PrepareForSigning(ref publicKey, validitySeconds);
    }
}
