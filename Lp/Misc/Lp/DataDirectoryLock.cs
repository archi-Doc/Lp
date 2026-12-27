// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Prevents two processes from using the same data directory. Otherwise, the one that ends last overwrites the vault and the data of the other.<br/>
/// The directory itself is locked, so it does not matter how its path is written.
/// </summary>
public sealed class DataDirectoryLock : IDisposable
{
    public const string Filename = "Lock";

    private const int SharingViolation = unchecked((int)0x80070020); // Windows
    private const int LinuxWouldBlock = 11;
    private const int MacWouldBlock = 35;

    private readonly FileStream stream;

    private DataDirectoryLock(FileStream stream)
    {
        this.stream = stream;
    }

    /// <summary>
    /// Locks the data directory until the instance is disposed or the process ends, even by a crash. The file remains, and has no effect on its own.
    /// </summary>
    /// <param name="dataDirectory">The data directory, which must exist.</param>
    /// <returns>The lock, or <see langword="null"/> if another process uses the directory.</returns>
    /// <exception cref="IOException">The file cannot be created for another reason, for example because the file system is read-only.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory is not writable.</exception>
    public static DataDirectoryLock? TryCreate(string dataDirectory)
    {
        // On Windows, a second write access is also refused if the file can be read, and backup programs would stop at a file that they cannot read.
        // On Unix, .NET takes the exclusive lock only for FileShare.None, and the lock does not affect these programs.
        var share = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;
        try
        {
            return new(new FileStream(Path.Combine(dataDirectory, Filename), FileMode.OpenOrCreate, FileAccess.ReadWrite, share));
        }
        catch (IOException e) when (e.HResult is SharingViolation or LinuxWouldBlock or MacWouldBlock)
        {
            return null;
        }
    }

    public void Dispose()
        => this.stream.Dispose();
}
