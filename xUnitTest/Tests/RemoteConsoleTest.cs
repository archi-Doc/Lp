// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.NetServices;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using SimpleCommandLine;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the services of the remote console, <see cref="IRemoteUserInterfaceSender"/> and <see cref="IRemoteUserInterfaceReceiver"/>: output, prompts, cancellation, timeout and authentication. <see cref="RemoteSubcommandTest"/> tests the command.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class RemoteConsoleTest : IClassFixture<LpNetworkFixture>
{// Connects in the same way as RemoteSubcommand.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CommandTimeout = Timeout * 3; // The server aborts a command after this time, so a test must fail before.

    private readonly LpNetworkFixture fixture;

    public RemoteConsoleTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IConnectionTestService>();
    }

    [Fact]
    public async Task TheOutputOfACommandIsSentToTheClient()
    {
        var (connection, sender, receiver, result) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            Assert.Equal(NetResult.Success, result);
            await this.Run(sender, receiver, "inspect");
            await this.WaitForLine(x => x.StartsWith("[Server] NodeName:Server"));
        }
    }

    [Fact]
    public async Task TheStateOfTheNodesIsSentToTheClient()
    {// The logger of the machine would write only to the log and the console of the server.
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "show-nodecontrol-state");
            await this.WaitForLine(x => x.Contains("[Server] Lifeline Online/Offline: "));
        }
    }

    [Fact]
    public async Task TheOutputArrivesInOrderAndBeforeTheControlReturns()
    {
        var lines = this.fixture.ClientUserInterface.Lines;
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            for (var i = 0; i < 20; i++)
            {
                var count = lines.Count;
                await this.Run(sender, receiver, "inspect");
                Assert.Collection(
                    lines.Skip(count),
                    x => Assert.Contains("InspectSubcommand", x), // The log
                    x => Assert.StartsWith("[Server] Lp (", x),
                    x => Assert.StartsWith("[Server] NodeName:", x),
                    x => Assert.StartsWith("[Server] Own NetNode ", x),
                    x => Assert.StartsWith("[Server] Remote key: ", x),
                    x => Assert.StartsWith("[Server] Merger public key: ", x),
                    x => Assert.StartsWith("[Server] RelayMerger public key: ", x),
                    x => Assert.StartsWith("[Server] Linker public key: ", x));
            }
        }
    }

    [Fact]
    public async Task AnExceptionOfACommandIsReportedToTheClient()
    {
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 5000000"); // Longer than Task.Delay supports.
            await this.WaitForLine(x => x.Contains(nameof(ArgumentOutOfRangeException)));

            await this.Run(sender, receiver, "freeze 0"); // The console is still available.
            await this.WaitForLine(x => x == "[Server] Freeze completed");
        }
    }

    [Fact]
    public async Task ACanceledCommandReturnsTheControlWithoutAnError()
    {
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 1000", async id => Assert.Equal(NetResult.Success, await sender.Cancel(id)));
            Assert.DoesNotContain(this.fixture.ClientUserInterface.Lines, x => x.Contains(nameof(OperationCanceledException)) || x.Contains(nameof(TaskCanceledException)));
        }
    }

    [Fact]
    public async Task ACommandThatHasBeenCanceledBeforeItArrivesIsNotExecuted()
    {// If a packet is sent again, the cancellation can overtake the command.
        var lines = this.fixture.ClientUserInterface.Lines;
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            var stack = this.fixture.ClientContext.ServiceProvider.GetRequiredService<ExecutionStack>();
            using var group1 = stack.PushNew(this.fixture.ClientContext.ExecutionRoot);
            using var group2 = stack.PushNew(this.fixture.ClientContext.ExecutionRoot);
            Assert.Equal(NetResult.Success, await sender.Cancel(group1.Id));
            Assert.Equal(NetResult.Success, await sender.Cancel(group2.Id)); // The user does not wait until the first command has been sent.

            var count = lines.Count;
            foreach (var x in new[] { group1, group2, })
            {
                Assert.Equal(NetResult.Success, await sender.Send(x.Id, "freeze 0"));
                await x.CompletionTask.WaitAsync(Timeout, TestContext.Current.CancellationToken);
            }

            Assert.Equal(count, lines.Count);
            await this.Run(sender, receiver, "freeze 0"); // The console is still available.
            Assert.Equal(count + 2, lines.Count);
        }
    }

    [Fact]
    public async Task ACancellationEndsOnlyItsCommand()
    {
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 1000", async id =>
            {
                var command = this.FindCommand(id);
                Assert.NotNull(command);
                await this.Run(sender, receiver, "freeze 1001", async newerId =>
                {
                    var newerCommand = this.FindCommand(newerId);
                    Assert.NotNull(newerCommand);
                    Assert.Equal(NetResult.Success, await sender.Cancel(id));
                    Assert.True(command.IsTerminated);
                    Assert.False(newerCommand.IsTerminated);
                    Assert.Equal(NetResult.Success, await sender.Cancel(newerId));
                    Assert.True(newerCommand.IsTerminated);
                });
            });
        }
    }

    [Fact]
    public async Task ACanceledCommandCanStillStartANestedSession()
    {// The cancellation can arrive before the command has pushed the group of its session. The session then ends at once, without an exception.
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 1002", async id =>
            {
                await this.WaitForLine(x => x == "[Server] Freeze for 1002 seconds");
                var command = Assert.IsAssignableFrom<ExecutionGroup>(this.FindCommand(id));
                bool? isTerminated = default;
                using var registration = command.CancellationToken.Register(() =>
                {
                    using var session = new ExecutionGroup(command);
                    isTerminated = session.IsTerminated;
                });

                Assert.Equal(NetResult.Success, await sender.Cancel(id));
                Assert.True(isTerminated);
            });
        }
    }

    [Fact]
    public async Task OverlappingCommandsAreIndependent()
    {// A user who cancels a command can enter the next one before the server has received the first one.
        var lines = this.fixture.ClientUserInterface.Lines;
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            for (var i = 0; i < 50; i++)
            {
                var count = lines.Count;
                await Task.WhenAll(this.Run(sender, receiver, "freeze 0"), this.Run(sender, receiver, "unknown"));
                Assert.Single(lines.Skip(count), x => x == "[Server] Freeze completed");
            }
        }
    }

    [Fact]
    public async Task TheCommandsEndIfTheConnectionIsClosed()
    {
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 1000", async id =>
            {
                var command = this.FindCommand(id);
                Assert.NotNull(command);
                Assert.Equal(NetResult.Success, await connection.GetService<IConnectionTestService>().ReleaseRemoteConsole());
                Assert.True(command.IsTerminated);
            });
        }
    }

    [Fact]
    public async Task ACanceledPromptIsNotAnAnswer()
    {// The prompts of this command are ReadLine and ReadYesNo.
        var ui = this.fixture.ClientUserInterface;
        ui.WaitsForCancellation = true;
        try
        {
            var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
            using (connection)
            {
                await this.Run(sender, receiver, "interactive-test", async id =>
                {
                    var stack = this.fixture.ClientContext.ServiceProvider.GetRequiredService<ExecutionStack>();
                    await Polling.WaitFor(() => ui.InputTokens.Any(x => x == stack.Find(id)!.CancellationToken)); // The user sees the prompt.
                    stack.Find(id)!.RequestTermination(); // Ends the prompt before the server cancels the command.
                    await this.WaitForLine(x => x == "[Server] ReadLine: Canceled");
                    await sender.Cancel(id);
                });

                await this.WaitForLine(x => x == "[Server] No...");
                Assert.DoesNotContain("[Server] Yes!", ui.Lines);
            }
        }
        finally
        {
            ui.WaitsForCancellation = false;
        }
    }

    [Fact]
    public async Task ASignalOnTheConsoleOfTheServerDoesNotReachTheSessionOfARemoteUser()
    {
        var ui = this.fixture.ClientUserInterface;
        ui.WaitsForCancellation = true;
        try
        {
            var signals = new List<ExecutionSignal>();
            var serverStack = this.fixture.ServiceProvider.GetRequiredService<ExecutionStack>();
            using var serverGroup = serverStack.PushNew(this.fixture.Context.ExecutionRoot, (x, signal) => signals.Add(signal)); // The console of the server
            var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
            using (connection)
            {
                var command = $"operate-credit -Code {SeedKey.NewSignature().UnsafeToString()} -CreditIdentity {StringHelper.SerializeToString(Example.CreditIdentity)}";
                await this.Run(sender, receiver, command, async id =>
                {
                    var stack = this.fixture.ClientContext.ServiceProvider.GetRequiredService<ExecutionStack>();
                    await Polling.WaitFor(() => ui.InputTokens.Any(x => x == stack.Find(id)!.CancellationToken)); // The user sees the prompt.

                    Assert.Same(serverGroup, serverStack.LastCore);
                    serverStack.LastCore!.SendSignal(ExecutionSignal.Cancel); // Ctrl+Q
                    serverStack.LastCore!.SendSignal(ExecutionSignal.Terminate); // Ctrl+C
                    Assert.Equal([ExecutionSignal.Cancel, ExecutionSignal.Terminate], signals);
                    Assert.False(stack.Find(id)!.IsTerminated);

                    Assert.Equal(NetResult.Success, await sender.Cancel(id)); // The remote user can still end the session.
                    stack.Find(id)!.RequestTermination();
                });
            }
        }
        finally
        {
            ui.WaitsForCancellation = false;
        }
    }

    [Fact]
    public async Task AnUnknownRemoteCommandIsNotReplacedByAnEnvironmentVariable()
    {
        Environment.SetEnvironmentVariable(SimpleParser.CommandEnvironmentVariableName, "freeze");
        try
        {
            var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
            using (connection)
            {
                await this.Run(sender, receiver, "unknown-command");
                await this.WaitForLine(x => x.Contains("Specify the command name"));
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(SimpleParser.CommandEnvironmentVariableName, null);
        }
    }

    [Fact]
    public async Task APromptOnALostConnectionIsTerminated()
    {
        var (connection, _, _, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        var service = new RemoteUserInterfaceService(connection.GetService<IRemoteUserInterfaceReceiver>());
        connection.Dispose();

        var token = TestContext.Current.CancellationToken;
        Assert.Equal(InputResultKind.Terminated, (await service.ReadLineAsync(token)).Kind);
        Assert.Equal(InputResultKind.Terminated, (await service.ReadLine(true, default, token)).Kind);
        Assert.Equal(InputResultKind.Terminated, (await service.ReadPassword(true, default, token)).Kind);
        Assert.Equal(InputResultKind.Terminated, await service.ReadYesNo(true, default, token));
        Assert.Equal(InputResultKind.Canceled, await service.ReadYesNo(true, default, new CancellationToken(true)));
    }

    [Fact]
    public async Task APromptOfAFinishedCommandIsCanceled()
    {// Nothing could end the prompt, since the command is no longer on the stack.
        var (connection, _, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            var count = this.fixture.ClientUserInterface.InputTokens.Count;
            receiver.Id = -1;
            Assert.Equal(InputResultKind.Canceled, (await receiver.ReadLine(TestContext.Current.CancellationToken)).Value?.Kind);
            Assert.Equal(InputResultKind.Canceled, (await receiver.ReadLine(true, default, TestContext.Current.CancellationToken)).Value?.Kind);
            Assert.Equal(InputResultKind.Canceled, (await receiver.ReadPassword(true, default, TestContext.Current.CancellationToken)).Value?.Kind);
            Assert.Equal(InputResultKind.Canceled, (await receiver.ReadYesNo(true, default, TestContext.Current.CancellationToken)).Value?.Kind);
            Assert.Equal(count, this.fixture.ClientUserInterface.InputTokens.Count);
        }
    }

    [Fact]
    public async Task ThePasswordIsRequestedOnTheRemoteConsole()
    {
        this.fixture.ServiceProvider.GetRequiredService<AuthorityControl>().NewAuthority("locked", "pass", new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10)));
        var ui = this.fixture.ClientUserInterface;
        var creditIdentity = StringHelper.SerializeToString(Example.CreditIdentity);
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            var requests = ui.PasswordRequests;
            await this.Run(sender, receiver, $"operate-credit -Code locked -CreditIdentity {creditIdentity}");
            Assert.Equal(requests + 1, ui.PasswordRequests);
            await this.WaitForLine(x => x == $"[Server] {HashedString.Get(Hashed.Authority.NotAvailable, "locked")}");

            await this.Run(sender, receiver, $"operate-credit -Code unknown -CreditIdentity {creditIdentity}");
            await this.WaitForLine(x => x == $"[Server] {HashedString.Get(Hashed.Error.NoPrivateKey)}");
        }
    }

    [Fact]
    public async Task ACommandThatTakesTooLongIsReportedToTheClient()
    {
        var netBase = this.fixture.ServiceProvider.GetRequiredService<NetBase>();
        var agreement = netBase.DefaultAgreement;
        netBase.DefaultAgreement = agreement with { TransmissionTimeout = TimeSpan.FromSeconds(1), };
        try
        {
            var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, TimeSpan.FromSeconds(1));
            using (connection)
            {
                await this.Run(sender, receiver, "freeze 1000");
                await this.WaitForLine(x => x.Contains(HashedString.Get(Hashed.Error.CommandTimeout)));
            }
        }
        finally
        {
            netBase.DefaultAgreement = agreement;
        }
    }

    [Fact]
    public async Task ACommandWithoutAnIdIsNotExecuted()
    {// Nobody could cancel it, or get the control back.
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            Assert.Equal(NetResult.InvalidData, await sender.Send(0, "unknown-command"));
            var count = this.fixture.ClientUserInterface.Lines.Count;
            await this.Run(sender, receiver, "freeze 0");
            Assert.Equal(count + 2, this.fixture.ClientUserInterface.Lines.Count); // Only the output of the second command
        }
    }

    [Fact]
    public async Task ATextWithoutANewLineAlsoHasThePrefixOfTheServer()
    {
        var (connection, _, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await receiver.Write("Text", ConsoleColor.Gray);
            Assert.Contains("[Server] Text", this.fixture.ClientUserInterface.Texts);
        }
    }

    [Fact]
    public async Task OnlyTheRemoteKeyIsAccepted()
    {
        var (connection, sender, _, result) = await this.Connect(SeedKey.NewSignature(), CommandTimeout);
        using (connection)
        {
            Assert.Equal(NetResult.NotAuthenticated, result);
            Assert.Equal(NetResult.NotAuthenticated, await sender.Send(1, "inspect"));
            Assert.Equal(NetResult.NotAuthenticated, await sender.Cancel(1));
        }
    }

    private async Task<(ClientConnection Connection, IRemoteUserInterfaceSender Sender, IRemoteUserInterfaceReceiver Receiver, NetResult Result)> Connect(SeedKey seedKey, TimeSpan commandTimeout)
    {
        var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);

        var agreement = new ConnectionAgreement() { MinimumConnectionRetentionMics = Mics.FromMinutes(1), TransmissionTimeout = commandTimeout, };
        var token = CertificateToken<ConnectionAgreement>.CreateAndSign(agreement, seedKey, connection);
        var serverConnection = connection.PrepareBidirectionalConnection();
        var sender = connection.GetService<IRemoteUserInterfaceSender>();
        var result = await sender.ConnectBidirectionally(token);
        connection.Agreement.EnableBidirectionalConnection = true;
        connection.Agreement.AcceptAll(token.Target);

        var context = serverConnection.GetContext();
        context.EnableNetService<IRemoteUserInterfaceReceiver>();
        var receiver = context.GetOrCreateNetService<IRemoteUserInterfaceReceiver>();
        Assert.NotNull(receiver);
        receiver.OutputPrefix = "[Server] ";
        return (connection, sender, receiver, result.Result);
    }

    private ExecutionCore? FindCommand(int id)
    {// The group of the command on the server
        return Find(this.fixture.Context.ExecutionRoot);

        ExecutionCore? Find(ExecutionGroup group)
            => group.FindChild(id) ?? group.GetChildren().OfType<ExecutionGroup>().Select(Find).FirstOrDefault(x => x is not null);
    }

    private Task WaitForLine(Func<string, bool> predicate)
        => Polling.WaitFor(() => this.fixture.ClientUserInterface.Lines.Any(predicate)); // The command may still be running.

    private async Task Run(IRemoteUserInterfaceSender sender, IRemoteUserInterfaceReceiver receiver, string command, Func<int, Task>? action = null)
    {
        var stack = this.fixture.ClientContext.ServiceProvider.GetRequiredService<ExecutionStack>();
        using var group = stack.PushNew(this.fixture.ClientContext.ExecutionRoot);
        receiver.Id = group.Id;
        Assert.Equal(NetResult.Success, await sender.Send(group.Id, command));
        if (action is not null)
        {
            await action(group.Id);
        }

        await group.CompletionTask.WaitAsync(Timeout, TestContext.Current.CancellationToken); // Completed when the server returns the control.
    }
}
