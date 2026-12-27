// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="FullCredit.ContainsAsync"/>: a proof of an unknown owner is not found, whether or not there is owner data.
/// </summary>
public class FullCreditTest
{
    [Fact]
    public async Task MissingOwnerIsReportedBeforeAndAfterOwnerStorageIsSet()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new Credit(default, [key]);
        var value = new Value(key, 1, credit);
        var proof = new EvolProof(key, value, value, null);
        var fullCredit = new FullCredit(credit);
        Assert.False(await fullCredit.ContainsAsync(proof));
        fullCredit.Owners.Set(new OwnerData.GoshujinClass());
        Assert.False(await fullCredit.ContainsAsync(proof));
    }
}
