// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Replaces the proof of a <see cref="Contract"/> that is empty or whose proof is hidden, so that <see cref="Contract.Proof"/> is never <c>null</c>.<br/>
/// It has no key, linker or credit. <see cref="Validate"/> always returns <c>true</c>, but the signature can never be verified.
/// </summary>
public sealed class EmptyProof : ContractableProofWithSigner
{
    public static readonly EmptyProof Instance = new();

    private EmptyProof()
        : base(default, default!)
    {
    }

    public override PermittedSigner PermittedSigner => default;

    public override bool Validate(ValidationOption validationOptions) => true;

    public override SignaturePublicKey GetSignatureKey() => default;

    public override bool TryGetLinkerPublicKey(out SignaturePublicKey linkerPublicKey)
    {
        linkerPublicKey = default;
        return false;
    }

    public override bool TryGetCredit([MaybeNullWhen(false)] out Credit credit)
    {
        credit = default;
        return false;
    }

    /*public override bool TryGetValue([MaybeNullWhen(false)] out Value value)
    {
        value = default;
        return false;
    }*/
}
