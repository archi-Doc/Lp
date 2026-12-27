// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A proof for tests of linkages, signed by the owner of the value.<br/>
/// <see cref="Validate"/> always returns <c>true</c>, also if the value is not valid or the proof has expired.
/// </summary>
[TinyhandObject]
public partial class TestLinkageProof : ContractableProofWithSigner
{
    public TestLinkageProof(SignaturePublicKey linkerPublicKey, Value value)
        : base(linkerPublicKey, value)
    {
    }

    public override PermittedSigner PermittedSigner => PermittedSigner.Owner;

    public override bool Validate(ValidationOption validationOptions)
    {
        return true;
    }
}
