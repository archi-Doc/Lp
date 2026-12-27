// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A <see cref="ContractableProof"/> about a value, which only the owner of the value can sign. So far, only a test derives from it.
/// </summary>
public abstract partial class ContractableProofWithValue : ContractableProof
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public new const int ReservedKeyCount = ContractableProof.ReservedKeyCount + 1;

    [Key(ContractableProof.ReservedKeyCount)]
    public Value Value { get; protected set; } = default!;

    public ContractableProofWithValue(SignaturePublicKey linkerPublicKey, Value value)
        : base(linkerPublicKey)
    {
        this.Value = value;
    }

    public override SignaturePublicKey GetSignatureKey() => this.Value?.Owner ?? default;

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

        return this.Value is not null && this.Value.Validate();
    }

    public override bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds)
    {
        if (!this.Value.Owner.Equals(ref publicKey))
        {
            return false;
        }

        return base.PrepareForSigning(ref publicKey, validitySeconds);
    }
}
