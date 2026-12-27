// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="OwnerData"/>: it can be serialized, and its collection tracks changes.
/// </summary>
public class OwnerDataTest
{
    [Fact]
    public void AnOwnerIsSerialized()
    {// StoragePoint saves the owner of an EquityCredit in this way.
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownerData = new OwnerData();
        ownerData.Initialize(publicKey);

        var restored = TinyhandSerializer.Deserialize<OwnerData>(TinyhandSerializer.Serialize(ownerData));
        Assert.NotNull(restored);
        Assert.Equal(publicKey, restored.PublicKey);
        Assert.Equal(ownerData.Point, restored.Point);
        Assert.Empty(restored.Evidences);
        Assert.Empty(restored.Linkages);
    }

    [Fact]
    public void ChangesOfTheOwnersAreTracked()
        => Assert.True(typeof(IStructuralObject).IsAssignableFrom(typeof(OwnerData.GoshujinClass))); // FullCredit stores this collection.
}
