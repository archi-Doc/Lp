// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Data;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpBase"/>: the paths of the options are relative to the data directory, and an invalid remote key is ignored.
/// </summary>
public sealed class LpBaseTest : IDisposable
{
    private readonly string directory = TestUnit.NewDataDirectory();

    public void Dispose()
        => Directory.Delete(this.directory, true);

    [Fact]
    public void APathOfTheOptionsIsRelativeToTheDataDirectory()
    {
        var lpBase = this.Create(new());
        Assert.Equal(Path.Combine(this.directory, "Default"), lpBase.CombineDataPath(string.Empty, "Default"));
        Assert.Equal(Path.Combine(this.directory, "a", "b"), lpBase.CombineDataPath(Path.Combine("a", "b"), "Default"));
        var rooted = Path.Combine(Path.GetTempPath(), "a");
        Assert.Equal(rooted, lpBase.CombineDataPath(rooted, "Default"));

        var path = lpBase.CombineDataPathAndPrepareDirectory(Path.Combine("new", "file"), "Default");
        Assert.Equal(Path.Combine(this.directory, "new", "file"), path);
        Assert.True(Directory.Exists(Path.GetDirectoryName(path)));
        Assert.False(Path.Exists(path));
    }

    [Fact]
    public void OnlyAValidRemoteKeyIsAccepted()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.Equal(key, this.Create(new() { RemotePublicKey = key.ToString(), }).RemotePublicKey);
        Assert.False(this.Create(new() { RemotePublicKey = "(abc)", }).RemotePublicKey.IsValid);
        Assert.False(this.Create(new()).RemotePublicKey.IsValid);
    }

    private LpBase Create(LpOptions options)
    {
        var lpBase = new LpBase();
        lpBase.Initialize(this.directory, options, false, string.Empty);
        return lpBase;
    }
}
