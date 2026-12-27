// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Logging;

/// <summary>
/// Keeps one writer of the source for each log level, so that a filter does not have to request it for each log.
/// </summary>
/// <typeparam name="TSource">The log source of the writers.</typeparam>
public class LogWriterCache<TSource>
{
    public LogWriterCache()
    {
    }

    public LogWriter? TryGet(LogFilterContext param)
    {
        return param.LogLevel switch
        {
            LogLevel.Debug => this.debugWriter ??= param.LogService.GetWriter<TSource>(LogLevel.Debug),
            LogLevel.Information => this.informationWriter ??= param.LogService.GetWriter<TSource>(LogLevel.Information),
            LogLevel.Warning => this.warningWriter ??= param.LogService.GetWriter<TSource>(LogLevel.Warning),
            LogLevel.Error => this.errorWriter ??= param.LogService.GetWriter<TSource>(LogLevel.Error),
            LogLevel.Fatal => this.fatalWriter ??= param.LogService.GetWriter<TSource>(LogLevel.Fatal),
            _ => default,
        };
    }

    private LogWriter? debugWriter;
    private LogWriter? informationWriter;
    private LogWriter? warningWriter;
    private LogWriter? errorWriter;
    private LogWriter? fatalWriter;
}

/// <summary>
/// Redirects logs to <see cref="MemoryLogOutput"/> while <see cref="Enabled"/> is true.<br/>
/// It has an effect only on the sources for which a log output resolver selects this filter.
/// </summary>
public class TemporaryMemoryLogFilter : ILogFilter
{
    public TemporaryMemoryLogFilter()
    {
    }

    public LogWriter? Filter(LogFilterContext context)
    {
        if (this.Enabled)
        {
            return this.cache.TryGet(context);
        }

        return context.OriginalWriter;
    }

    public bool Enabled { get; set; }

    private LogWriterCache<MemoryLogOutput> cache = new();
}
