// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Xunit;

namespace xUnitTest;

/// <summary>
/// Waits for something that another thread or node does. Use it instead of a fixed delay.
/// </summary>
internal static class Polling
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Waits until a condition is met.
    /// </summary>
    /// <param name="condition">The condition, which is checked repeatedly.</param>
    /// <returns>A task that completes when the condition is met.</returns>
    /// <exception cref="OperationCanceledException">The condition has not been met within 20 seconds, or the test has been canceled.</exception>
    public static Task WaitFor(Func<bool> condition)
        => WaitFor(() => Task.FromResult(condition()));

    /// <inheritdoc cref="WaitFor(Func{bool})"/>
    public static async Task WaitFor(Func<Task<bool>> condition)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(Timeout);
        while (!await condition())
        {
            await Task.Delay(Interval, source.Token);
        }
    }
}
