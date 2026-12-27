// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using ValueLink;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Creates credits with an owner for tests.
/// </summary>
internal static class TestCredit
{
    /// <summary>
    /// Creates a credit at a merger.
    /// </summary>
    /// <param name="merger">The merger or the relay merger.</param>
    /// <param name="owner">The originator and the only owner of the credit.</param>
    /// <returns>The credit.</returns>
    public static async Task<Credit> CreateWithOwner(Merger merger, SignaturePublicKey owner)
    {
        var (fullCredit, created) = await merger.GetOrCreateCredit(new CreditIdentity(default, owner, [merger.PublicKey]));
        Assert.True(created);
        SetOwner(fullCredit!, owner);
        return fullCredit!.Credit;
    }

    /// <summary>
    /// Sets the only owner of a credit.
    /// </summary>
    /// <param name="fullCredit">The credit.</param>
    /// <param name="owner">The owner.</param>
    public static void SetOwner(FullCredit fullCredit, SignaturePublicKey owner)
    {// There is no method to add an owner to a FullCredit yet.
        var owners = new OwnerData.GoshujinClass();
        using (var writer = owners.TryLock(owner, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer?.Commit());
        }

        fullCredit.Owners.Set(owners);
    }
}
