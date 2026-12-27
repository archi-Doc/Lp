// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Lp;
using Lp.NetServices;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class RemoteConsoleTest : IClassFixture<LpNetworkFixture>
{// Connects in the same way as RemoteSubcommand.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CommandTimeout = Timeout * 3; // The server aborts a command after this time, so a test must fail before.

    private readonly LpNetworkFixture fixture;

    public RemoteConsoleTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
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
    public async Task AnExceptionOfACommandIsReportedToTheClient()
    {
        var (connection, sender, receiver, _) = await this.Connect(this.fixture.RemoteSeedKey, CommandTimeout);
        using (connection)
        {
            await this.Run(sender, receiver, "freeze 3000000"); // The number of milliseconds overflows.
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

    private async Task WaitForLine(Func<string, bool> predicate)
    {// The output and the return of the control are separate transmissions, so their order is not guaranteed.
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        source.CancelAfter(Timeout);
        while (!this.fixture.ClientUserInterface.Lines.Any(predicate))
        {
            await Task.Delay(10, source.Token);
        }
    }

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
