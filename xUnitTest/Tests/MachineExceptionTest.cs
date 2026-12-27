// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using BigMachines;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the exception handler of the machines that <see cref="LpUnit"/> sets: an exception is logged, unless it was caused by stopping the machines.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class MachineExceptionTest : IClassFixture<LpFixture>
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly LpFixture fixture;

    public MachineExceptionTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task AnExceptionIsLoggedUnlessTheStopCausedIt()
    {
        var bigMachine = this.fixture.ServiceProvider.GetRequiredService<LpUnit>().BigMachine;
        await bigMachine.ManualControl.GetOrCreate<FailingMachine>().RunAsync();
        await bigMachine.ManualControl.GetOrCreate<TimeoutMachine>().RunAsync();
        ((IBigMachine)bigMachine).ProcessExceptions(); // Before the stop, like the timer of the machines
        _ = bigMachine.ManualControl.GetOrCreate<WaitingMachine>().RunAsync();
        await WaitingMachine.Started.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.True(await bigMachine.StopAsync(Timeout, TestContext.Current.CancellationToken)); // Passes all exceptions to the handler.

        var log = await this.fixture.ReadLog();
        Assert.Contains("The reason of the failure", log);
        Assert.Contains($"{nameof(FailingMachine)}.Initial", log); // The stack trace
        Assert.Contains($"{nameof(TimeoutMachine)}.Initial", log); // A cancellation, but not by the stop
        Assert.DoesNotContain(nameof(WaitingMachine), log);
    }
}

/// <summary>
/// Throws an exception in its first run.
/// </summary>
[MachineObject]
public partial class FailingMachine : Machine
{
    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
        => throw new InvalidOperationException("The reason of the failure");
}

/// <summary>
/// Throws the exception of a timeout in its first run.
/// </summary>
[MachineObject]
public partial class TimeoutMachine : Machine
{
    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
        => throw new TaskCanceledException();
}

/// <summary>
/// Runs until the machines are stopped, and then throws the exception of the cancellation. <see cref="Started"/> is completed only once in the process.
/// </summary>
[MachineObject]
public partial class WaitingMachine : Machine
{// Waits until the machines are stopped.
    private static readonly TaskCompletionSource StartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Task Started => StartedSource.Task;

    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
    {
        StartedSource.TrySetResult();
        await Task.Delay(System.Threading.Timeout.Infinite, this.CancellationToken);
        return StateResult.Terminate;
    }
}
