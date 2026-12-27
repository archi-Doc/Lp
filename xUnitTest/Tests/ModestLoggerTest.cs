// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using Lp.Logging;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="ModestLogger"/>: a message is not logged again directly after itself, unless the logger has been reset, and nothing is logged during the suppression time.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class ModestLoggerTest : IClassFixture<LpFixture>
{
    private readonly ILogger logger;

    public ModestLoggerTest(LpFixture fixture)
    {
        this.logger = fixture.ServiceProvider.GetRequiredService<ILogger<ModestLoggerTest>>();
    }

    [Fact]
    public void AConsecutiveMessageIsLoggedAgainAfterAReset()
    {
        var modestLogger = new ModestLogger(this.logger);
        Assert.NotNull(modestLogger.NonConsecutive(1, LogLevel.Error));
        Assert.Null(modestLogger.NonConsecutive(1, LogLevel.Error));
        Assert.NotNull(modestLogger.NonConsecutive(2, LogLevel.Error));

        modestLogger.ResetNonConsecutive(); // e.g., the error has been resolved.
        Assert.NotNull(modestLogger.NonConsecutive(2, LogLevel.Error));
    }

    [Fact]
    public void NothingIsLoggedDuringTheSuppressionTime()
    {// For example while the application is starting
        var modestLogger = new ModestLogger(this.logger);
        modestLogger.SetSuppressionTime(TimeSpan.FromHours(1));
        Assert.Null(modestLogger.NonConsecutive(1, LogLevel.Error));
        Assert.Null(modestLogger.Interval(TimeSpan.FromHours(1), 1, LogLevel.Error));

        modestLogger.SetSuppressionTime(default);
        Assert.NotNull(modestLogger.NonConsecutive(1, LogLevel.Error)); // The suppressed messages do not count.
        Assert.NotNull(modestLogger.Interval(TimeSpan.FromHours(1), 1, LogLevel.Error));
        Assert.Null(modestLogger.Interval(TimeSpan.FromHours(1), 1, LogLevel.Error));
    }
}
