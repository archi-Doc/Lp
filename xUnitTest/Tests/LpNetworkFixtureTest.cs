// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpNetworkFixture"/>: a node that does not end properly fails the test, but both nodes are still terminated and the data is deleted.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LpNetworkFixtureTest
{// A unit that does not end properly must fail the test class, and must not prevent the cleanup.
    [Fact]
    public async Task AClientThatDoesNotTerminateIsReported()
    {
        var fixture = new LpNetworkFixture() { ClientTerminationTimeout = TimeSpan.Zero, };
        await fixture.InitializeAsync();
        var completionSource = new TaskCompletionSource();
        _ = new TaskCore(fixture.ClientContext.ExecutionRoot, core => completionSource.Task); // Ignores the request to terminate.

        await Assert.ThrowsAsync<TimeoutException>(() => fixture.DisposeAsync().AsTask());
        Assert.False(Directory.Exists(fixture.DataDirectory));

        completionSource.SetResult();
        Assert.True(await fixture.ClientContext.ExecutionRoot.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheServerIsCleanedUpIfTheClientFails()
    {
        var fixture = new LpNetworkFixture();
        await fixture.InitializeAsync();
        await CheckTheCleanup(fixture, fixture.ClientContext);
    }

    [Fact]
    public async Task TheServerIsCleanedUpIfItFails()
    {
        var fixture = new LpNetworkFixture();
        await fixture.InitializeAsync();
        await CheckTheCleanup(fixture, fixture.Context);
    }

    private static async Task CheckTheCleanup(LpNetworkFixture fixture, UnitContext context)
    {
        var unit = new TerminationFailureUnit(context);
        var core = new TaskCore(context.ExecutionRoot, core => Task.Delay(Timeout.InfiniteTimeSpan, core.CancellationToken)); // Ends only if the termination is requested.

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());
        Assert.True(core.IsTerminated);
        Assert.True(fixture.Context.ExecutionRoot.IsCancellationRequested);
        Assert.True(await fixture.Context.ExecutionRoot.WaitForTerminationAsync(TimeSpan.Zero, TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(fixture.DataDirectory));
        GC.KeepAlive(unit); // The context has only a weak reference.
    }

    private class TerminationFailureUnit : UnitBase, IUnitExecutable
    {
        public TerminationFailureUnit(UnitContext context)
            : base(context)
        {
        }

        async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The reason of the failure");
    }
}
