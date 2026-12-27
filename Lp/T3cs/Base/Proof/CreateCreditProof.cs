// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The request of a client to a merger to create a credit (<see cref="Merger.CreateCreditParams"/>). It contains only the key of the client.
/// </summary>
[TinyhandObject]
public partial class CreateCreditProof : ProofWithPublicKey
{
    public CreateCreditProof(SignaturePublicKey publicKey)
        : base(publicKey)
    {
    }
}
