// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using BigMachines;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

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
        _ = bigMachine.ManualControl.GetOrCreate<WaitingMachine>().RunAsync();
        await WaitingMachine.Started.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.True(await bigMachine.StopAsync(Timeout, TestContext.Current.CancellationToken)); // Passes all exceptions to the handler.

        var log = await this.fixture.ReadLog();
        Assert.Contains("The reason of the failure", log);
        Assert.Contains($"{nameof(FailingMachine)}.Initial", log); // The stack trace
        Assert.DoesNotContain(nameof(WaitingMachine), log);
    }
}

[MachineObject]
public partial class FailingMachine : Machine
{
    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
        => throw new InvalidOperationException("The reason of the failure");
}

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
