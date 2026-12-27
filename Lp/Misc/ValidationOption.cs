// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Selects the checks that the validation of proofs, evidence and linkages skips.
/// </summary>
[Flags]
public enum ValidationOption : int
{
    /// <summary>
    /// Performs all checks.
    /// </summary>
    Default = 0,

    /// <summary>
    /// Skips the check that the current time is between the signing time and the expiration time.
    /// </summary>
    IgnoreExpiration = 1,

    /// <summary>
    /// Skips the checks of the signing time and the expiration time, which are set by signing. Use this option to validate an object before it is signed.<br/>
    /// It does not disable the verification of the signature by <c>ValidateAndVerify</c>.
    /// </summary>
    IgnoreSignatureBeforeSigning = 2,
}
