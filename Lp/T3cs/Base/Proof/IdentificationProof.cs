// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A name that is signed by any key. Not used yet.
/// </summary>
[TinyhandObject]
public partial class IdentificationProof : ProofWithPublicKey
{
    public IdentificationProof(SignaturePublicKey publicKey)
        : base(publicKey)
    {
    }

    [Key(ProofWithPublicKey.ReservedKeyCount)]
    public string Name { get; private set; } = string.Empty;
}
