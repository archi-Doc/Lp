// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The proof for one of the credits that a <see cref="LinkLinkage"/> connects. It names the linker. So far, only tests and benchmarks create it.<br/>
/// A merger of the credit or the Lp key signs it, not the owner of the value.
/// </summary>
[TinyhandObject]
public sealed partial class LinkProof : ContractableProofWithSigner
{
    public override PermittedSigner PermittedSigner => PermittedSigner.Merger | PermittedSigner.LpKey;

    public LinkProof(SignaturePublicKey linkerPublicKey, Value value)
        : base(linkerPublicKey, value)
    {
    }
}
