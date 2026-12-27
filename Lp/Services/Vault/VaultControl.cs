// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Globalization;
using CrystalData;

namespace Lp.Services;

/// <summary>
/// Loads the vault file at startup, asks for its password if necessary, and saves the file. The items are in <see cref="Root"/>.<br/>
/// The file is separate from the persistent data, because keys from the vault can be necessary to load that data. It is encrypted with a password, because it contains secret keys.
/// </summary>
public partial class VaultControl
{
    public const string Filename = "Vault" + CrystalControl.BinaryExtension;
    private const string TemporaryExtension = ".tmp";
    private const string LockExtension = ".lock";
    private const int MinimumFileSize = PasswordEncryption.SaltSize + PasswordEncryption.TagSize;
    private const int RetryCount = 5;
    private const int LockRetryCount = 100;
    private const int MaxLinks = 40; // The limit of Linux.

    public VaultControl(ILogger<VaultControl> logger, IUserInterfaceService userInterfaceService, LpBase lpBase, CrystalOptions options)
    {// Vault cannot use CrystalControl due to its dependency on IStorageKey.
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.lpBase = lpBase;
        if (!string.IsNullOrEmpty(this.lpBase.Options.VaultPath))
        {
            this.path = this.lpBase.Options.VaultPath;
        }
        else
        {
            this.path = PathHelper.GetRootedFile(this.lpBase.DataDirectory, options.GlobalDirectory.CombineFile(Filename).Path);
        }

        this.path = ResolveLink(this.path);
        this.Root = new(this);
    }

    #region FieldAndProperty

    public bool NewlyCreated { get; private set; } = false;

    public Vault Root { get; private set; }

    /// <summary>
    /// Gets or sets the time to wait before a file that is in use is accessed again.
    /// </summary>
    internal TimeSpan RetryInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpBase lpBase;
    private readonly string path;
    private readonly SemaphoreSlim saveSemaphore = new(1, 1);
    private byte[]? fileData; // The vault file as this process last read or wrote it.
    private byte[]? temporaryData; // The temporary file as this process last wrote it.

    #endregion

    /// <summary>
    /// Saves the vault. A failure is logged, and the changes remain in memory for the next save.<br/>
    /// This method can be called at any time and by several threads: the saves run one after another, and each of them writes the state of the vault after its start.<br/>
    /// Nothing is written if the file already holds this state, because the encryption (Argon2id) and the replacement of the file take tens of milliseconds.<br/>
    /// If another process has saved the vault with other items in the meantime, its file is kept under another name, unless a file that was kept before holds the same items.
    /// </summary>
    /// <returns>A <see cref="Task"/> that completes when the changes made before the call have been written, or when the save has failed.</returns>
    public Task SaveAsync()
        => this.TrySaveAsync();

    /// <summary>
    /// Saves the vault in the same way as <see cref="SaveAsync"/>, for a caller that reports the success to the user.
    /// </summary>
    /// <returns><see langword="true"/> if the vault is saved; <see langword="false"/> if the save has failed, which is already logged.</returns>
    internal async Task<bool> TrySaveAsync()
    {
        await this.saveSemaphore.WaitAsync().ConfigureAwait(false); // A save uses one temporary file.
        try
        {
            if (!this.Root.TrySerializeModified(out var data))
            {
                if (await this.IsFileUnchanged().ConfigureAwait(false))
                {
                    return true;
                }

                data = this.Root.SerializeVault(); // The file is missing, or another process has saved the vault.
            }

            if (Path.GetDirectoryName(this.path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using var fileLock = await this.LockFile().ConfigureAwait(false);
            await this.Retry(this.RemoveTemporaryFile).ConfigureAwait(false);

            // Write to a temporary file and then replace the vault, so that an interrupted write cannot corrupt the only copy.
            var exists = File.Exists(this.path);
            var temporaryPath = this.path + TemporaryExtension;
            var options = new FileStreamOptions() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous | FileOptions.WriteThrough, }; // WriteThrough: the data reaches the disk before the vault is replaced.
            if (exists && !OperatingSystem.IsWindows())
            {// Keep the permissions of the vault (e.g., 600).
                options.UnixCreateMode = File.GetUnixFileMode(this.path);
            }

            try
            {
                using (var stream = new FileStream(temporaryPath, options))
                {
                    await stream.WriteAsync(data).ConfigureAwait(false);
                }
            }
            catch
            {// An incomplete file must not be taken for a vault.
                File.Delete(temporaryPath);
                throw;
            }

            this.temporaryData = data;
            string? preservedPath = default;
            await this.Retry(async () =>
            {
                if (File.Exists(this.path))
                {// Keep the ACL and attributes of the vault.
                    var currentData = await File.ReadAllBytesAsync(this.path).ConfigureAwait(false);
                    preservedPath = this.HasOtherItems(currentData) ? this.NewPreservedPath() : default;
                    File.Replace(temporaryPath, this.path, preservedPath);
                }
                else
                {// The first save, or the vault has been removed by an incomplete replacement (see the errors of ReplaceFile on Windows).
                    File.Move(temporaryPath, this.path);
                }
            }).ConfigureAwait(false);

            this.fileData = data;
            if (preservedPath is not null)
            {
                this.userInterfaceService.WriteLineWarning(Hashed.Vault.OtherVersion, preservedPath);
            }

            return true;
        }
        catch (Exception e)
        {
            this.Root.SetModifiedFlag(); // The changes are not in the file yet.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, this.path, e.Message);
            return false;
        }
        finally
        {
            this.saveSemaphore.Release();
        }
    }

    /// <summary>
    /// Logs that an item could not be serialized or encrypted. The vault is saved without its current data.
    /// </summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="exception">The cause.</param>
    internal void LogItemFailure(string name, Exception exception)
        => this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, name, exception.Message);

    internal async Task LoadAsync()
    {
        var temporaryPath = this.path + TemporaryExtension;
        var interrupted = File.Exists(temporaryPath); // Check this first, because another process may just be replacing the vault.
        var exists = File.Exists(this.path);
        if (interrupted && !exists)
        {
            try
            {
                using var fileLock = await this.LockFile().ConfigureAwait(false); // Waits until another process has finished its save.
                if (this.RestoreTemporaryFile())
                {
                    this.userInterfaceService.WriteLineWarning(Hashed.Vault.Restored, temporaryPath);
                }
            }
            catch (Exception e)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, this.path, e.Message);
                throw new PanicException();
            }

            exists = File.Exists(this.path);
        }

        if (exists)
        {// The vault may exist outside the data directory (VaultPath), so check the file itself.
            var result = await this.ReadAndDecrypt(this.lpBase.Options.VaultPass).ConfigureAwait(false);
            if (result)
            {
                return;
            }

            // Could not load Vault
            /*var reply = await this.userInterfaceService.RequestYesOrNo(Hashed.Vault.AskNew);
            if (reply != true)
            {// No
                throw new PanicException();
            }*/

            // The vault was read, but it is truncated or could not be deserialized: keep it instead of overwriting it with a new one when saving.
            var preservedPath = this.NewPreservedPath();
            try
            {
                File.Move(this.path, preservedPath);
            }
            catch (Exception e)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, preservedPath, e.Message);
                throw new PanicException();
            }

            this.fileData = default;
            this.userInterfaceService.WriteLineWarning(Hashed.Vault.Preserved, preservedPath);
        }

        this.userInterfaceService.WriteLine(HashedString.Get(Hashed.Vault.Create));
        // await this.UserInterfaceService.Notify(UserInterfaceNotifyLevel.Information, Hashed.KeyVault.Create);

        // New Vault
        var password = this.lpBase.Options.VaultPass;
        if (string.IsNullOrEmpty(password))
        {
            var result = await this.userInterfaceService.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm);
            if (result.IsTerminated)
            {// Abort as ReadAndDecrypt() does, instead of continuing and saving a vault with an empty password.
                throw new PanicException();
            }
            else if (result.IsSuccess)
            {
                password = result.Text;
            }
        }

        if (password == null)
        {
            throw new PanicException();
        }

        this.NewlyCreated = true;
        this.Root.SetPassword(password);
    }

    /// <summary>
    /// Gets the file that a symbolic link refers to. A save replaces the vault, so it would replace the link by a file, or fail on Windows.<br/>
    /// A link whose target is missing or cannot be found is kept, so that loading fails. A new vault would hide the missing one (e.g. its volume is not mounted).
    /// </summary>
    /// <param name="path">The path of the vault, which may be missing.</param>
    /// <returns>The path of the target, or <paramref name="path"/> itself if it is not a link.</returns>
    private static string ResolveLink(string path)
    {
        var fullPath = Path.GetFullPath(path);
        try
        {
            if (new FileInfo(fullPath).LinkTarget is null)
            {// Not a link, or missing.
                return path;
            }

            var target = OperatingSystem.IsWindows() ? GetFinalPath(fullPath) : GetRealPath(fullPath);
            return File.Exists(target) ? target : path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {// Only on Windows, e.g. if the link refers to itself or to a directory. Loading reports that the vault cannot be read.
            return path;
        }
    }

    /// <summary>
    /// Gets the file that Windows opens for a link. The prefix <c>\\?\</c> is necessary for a target on a network share:
    /// without it, <see cref="File.ResolveLinkTarget(string, bool)"/> returns a wrong path.
    /// </summary>
    /// <param name="fullPath">The full path of the link.</param>
    /// <returns>The path of the target without the prefix, or <see langword="null"/> if the target is missing.</returns>
    private static string? GetFinalPath(string fullPath)
    {
        const string Prefix = @"\\?\";
        const string SharePrefix = @"\\?\UNC\";

        if (!fullPath.StartsWith(Prefix, StringComparison.Ordinal))
        {
            fullPath = fullPath.StartsWith(@"\\", StringComparison.Ordinal) ? SharePrefix + fullPath[2..] : Prefix + fullPath;
        }

        var target = File.ResolveLinkTarget(fullPath, true)?.FullName;
        if (!File.Exists(target))
        {// Check it with the prefix: if the target is missing, the path contains the text of the link (e.g. with '..' or '/'), which could refer to another file without the prefix.
            return null;
        }

        if (target.StartsWith(SharePrefix, StringComparison.Ordinal))
        {
            return @"\\" + target[SharePrefix.Length..];
        }

        return target.StartsWith(Prefix, StringComparison.Ordinal) ? target[Prefix.Length..] : target;
    }

    /// <summary>
    /// Follows the links of a path name by name, as Unix does. There, <c>..</c> after a link to a directory is the parent of its target.<br/>
    /// <see cref="File.ResolveLinkTarget(string, bool)"/> removes <c>..</c> from the text of the path instead, so it can return another file.
    /// </summary>
    /// <param name="fullPath">The full path.</param>
    /// <returns>The path without links, or <see langword="null"/> if there are too many of them (e.g. a link refers to itself).</returns>
    private static string? GetRealPath(string fullPath)
    {
        var realPath = "/";
        var remainingLinks = MaxLinks;
        var names = new List<string>(fullPath.Split('/'));
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] is "" or ".")
            {
                continue;
            }

            if (names[i] == "..")
            {
                realPath = Path.GetDirectoryName(realPath) ?? realPath;
                continue;
            }

            var path = Path.Combine(realPath, names[i]);
            if (new FileInfo(path).LinkTarget is not { } target)
            {
                realPath = path;
                continue;
            }

            if (remainingLinks-- == 0)
            {
                return null;
            }

            realPath = target.StartsWith('/') ? "/" : realPath;
            names.InsertRange(i + 1, target.Split('/'));
        }

        return realPath;
    }

    /// <summary>
    /// Repeats a function while a file is in use. Virus scanners, backup programs and other processes that save the vault use it only briefly.
    /// </summary>
    /// <param name="function">The function.</param>
    private async Task Retry(Func<Task> function)
    {
        for (var retry = 0; ; retry++)
        {
            try
            {
                await function().ConfigureAwait(false);
                return;
            }
            catch (IOException) when (retry < RetryCount)
            {
            }

            await Task.Delay(this.RetryInterval).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Determines whether the vault file is still the one that this process last read or wrote, and no other save is running or has been interrupted.
    /// </summary>
    /// <returns><see langword="true"/> if the file is unchanged; <see langword="false"/> if it has changed, is missing or cannot be read now.</returns>
    private async Task<bool> IsFileUnchanged()
    {
        if (this.fileData is null || File.Exists(this.path + TemporaryExtension))
        {
            return false;
        }

        try
        {
            var data = await File.ReadAllBytesAsync(this.path).ConfigureAwait(false);
            return data.AsSpan().SequenceEqual(this.fileData);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Prevents other processes from saving the same vault, because all of them use the same temporary file and compare the vault before they replace it.
    /// </summary>
    /// <returns>The lock file. It is deleted when it is closed. If the process is killed, the operating system releases the lock.</returns>
    private async Task<FileStream> LockFile()
    {
        var lockPath = this.path + LockExtension;
        for (int retry = 0, missing = 0; ; retry++)
        {
            try
            {
                return new(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {// UnauthorizedAccessException: also if the file is just being deleted.
                missing = File.Exists(lockPath) ? 0 : missing + 1; // If nobody holds the lock, the directory is probably not writable.
                if (missing > RetryCount || retry >= LockRetryCount)
                {
                    throw;
                }
            }

            await Task.Delay(this.RetryInterval).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Moves the temporary file to the vault if the vault is missing, because it may be the only copy: the last save was interrupted before or while the vault was replaced.<br/>
    /// The caller must hold the lock.
    /// </summary>
    /// <returns><see langword="true"/> if the file has been moved.</returns>
    private bool RestoreTemporaryFile()
    {
        var temporaryFile = new FileInfo(this.path + TemporaryExtension);
        if (File.Exists(this.path) || !temporaryFile.Exists || temporaryFile.Length < MinimumFileSize)
        {
            return false;
        }

        File.Move(temporaryFile.FullName, this.path);
        this.fileData = this.temporaryData;
        return true;
    }

    /// <summary>
    /// Removes the temporary file that a failed or interrupted save has left. The save may be one of another process, and the file can hold the only copy of its new keys.<br/>
    /// The caller must hold the lock.
    /// </summary>
    private async Task RemoveTemporaryFile()
    {
        var temporaryPath = this.path + TemporaryExtension;
        if (this.RestoreTemporaryFile() || !File.Exists(temporaryPath))
        {
            return;
        }

        var data = await File.ReadAllBytesAsync(temporaryPath).ConfigureAwait(false);
        if (this.HasOtherItems(data))
        {
            var preservedPath = this.NewPreservedPath();
            File.Move(temporaryPath, preservedPath);
            this.userInterfaceService.WriteLineWarning(Hashed.Vault.OtherVersion, preservedPath);
        }

        File.Delete(temporaryPath); // A leftover file would keep its own permissions.
    }

    /// <summary>
    /// Determines whether a vault file that is about to be replaced may hold items that are neither in this vault nor in a file that has already been preserved.<br/>
    /// So two processes that save the same vault in turn do not preserve the same items again and again. If they use different passwords, the items cannot be compared, and every version is preserved.
    /// </summary>
    /// <param name="data">The content of the file.</param>
    /// <returns><see langword="true"/> if the file must be preserved.</returns>
    private bool HasOtherItems(byte[] data)
    {
        if (data.Length < MinimumFileSize ||
            data.AsSpan().SequenceEqual(this.fileData) ||
            data.AsSpan().SequenceEqual(this.temporaryData))
        {// Not a vault, or not changed by another process. The salt is random, so equal data was written by the same save.
            return false;
        }

        return !this.Root.TryReadVersion(data, out var version) ||
            (!this.Root.Covers(version) && !this.IsPreserved(version));
    }

    /// <summary>
    /// Determines whether one of the preserved files holds every item of a version.<br/>
    /// The files themselves are read each time, because the user can delete them or move them back, and other processes add files.
    /// </summary>
    /// <param name="version">The version.</param>
    /// <returns><see langword="true"/> if the version does not need to be preserved again.</returns>
    private bool IsPreserved(Vault version)
    {
        var path = Path.GetFullPath(this.path);
        var preservedFiles = Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".*")
            .Where(x => x.Length > path.Length + 1 && char.IsAsciiDigit(x[path.Length + 1])) // See NewPreservedPath().
            .OrderDescending(StringComparer.Ordinal); // The latest file is the most likely one, and reading a file takes tens of milliseconds (Argon2id).
        foreach (var x in preservedFiles)
        {
            try
            {
                if (this.Root.TryReadVersion(File.ReadAllBytes(x), out var preservedVersion) &&
                    preservedVersion.Covers(version))
                {
                    return true;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {// A file that cannot be read does not count.
            }
        }

        return false;
    }

    private string NewPreservedPath()
    {
        var path = $"{this.path}.{DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}";
        var preservedPath = path;
        for (var i = 2; File.Exists(preservedPath); i++)
        {
            preservedPath = $"{path}.{i}";
        }

        return preservedPath;
    }

    private async Task<bool> ReadAndDecrypt(string? lppass)
    {
        byte[] data = [];
        try
        {
            await this.Retry(async () => data = await File.ReadAllBytesAsync(this.path).ConfigureAwait(false)).ConfigureAwait(false);
            this.fileData = data;
        }
        catch
        {// The vault exists but cannot be read (e.g., access denied or in use), which does not mean it is broken: stop without replacing it.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Load, this.path);
            throw new PanicException();
        }

        if (data.Length < MinimumFileSize)
        {// Empty or truncated: no password can be correct.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Deserialize, this.path);
            return false;
        }

        if (PasswordEncryption.TryDecrypt(data, string.Empty, out var plaintext))
        {// No password
            if (TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out var vault))
            {// Success
                vault.Initialize(default, string.Empty);
                this.Root = vault;
                if (!string.IsNullOrEmpty(lppass))
                {// The user may believe that the vault is protected.
                    this.userInterfaceService.WriteLineWarning(Hashed.Vault.NoPassword);
                }

                return true;
            }
            else
            {// Deserialize failed
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Deserialize, this.path);
                return false;
            }
        }

        string? password = string.IsNullOrEmpty(lppass) ? null : lppass; // The empty password has already been tried.
        while (true)
        {
            if (password == null)
            {// Enter password
                var inputResult = await this.userInterfaceService.ReadPassword(false, Hashed.Vault.EnterPassword).ConfigureAwait(false);
                if (!inputResult.IsSuccess)
                {// Terminated
                    throw new PanicException();
                }

                password = inputResult.Text;
            }

            if (PasswordEncryption.TryDecrypt(data, password, out plaintext))
            {// Success
                if (TinyhandSerializer.TryDeserializeObject<Vault>(plaintext, out var vault))
                {// Success
                    vault.Initialize(default, password);
                    this.Root = vault;
                    return true;
                }
                else
                {// Deserialize failed
                    this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Deserialize, this.path);
                    return false;
                }
            }
            else
            {// Failure
                password = null;
                this.userInterfaceService.WriteLineWarning(Hashed.Dialog.Password.NotMatch);
            }
        }
    }
}
