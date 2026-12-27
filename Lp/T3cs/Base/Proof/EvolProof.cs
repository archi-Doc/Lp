// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.T3cs;

/// <summary>
/// The statement of an owner that <see cref="SourceValue"/> is converted into <see cref="DestinationValue"/>, usually in another credit (evol).<br/>
/// <see cref="DestinationIdentity"/> is optional. It must match the identifier of the destination credit, but the signature does not cover it.
/// </summary>
[TinyhandObject(AddAlternateKey = true)]
public partial class EvolProof : ContractableProof
{
    [Key(ContractableProof.ReservedKeyCount + 0)]
    public Value SourceValue { get; protected set; }

    [Key(ContractableProof.ReservedKeyCount + 1)]
    public Value DestinationValue { get; protected set; }

    [Key(ContractableProof.ReservedKeyCount + 2, Level = TinyhandWriter.DefaultSignatureLevel + 1)]
    public Identity? DestinationIdentity { get; protected set; }

    public EvolProof(SignaturePublicKey linkerPublicKey, Value sourceValue, Value destinationValue, Identity? destinationIdentity)
        : base(linkerPublicKey)
    {
        this.SourceValue = sourceValue;
        this.DestinationValue = destinationValue;
        this.DestinationIdentity = destinationIdentity;
    }

    public override SignaturePublicKey GetSignatureKey() => this.SourceValue?.Owner ?? default;

    public override bool Validate(ValidationOption validationOptions)
    {
        if (!base.Validate(validationOptions))
        {
            return false;
        }

        if (this.SourceValue is null || !this.SourceValue.Validate() ||
            this.DestinationValue is null || !this.DestinationValue.Validate())
        {
            return false;
        }

        if (this.DestinationIdentity is not null)
        {
            if (!this.DestinationIdentity.Validate())
            {
                return false;
            }

            var identifier = this.DestinationIdentity.GetIdentifier();
            if (!this.DestinationValue.Credit.Identifier.Equals(ref identifier))
            {
                return false;
            }
        }

        return true;
    }

    public override bool TryGetCredit([MaybeNullWhen(false)] out Credit credit)
    {
        credit = this.SourceValue?.Credit;
        return credit is not null;
    }

    public override bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds)
    {
        if (this.SourceValue is null || !this.SourceValue.Owner.Equals(ref publicKey))
        {// sign-evolproof signs a parsed proof before it is validated.
            return false;
        }

        return base.PrepareForSigning(ref publicKey, validitySeconds);
    }

    /// <summary>
    /// Determines whether the proofs have the same source and destination values. The linker, the identity and the signature are not compared.
    /// </summary>
    /// <param name="other">The proof to compare with the current proof.</param>
    /// <returns><c>true</c> if the values are equal; otherwise, <c>false</c>.</returns>
    public bool ContentEquals(EvolProof? other)
    {
        if (other == null)
        {
            return false;
        }

        return this.SourceValue.Equals(other.SourceValue) &&
            this.DestinationValue.Equals(other.DestinationValue);
    }
}
