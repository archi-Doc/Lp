// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Shortcuts for <see cref="IUserInterfaceService"/>: a method for each log level, and overloads that take an identifier of <see cref="Hashed"/> instead of a text.<br/>
/// <see cref="ReadPasswordAndConfirm"/> reads a new password, which the user has to confirm.
/// </summary>
public static class IUserInterfaceServiceExtention
{
    public static void WriteLineDebug(this IUserInterfaceService service, string? message)
        => service.WriteLine(LogLevel.Debug, message);

    public static void WriteLineDebug(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(LogLevel.Debug, HashedString.Get(hash));

    public static void WriteLineDebug(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(LogLevel.Debug, HashedString.Get(hash, obj1));

    public static void WriteLineDebug(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(LogLevel.Debug, HashedString.Get(hash, obj1, obj2));

    public static void WriteLineInformation(this IUserInterfaceService service, string? message)
        => service.WriteLine(LogLevel.Information, message);

    public static void WriteLineInformation(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(LogLevel.Information, HashedString.Get(hash));

    public static void WriteLineInformation(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(LogLevel.Information, HashedString.Get(hash, obj1));

    public static void WriteLineInformation(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(LogLevel.Information, HashedString.Get(hash, obj1, obj2));

    public static void WriteLineWarning(this IUserInterfaceService service, string? message)
        => service.WriteLine(LogLevel.Warning, message);

    public static void WriteLineWarning(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(LogLevel.Warning, HashedString.Get(hash));

    public static void WriteLineWarning(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(LogLevel.Warning, HashedString.Get(hash, obj1));

    public static void WriteLineWarning(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(LogLevel.Warning, HashedString.Get(hash, obj1, obj2));

    public static void WriteLineError(this IUserInterfaceService service, string? message)
        => service.WriteLine(LogLevel.Error, message);

    public static void WriteLineError(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(LogLevel.Error, HashedString.Get(hash));

    public static void WriteLineError(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(LogLevel.Error, HashedString.Get(hash, obj1));

    public static void WriteLineError(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(LogLevel.Error, HashedString.Get(hash, obj1, obj2));

    public static void WriteLineFatal(this IUserInterfaceService service, string? message)
        => service.WriteLine(LogLevel.Fatal, message);

    public static void WriteLineFatal(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(LogLevel.Fatal, HashedString.Get(hash));

    public static void WriteLineFatal(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(LogLevel.Fatal, HashedString.Get(hash, obj1));

    public static void WriteLineFatal(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(LogLevel.Fatal, HashedString.Get(hash, obj1, obj2));

    public static void WriteLine(this IUserInterfaceService service, LogLevel logLevel, ulong hash)
        => service.WriteLine(logLevel, HashedString.Get(hash));

    public static void WriteLine(this IUserInterfaceService service, LogLevel logLevel, ulong hash, object obj1)
        => service.WriteLine(logLevel, HashedString.Get(hash, obj1));

    public static void WriteLine(this IUserInterfaceService service, LogLevel logLevel, ulong hash, object obj1, object obj2)
        => service.WriteLine(logLevel, HashedString.Get(hash, obj1, obj2));

    public static void WriteLine(this IUserInterfaceService service, ulong hash)
        => service.WriteLine(HashedString.Get(hash));

    public static void WriteLine(this IUserInterfaceService service, ulong hash, object obj1)
        => service.WriteLine(HashedString.Get(hash, obj1));

    public static void WriteLine(this IUserInterfaceService service, ulong hash, object obj1, object obj2)
        => service.WriteLine(HashedString.Get(hash, obj1, obj2));

    public static void WriteLine(this IUserInterfaceService service, ulong hash, ConsoleColor color)
        => service.WriteLine(HashedString.Get(hash), color);

    public static void WriteLine(this IUserInterfaceService service, ulong hash, object obj1, ConsoleColor color)
        => service.WriteLine(HashedString.Get(hash, obj1), color);

    public static void WriteLine(this IUserInterfaceService service, ulong hash, object obj1, object obj2, ConsoleColor color)
        => service.WriteLine(HashedString.Get(hash, obj1, obj2), color);

    public static Task<InputResultKind> ReadYesNo(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, CancellationToken cancellationToken = default)
        => viewService.ReadYesNo(cancelOnEscape, HashedString.Get(hash), cancellationToken);

    public static Task<InputResultKind> ReadYesNo(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, CancellationToken cancellationToken = default)
        => viewService.ReadYesNo(cancelOnEscape, HashedString.Get(hash, obj1), cancellationToken);

    public static Task<InputResultKind> ReadYesNo(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, object obj2, CancellationToken cancellationToken = default)
        => viewService.ReadYesNo(cancelOnEscape, HashedString.Get(hash, obj1, obj2), cancellationToken);

    public static Task<InputResult> RequestString(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, CancellationToken cancellationToken = default)
        => viewService.ReadLine(cancelOnEscape, HashedString.Get(hash), cancellationToken);

    public static Task<InputResult> RequestString(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, CancellationToken cancellationToken = default)
        => viewService.ReadLine(cancelOnEscape, HashedString.Get(hash, obj1), cancellationToken);

    public static Task<InputResult> RequestString(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, object obj2, CancellationToken cancellationToken = default)
        => viewService.ReadLine(cancelOnEscape, HashedString.Get(hash, obj1, obj2), cancellationToken);

    public static Task<InputResult> ReadPassword(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, CancellationToken cancellationToken = default)
        => viewService.ReadPassword(cancelOnEscape, HashedString.Get(hash), cancellationToken);

    public static Task<InputResult> ReadPassword(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, CancellationToken cancellationToken = default)
        => viewService.ReadPassword(cancelOnEscape, HashedString.Get(hash, obj1), cancellationToken);

    public static Task<InputResult> ReadPassword(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, object obj1, object obj2, CancellationToken cancellationToken = default)
        => viewService.ReadPassword(cancelOnEscape, HashedString.Get(hash, obj1, obj2), cancellationToken);

    /*public static Task Notify(this IUserInterfaceService viewService, ILogger? logger, LogLevel level, ulong hash)
        => viewService.Notify(logger, level, HashedString.Get(hash));

    public static Task Notify(this IUserInterfaceService viewService, ILogger? logger, LogLevel level, ulong hash, object obj1)
        => viewService.Notify(logger, level, HashedString.Get(hash, obj1));

    public static Task Notify(this IUserInterfaceService viewService, ILogger? logger, LogLevel level, ulong hash, object obj1, object obj2)
        => viewService.Notify(logger, level, HashedString.Get(hash, obj1, obj2));*/

    public static async Task<InputResult> ReadPasswordAndConfirm(this IUserInterfaceService viewService, bool cancelOnEscape, ulong hash, ulong hash2, CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var result = await viewService.ReadPassword(cancelOnEscape, hash, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {// Canceled or Terminated
                return result;
            }
            else if (result.Text == string.Empty)
            {// Empty password
                viewService.WriteLine(Hashed.Dialog.Password.EmptyWarning);
                var resultKind = await viewService.ReadYesNo(cancelOnEscape, Hashed.Dialog.Password.EmptyConfirm, cancellationToken).ConfigureAwait(false);
                if (resultKind.IsSuccess)
                {// Yes (Empty password)
                    return result;
                }
                else if (resultKind.IsNo)
                {// No
                    continue;
                }
                else
                {// Canceled or Terminated
                    return new(resultKind);
                }
            }

            var confirmResult = await viewService.ReadPassword(cancelOnEscape, hash2, cancellationToken).ConfigureAwait(false);
            if (!confirmResult.IsSuccess)
            {// Canceled or Terminated
                return confirmResult;
            }

            if (result.Text == confirmResult.Text)
            {
                return result;
            }

            // Does not match: start over, since the first (masked) input may be the mistyped one.
            viewService.WriteLine(Hashed.Dialog.Password.NotMatch);
        }
    }
}
