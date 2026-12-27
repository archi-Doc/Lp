// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using CrystalData;
using Lp;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="StorageKeyVault"/>: a new key of a bucket replaces the previous one.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class StorageKeyVaultTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;

    public StorageKeyVaultTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public void AddingAKeyReplacesTheKeyOfTheBucket()
    {
        const string Bucket = "bucket";
        IStorageKey storageKey = new StorageKeyVault() { VaultControl = this.fixture.ServiceProvider.GetRequiredService<VaultControl>(), };
        Assert.False(storageKey.TryGetKey(Bucket, out _));

        var first = new AccessKeyPair("id1", "secret1");
        Assert.True(storageKey.AddKey(Bucket, first));
        Assert.True(storageKey.TryGetKey(Bucket, out var accessKeyPair));
        Assert.Equal(first, accessKeyPair);

        var second = new AccessKeyPair("id2", "secret2");
        Assert.True(storageKey.AddKey(Bucket, second));
        Assert.True(storageKey.TryGetKey(Bucket, out accessKeyPair));
        Assert.Equal(second, accessKeyPair);
    }
}
