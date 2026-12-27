// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// Specifies who is permitted to sign a proof.
/// </summary>
[Flags]
public enum PermittedSigner
{
    /// <summary>
    /// The owner of the value is permitted to sign.
    /// </summary>
    Owner = 1 << 0,

    /// <summary>
    /// Any merger of the credit is permitted to sign.
    /// </summary>
    Merger = 1 << 1,

    /// <summary>
    /// The Lp key is permitted to sign.
    /// </summary>
    LpKey = 1 << 2,
}
