// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using CrystalData;
using Lp;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="StorageKeyVault"/>: a new key of a bucket replaces the previous one, and a missing vault or a damaged key is reported.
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

    [Fact]
    public void AMissingVaultOrADamagedKeyIsReported()
    {// The storage is not accessible, but the application starts.
        const string Bucket = "damaged";
        IStorageKey storageKey = new StorageKeyVault();
        Assert.False(storageKey.AddKey(Bucket, new("id", "secret")));
        Assert.False(storageKey.TryGetKey(Bucket, out _));

        var vaultControl = this.fixture.ServiceProvider.GetRequiredService<VaultControl>();
        storageKey = new StorageKeyVault() { VaultControl = vaultControl, };
        vaultControl.Root.AddByteArray("S3Bucket/" + Bucket, "id"u8.ToArray()); // Without the secret
        Assert.False(storageKey.TryGetKey(Bucket, out _));
        Assert.True(storageKey.AddKey(Bucket, new("id", "secret")));
        Assert.True(storageKey.TryGetKey(Bucket, out _));
    }
}
