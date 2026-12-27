// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Threading;
using Lp;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="RemoteSubcommand"/>: the commands are executed on the server, a cancellation returns to the prompt, and a lost connection ends the session.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class RemoteSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{// The client executes the command, and the unit is the server.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly LpNetworkFixture fixture;
    private readonly ExecutionStack stack;
    private readonly ScriptedUserInterfaceService ui = new();
    private readonly LocalAddressScope localAddresses = new();

    public RemoteSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.stack = fixture.ClientContext.ServiceProvider.GetRequiredService<ExecutionStack>();
        fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IConnectionTestService>();
    }

    public void Dispose()
        => this.localAddresses.Dispose();

    [Fact]
    public async Task TheCommandsAreExecutedOnTheServer()
    {
        this.Enter("freeze 0", "inspect", "exit");
        await this.Execute(this.fixture.ServerNode);
        Assert.Contains("[Server] Freeze completed", this.ui.Lines);
        Assert.Contains(this.ui.Lines, x => x.StartsWith("[Server] NodeName:Server"));
    }

    [Fact]
    public async Task ACanceledCommandReturnsThePrompt()
    {
        this.Enter("freeze 1000", "freeze 0", "exit");
        var task = this.Execute(this.fixture.ServerNode);
        await Polling.WaitFor(() => this.ui.Lines.Contains("[Server] Freeze for 1000 seconds"));
        this.stack.LastCore!.SendSignal(ExecutionSignal.Cancel);
        await task;
        Assert.Contains(HashedString.Get(Hashed.Dialog.Canceled), this.ui.Lines);
        Assert.Contains("[Server] Freeze completed", this.ui.Lines);
    }

    [Fact]
    public async Task ALostConnectionEndsTheSession()
    {// Nobody can return the control.
        this.Enter("freeze 1000", "freeze 0");
        var task = this.Execute(this.fixture.ServerNode);
        await Polling.WaitFor(() => this.ui.Lines.Contains("[Server] Freeze for 1000 seconds"));

        using (var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.ReuseOnly))
        {// The connection of the command
            Assert.NotNull(connection);
            Assert.Equal(NetResult.Closed, await connection.GetService<IConnectionTestService>().Close());
        }

        await task;
        Assert.Contains(HashedString.FromEnum(NetResult.Closed), this.ui.Lines);
        Assert.DoesNotContain(HashedString.Get(Hashed.Dialog.Canceled), this.ui.Lines);
        Assert.DoesNotContain("[Server] Freeze completed", this.ui.Lines);
    }

    [Fact]
    public async Task ACommandThatTheServerRejectsEndsTheSession()
    {
        this.Enter(
            () =>
            {
                Assert.Equal(NetResult.Success, Task.Run(this.ReleaseRemoteConsole).GetAwaiter().GetResult());
                return "freeze 0";
            },
            () => "freeze 0");
        await this.Execute(this.fixture.ServerNode);
        Assert.Contains(HashedString.FromEnum(NetResult.NoNetService), this.ui.Lines);
        Assert.Single(this.ui.InputTokens);
    }

    [Fact]
    public async Task ATerminationAtThePromptEndsOnlyTheSession()
    {
        this.ui.WaitsForCancellation = true;
        var task = this.Execute(this.fixture.ServerNode);
        await Polling.WaitFor(() => this.ui.InputTokens.Count == 1);
        this.stack.LastCore!.SendSignal(ExecutionSignal.Terminate);
        await task;
        Assert.Contains(HashedString.Get(Hashed.Dialog.Exit), this.ui.Lines);
        Assert.True(this.fixture.ClientContext.ExecutionRoot.CanContinue);
    }

    [Fact]
    public async Task ATerminatedSessionDoesNotExecuteTheNextCommand()
    {
        this.Enter("freeze 1000", "freeze 0", "exit");
        var task = this.Execute(this.fixture.ServerNode);
        await Polling.WaitFor(() => this.ui.Lines.Contains("[Server] Freeze for 1000 seconds"));
        await this.stack.TerminateSession(() => this.ui.Lines.Contains(HashedString.Get(Hashed.Dialog.Exit)));
        await task;
        Assert.DoesNotContain("[Server] Freeze completed", this.ui.Lines);
    }

    [Fact]
    public async Task ACommandThatCannotBeSentCanBeCanceled()
    {
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        this.Enter(() =>
        {
            proxy.Cut();
            return "freeze 0";
        });

        var task = this.Execute(new(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey));
        await Polling.WaitFor(() => this.stack.Count == 2); // The session and its command
        this.stack.LastCore!.SendSignal(ExecutionSignal.Cancel);
        await task; // Otherwise, the prompt returns only after the timeout of the transmission (one minute).
        Assert.Equal(2, this.ui.InputTokens.Count);
        Assert.Contains(HashedString.Get(Hashed.Dialog.Canceled), this.ui.Lines);
    }

    [Fact]
    public async Task ACommandThatIsCanceledWhileItConnectsDoesNotOpenASession()
    {
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        using var group = new ExecutionGroup(this.fixture.ClientContext.ExecutionRoot);
        proxy.OnForward = () => group.RequestTermination();
        var log = await this.fixture.ReadLog(() => this.Execute(new(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey), group: group));
        Assert.True(group.IsTerminated);
        Assert.Empty(log); // The server has not received the token of the remote key either.
        Assert.DoesNotContain(HashedString.Get(Hashed.Dialog.Exit), this.ui.Lines);
    }

    [Fact]
    public async Task ACommandThatIsCanceledWhileTheServerAnswersIsNotAFailure()
    {
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        using var group = new ExecutionGroup(this.fixture.ClientContext.ExecutionRoot);
        var count = 0;
        proxy.OnForward = () =>
        {
            if (Interlocked.Increment(ref count) == 3)
            {// The first two packets establish the connection, and the third one contains the token. The server refuses its key.
                group.RequestTermination();
            }
        };

        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey);
        Assert.DoesNotContain(nameof(RemoteSubcommand), await this.fixture.ReadLog(() => this.Execute(node, SeedKey.NewSignature(), group)));
        Assert.True(group.IsTerminated);
        Assert.DoesNotContain(HashedString.FromEnum(NetResult.NotAuthenticated), this.ui.Lines);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheClientDecidesOnTheColorsOfTheLog(bool enableColor)
    {// The server has formatted the lines with its own option.
        this.ui.EnableColor = enableColor;
        this.Enter("inspect", "exit");
        await this.Execute(this.fixture.ServerNode);
        Assert.Equal(enableColor, Assert.Single(this.ui.Lines, x => x.Contains("InspectSubcommand")).Contains('\u001b'));
        Assert.Contains(this.ui.Lines, x => x.StartsWith("[Server] NodeName:Server"));
    }

    [Fact]
    public async Task ARefusedConnectionIsAnError()
    {
        this.Enter("freeze 0");
        await this.Execute(this.fixture.ServerNode, SeedKey.NewSignature());
        Assert.Contains($"[ERR {nameof(RemoteSubcommand)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", await this.fixture.ReadLog());
        Assert.Contains(HashedString.FromEnum(NetResult.NotAuthenticated), this.ui.Lines);
    }

    [Fact]
    public async Task TheNameOfTheServerCannotControlTheConsole()
    {// The name comes from the server, and precedes every line and prompt.
        var lpBase = this.fixture.ServiceProvider.GetRequiredService<LpBase>();
        var options = lpBase.Options;
        lpBase.Initialize(lpBase.DataDirectory, options with { NodeName = "\u001b[2JSer\r\nver" + new string('x', 1_000), }, true, string.Empty);
        try
        {
            this.Enter("freeze 0", "exit");
            await this.Execute(this.fixture.ServerNode);
            Assert.Contains($"[{"[2JServer".PadRight(Alias.MaxAliasLength, 'x')}] Freeze completed", this.ui.Lines);
            Assert.DoesNotContain(this.ui.Lines, x => x.Any(char.IsControl));
        }
        finally
        {
            lpBase.Initialize(lpBase.DataDirectory, options, true, string.Empty);
        }
    }

    private async Task<NetResult> ReleaseRemoteConsole()
    {
        using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.ReuseOnly); // The connection of the command
        return await connection!.GetService<IConnectionTestService>().ReleaseRemoteConsole();
    }

    private void Enter(params string[] lines)
        => this.Enter(lines.Select(x => (Func<string>)(() => x)).ToArray());

    private void Enter(params Func<string>[] lines)
    {// The session ends if there is no more input.
        var queue = new Queue<Func<string>>(lines);
        this.ui.LineSource = () => queue.TryDequeue(out var line) ? line() : null;
    }

    private async Task Execute(NetNode node, SeedKey? seedKey = null, ExecutionGroup? group = null)
    {
        using var newGroup = group is null ? new ExecutionGroup(this.fixture.ClientContext.ExecutionRoot) : null;
        var command = ActivatorUtilities.CreateInstance<RemoteSubcommand>(this.fixture.ServiceProvider, this.ui, this.fixture.Client, this.stack);
        await command.Execute(new() { Node = node.ToString(), Code = (seedKey ?? this.fixture.RemoteSeedKey).UnsafeToString(), }, [], (group ?? newGroup)!.CancellationToken).WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }
}
