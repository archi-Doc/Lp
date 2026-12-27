// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Text;
using Arc.Threading;
using Arc.Unit;
using Lp.Logging;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpLogger.Builder"/>: which logs are written to the file, kept in memory or discarded.
/// </summary>
[Collection(Lp.LpFixtureCollection.Name)]
public class LpLoggerTest : IAsyncLifetime
{// A unit that uses only LpLogger.Builder
    private readonly string dataDirectory = TestUnit.NewDataDirectory();
    private readonly UnitContext context;
    private readonly LogUnit logUnit;

    public LpLoggerTest()
    {
        this.context = new UnitBuilder()
            .AddBuilder(new LpLogger.Builder())
            .Configure(context => context.AddLogOutputResolver(x =>
            {
                if (x.LogSourceType == typeof(FilteredSource))
                {
                    x.SetFilter<TemporaryMemoryLogFilter>();
                }
            }))
            .PostConfigure(context => context.SetOptions(context.GetOrCreateOptions<FileLogOutputOptions>() with
            {
                FilePath = Path.Combine(this.dataDirectory, "Logs/Log.txt"),
            }))
            .Build().Context;
        this.logUnit = this.context.ServiceProvider.GetRequiredService<LogUnit>();
    }

    public ValueTask InitializeAsync() => default;

    public async ValueTask DisposeAsync()
    {
        this.context.ExecutionRoot.RequestTermination();
        await this.logUnit.FlushAndTerminateAsync();
        Assert.True(await this.context.ExecutionRoot.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent));
        if (Directory.Exists(this.dataDirectory))
        {
            Directory.Delete(this.dataDirectory, true);
        }
    }

    [Fact]
    public async Task AWarningIsWrittenToTheFile()
    {
        this.logUnit.RootLogService.GetWriter<LpLoggerTest>(LogLevel.Warning)?.Write("Warning");
        await this.logUnit.FlushAsync();
        Assert.Contains("[WRN LpLoggerTest] Warning", TestUnit.ReadLog(this.dataDirectory));
    }

    [Fact]
    public void ADebugLogHasNoWriter()
        => Assert.Null(this.logUnit.RootLogService.GetWriter<LpLoggerTest>(LogLevel.Debug)); // Otherwise, its text would be created and discarded.

    [Fact]
    public async Task AnEnabledMemoryFilterKeepsTheLogInMemory()
    {
        this.context.ServiceProvider.GetRequiredService<TemporaryMemoryLogFilter>().Enabled = true;
        this.logUnit.RootLogService.GetWriter<FilteredSource>(LogLevel.Error)?.Write("Filtered");
        await this.logUnit.FlushAsync();
        Assert.Contains("Filtered", Encoding.UTF8.GetString(this.context.ServiceProvider.GetRequiredService<MemoryLogOutput>().ToUtf8Array()));
        Assert.DoesNotContain("Filtered", TestUnit.ReadLog(this.dataDirectory));
    }

    private class FilteredSource;
}
