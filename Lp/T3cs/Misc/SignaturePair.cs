// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Lp.T3cs;

/// <summary>
/// A signature and the index of its signer, for <see cref="ISignable.SetSignature"/>. The default value has no signature and is not valid.
/// </summary>
public readonly struct SignaturePair
{
    public readonly int Index;

    public readonly byte[]? Signature;

    public SignaturePair(int index, byte[]? signature)
    {
        this.Index = index;
        this.Signature = signature;
    }

    [MemberNotNullWhen(true, nameof(Signature))]
    public bool IsValid => this.Signature is not null;
}
