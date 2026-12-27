// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="MergerProof"/>: the merger can sign its own proof, but not one that requires the Lp key.
/// </summary>
public class CreditNetTest
{
    [Fact]
    public void TestMergerProof()
    {
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var mergerProof = new MergerProof(publicKey);
        var validMics = Seconds.FromMinutes(1);

        seedKey.TrySign(mergerProof, validMics).IsTrue();
        mergerProof.ValidateAndVerify().IsTrue();

        mergerProof = new MergerProof(publicKey, true); // LpKey
        seedKey.TrySign(mergerProof, validMics).IsFalse();
    }
}
