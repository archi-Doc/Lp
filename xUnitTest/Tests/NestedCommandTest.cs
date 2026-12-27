// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using SimpleCommandLine;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="NestedCommand{TCommand}"/>: a canceled command returns to the prompt of the session, and a terminated session ends without an exception.
/// </summary>
public sealed class NestedCommandTest : IDisposable
{
    private const string Exception = nameof(TaskCanceledException);

    private readonly ScriptedUserInterfaceService ui = new();
    private readonly UnitContext context;
    private readonly ExecutionStack stack;

    public NestedCommandTest()
    {
        this.context = new UnitBuilder().Configure(context =>
        {
            context.AddSingleton<ExecutionStack>();
            context.Services.AddSingleton<IUserInterfaceService>(this.ui);
            context.AddTransient<Session>();
            var group = context.GetCommandGroup(typeof(Session));
            group.AddCommand(typeof(WaitCommand));
            group.AddCommand(typeof(PrintCommand));
            group.AddCommand(typeof(FailCommand));
        }).Build().Context;
        this.stack = this.context.ServiceProvider.GetRequiredService<ExecutionStack>();
    }

    public void Dispose()
        => this.context.ExecutionRoot.Dispose();

    [Fact]
    public async Task ACanceledCommandDoesNotEndTheSession()
    {
        await this.Run(() => this.stack.LastCore!.SendSignal(ExecutionSignal.Cancel));
        Assert.DoesNotContain(this.ui.Lines, x => x.Contains(Exception));
        Assert.Contains(PrintCommand.Text, this.ui.Lines);
    }

    [Fact]
    public async Task ATerminatedSessionEndsWithoutAnException()
    {
        await this.Run(() => this.context.ExecutionRoot.RequestTermination());
        Assert.DoesNotContain(this.ui.Lines, x => x.Contains(Exception));
        Assert.DoesNotContain(PrintCommand.Text, this.ui.Lines);
    }

    [Fact]
    public async Task ATerminatedSessionDoesNotExecuteTheNextCommand()
    {
        await this.Run(() => _ = this.stack.TerminateSession(() => this.ui.Lines.Contains(HashedString.Get(Hashed.Dialog.Exit))));
        Assert.DoesNotContain(PrintCommand.Text, this.ui.Lines);
    }

    [Fact]
    public async Task AMistakeOrAFailureIsShownAndDoesNotEndTheApplication()
    {
        await this.Run([string.Empty, "unknown", "print", "fail"], () => true, () => { });
        Assert.Equal(2, this.ui.Lines.Count(x => x == "Invalid subcommand."));
        Assert.Contains(PrintCommand.Text, this.ui.Lines);
        Assert.Contains(this.ui.Lines, x => x.Contains(FailCommand.Text));
        Assert.True(this.context.ExecutionRoot.CanContinue);
    }

    [Fact]
    public async Task ATerminationAtThePromptEndsOnlyTheSession()
    {
        this.ui.WaitsForCancellation = true;
        await this.Run(["print"], () => this.ui.InputTokens.Count == 2, () => this.stack.LastCore!.SendSignal(ExecutionSignal.Terminate));
        Assert.Contains(HashedString.Get(Hashed.Dialog.Exit), this.ui.Lines);
        Assert.True(this.context.ExecutionRoot.CanContinue);
    }

    private Task Run(Action action) // The action is executed while the first command waits.
        => this.Run(["wait", "print", "exit"], () => this.ui.Lines.Contains(WaitCommand.Text), action);

    private async Task Run(string[] commands, Func<bool> condition, Action action)
    {
        var lines = new Queue<string>(commands);
        this.ui.LineSource = () => lines.TryDequeue(out var line) ? line : null;
        using var group = new ExecutionGroup(this.context.ExecutionRoot);
        var task = this.context.ServiceProvider.GetRequiredService<Session>().MainAsync(group.CancellationToken);
        await Polling.WaitFor(condition);
        action();
        await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    private sealed class Session(UnitContext context, IServiceProvider serviceProvider) : NestedCommand<Session>(context, serviceProvider)
    {
    }

    [SimpleCommand("wait")]
    private sealed class WaitCommand(IUserInterfaceService userInterfaceService) : ISimpleCommand
    {
        public const string Text = "Waiting";

        public async Task Execute(string[] args, CancellationToken cancellationToken)
        {
            userInterfaceService.WriteLine(Text);
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    [SimpleCommand("print")]
    private sealed class PrintCommand(IUserInterfaceService userInterfaceService) : ISimpleCommand
    {
        public const string Text = "Printed";

        public async Task Execute(string[] args, CancellationToken cancellationToken)
            => userInterfaceService.WriteLine(Text);
    }

    [SimpleCommand("fail")]
    private sealed class FailCommand : ISimpleCommand
    {
        public const string Text = "The reason of the failure";

        public async Task Execute(string[] args, CancellationToken cancellationToken)
            => throw new InvalidOperationException(Text);
    }
}
