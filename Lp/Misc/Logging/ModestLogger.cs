// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Logging;

/// <summary>
/// Suppresses repeated logs. The caller identifies a log by a number, for example an identifier of <see cref="Hashed"/>, and writes only if it gets a writer.<br/>
/// Instances are not thread-safe.
/// </summary>
public class ModestLogger
{
    private readonly Dictionary<ulong, DateTime> identifierToDateTime = new();
    private ILogger logger;
    private ulong lastIdentifier;
    private DateTime suppressionTime;

    public ModestLogger(ILogger logger)
    {
        this.logger = logger;
    }

    public void SetLogger(ILogger logger)
    {
        this.logger = logger;
    }

    /// <summary>
    /// Suppresses all logs from now on until the duration has elapsed, for example while the application starts.
    /// </summary>
    /// <param name="duration">The duration. <see langword="default"/> ends the suppression.</param>
    public void SetSuppressionTime(TimeSpan duration)
    {
        if (duration == default)
        {
            this.suppressionTime = default;
        }
        else
        {
            this.suppressionTime = DateTime.UtcNow + duration;
        }
    }

    /// <summary>
    /// Gets a writer if the identifier differs from that of the previous log.
    /// </summary>
    /// <param name="identifier">The identifier of the log.</param>
    /// <param name="logLevel">The log level.</param>
    /// <returns>The writer, or <see langword="null"/> if the identifier is the same, the suppression time has not elapsed, or the level has no output.</returns>
    public LogWriter? NonConsecutive(ulong identifier, LogLevel logLevel = LogLevel.Information)
    {
        if (DateTime.UtcNow < this.suppressionTime)
        {// Suppression time
            return null;
        }
        else if (this.lastIdentifier == identifier)
        {// Same identifier
            return null;
        }
        else
        {
            this.lastIdentifier = identifier;
            return this.logger.GetWriter(logLevel);
        }
    }

    /// <summary>
    /// Forgets the previous identifier, so that <see cref="NonConsecutive"/> does not suppress the next log, for example when an error occurs again after a recovery.
    /// </summary>
    public void ResetNonConsecutive()
        => this.lastIdentifier = default;

    /// <summary>
    /// Gets a writer if the identifier has not been logged by this method during the interval.
    /// </summary>
    /// <param name="interval">The interval.</param>
    /// <param name="identifier">The identifier of the log.</param>
    /// <param name="logLevel">The log level.</param>
    /// <returns>The writer, or <see langword="null"/> if the interval or the suppression time has not elapsed, or the level has no output.</returns>
    public LogWriter? Interval(TimeSpan interval, ulong identifier, LogLevel logLevel = LogLevel.Information)
    {
        var utcNow = DateTime.UtcNow;
        if (utcNow < this.suppressionTime)
        {// Suppression time
            return null;
        }
        else
        {
            if (this.identifierToDateTime.TryGetValue(identifier, out var lastDateTime))
            {
                if (utcNow < lastDateTime + interval)
                {
                    return null;
                }
            }

            this.identifierToDateTime[identifier] = utcNow;

            this.lastIdentifier = identifier;
            return this.logger.GetWriter(logLevel);
        }
    }
}
