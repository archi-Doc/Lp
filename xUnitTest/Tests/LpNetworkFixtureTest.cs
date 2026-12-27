// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class LpNetworkFixtureTest
{// A client that does not end properly must fail the test class, and must not prevent the cleanup of the server.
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
        await TerminateClient(fixture);
    }

    [Fact]
    public async Task TheServerIsCleanedUpIfTheClientFails()
    {
        var fixture = new LpNetworkFixture();
        await fixture.InitializeAsync();
        var unit = new TerminationFailureUnit(fixture.ClientContext);

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());
        Assert.True(fixture.Context.ExecutionRoot.IsCancellationRequested);
        Assert.False(Directory.Exists(fixture.DataDirectory));

        GC.KeepAlive(unit); // The context has only a weak reference.
        await TerminateClient(fixture);
    }

    private static async Task TerminateClient(LpNetworkFixture fixture)
    {
        var root = fixture.ClientContext.ExecutionRoot;
        root.RequestTermination(TerminationOptions.IncludeIndependent);
        Assert.True(await root.WaitForTerminationAsync(TimeSpan.FromSeconds(10), TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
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
