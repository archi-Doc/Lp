// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// An object that is signed in two steps: <see cref="PrepareForSigning"/> sets the signer and the times, and <see cref="SetSignature"/> sets the signature of the serialized object.<br/>
/// Both return <see langword="false"/> if the object does not accept the key or the signature.
/// </summary>
public interface ISignable
{
    bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds);

    bool SetSignature(SignaturePair signaturePair);
}
