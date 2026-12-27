// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="DataDirectoryLock"/>: a directory has only one lock at a time, however its path is written.
/// </summary>
public sealed class DataDirectoryLockTest : IDisposable
{
    private readonly string directory = TestUnit.NewDataDirectory();

    public DataDirectoryLockTest()
        => Directory.CreateDirectory(this.directory);

    public void Dispose()
        => Directory.Delete(this.directory, true);

    [Fact]
    public void ADirectoryIsLockedForEverySpellingOfItsPath()
    {
        var paths = new List<string>()
        {
            this.directory,
            this.directory + Path.DirectorySeparatorChar,
            Path.Combine(this.directory, "."),
            Path.Combine(this.directory, "..", Path.GetFileName(this.directory)),
            Path.GetRelativePath(Directory.GetCurrentDirectory(), this.directory),
        };

        if (OperatingSystem.IsWindows())
        {
            paths.Add(this.directory.ToUpperInvariant());
        }

        foreach (var x in paths)
        {
            using (var first = DataDirectoryLock.TryCreate(x))
            {
                Assert.NotNull(first);
                Assert.All(paths, y => Assert.Null(DataDirectoryLock.TryCreate(y)));
            }
        }
    }

    [Fact]
    public void AnotherDirectoryIsNotLocked()
    {
        var directory2 = Directory.CreateDirectory(Path.Combine(this.directory, "2")).FullName;
        using var first = DataDirectoryLock.TryCreate(this.directory);
        using var second = DataDirectoryLock.TryCreate(directory2);
        Assert.NotNull(second);
    }

    [Fact]
    public void AnotherFailureIsNotReportedAsAUsedDirectory()
        => Assert.ThrowsAny<IOException>(() => DataDirectoryLock.TryCreate(Path.Combine(this.directory, "missing")));
}
