// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Logging;

internal static class NetworkLogHelper
{
    /// <summary>
    /// Writes the buffered logs to the file, and gets its path. If there is no file, a warning is logged.
    /// </summary>
    /// <param name="networkLog">The output of the network log.</param>
    /// <param name="logger">The logger that receives the warning.</param>
    /// <returns>The path of the file, or <see langword="null"/> if the network log is disabled or nothing has been logged since the last deletion.</returns>
    public static async Task<string?> FlushAndGetPath(this IFileLogOutput? networkLog, ILogger logger)
    {
        if (networkLog is not null)
        {
            await networkLog.FlushAsync(false);
            var path = networkLog.GetCurrentPath();
            if (File.Exists(path))
            {
                return path;
            }
        }

        logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Error.NoNetworkLog);
        return default;
    }
}
