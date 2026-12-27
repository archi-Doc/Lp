// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The transfer of a value from its owner to <see cref="RecipientKey"/>. Not used yet.
/// </summary>
[TinyhandObject]
public partial class TransferProof : ProofWithValue
{
    public TransferProof(Value value)
        : base(value)
    {
    }

    [Key(ProofWithValue.ReservedKeyCount + 0)]
    public SignaturePublicKey RecipientKey { get; protected set; }
}

/// <summary>
/// A transfer inside a credit in which the keys of the sender and the recipient can be encrypted. It contains no points. Not used yet.<br/>
/// If <see cref="Sender"/> is encrypted, the proof can be signed and verified only after its key is decrypted.
/// </summary>
[TinyhandObject]
public partial class TransferProof2 : Proof
{
    [Key(Proof.ReservedKeyCount + 0)]
    public Credit Credit { get; protected set; }

    [Key(Proof.ReservedKeyCount + 1)]
    public CryptoKey Sender { get; protected set; }

    [Key(Proof.ReservedKeyCount + 2)]
    public CryptoKey Recipient { get; protected set; }

    public TransferProof2(Credit credit, CryptoKey sender, CryptoKey recipient)
    {
        this.Credit = credit;
        this.Sender = sender;
        this.Recipient = recipient;
    }

    public override SignaturePublicKey GetSignatureKey()
    {
        var publicKey = default(SignaturePublicKey);
        this.Sender?.TryGetPublicKey(out publicKey);
        return publicKey;
    }

    public override bool TryGetCredit([MaybeNullWhen(false)] out Credit credit)
    {
        credit = this.Credit;
        return credit is not null;
    }

    public override bool Validate(ValidationOption validationOptions)
    {
        if (!base.Validate(validationOptions))
        {
            return false;
        }

        return this.Credit is not null &&
            this.Credit.Validate() &&
            this.Sender is not null &&
            this.Sender.Validate() &&
            this.Recipient is not null &&
            this.Recipient.Validate();
    }

    public override bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds)
    {
        if (!this.GetSignatureKey().Equals(ref publicKey))
        {
            return false;
        }

        return base.PrepareForSigning(ref publicKey, validitySeconds);
    }
}

/*[TinyhandObject]
public partial class TransferProof : ProofWithSigner
{
    public TransferProof(Value value)
        : base(value)
    {
    }

    public override PermittedSigner PermittedSigner => PermittedSigner.Owner;

    [Key(MergeableProof.ReservedKeyCount)]
    public Point Point { get; private set; }

    [Key(MergeableProof.ReservedKeyCount + 1)]
    public SignaturePublicKey RecipientKey { get; protected set; }
}*/
