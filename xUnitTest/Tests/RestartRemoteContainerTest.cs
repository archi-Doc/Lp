// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Lp;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Interfaces;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Counts the restarts instead of restarting a container. Its state is static, so a test has to reset it.
/// </summary>
[NetObject]
public class RemoteControlStub : IRemoteControl
{
    public static int RestartCount { get; set; }

    public static Action? OnRestart { get; set; }

    public static NetResult Result { get; set; }

    async Task<NetResult> IRemoteControl.Restart()
    {
        RestartCount++;
        OnRestart?.Invoke();
        return Result;
    }
}

/// <summary>
/// Tests <see cref="RestartRemoteContainerSubcommand"/>: it restarts the container and pings it, and reports a failed authentication or a container that does not answer. A command that has already been canceled does not restart the container.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class RestartRemoteContainerTest : IClassFixture<LpNetworkFixture>, IDisposable
{// The unit is the runner, and a proxy to it is the container.
    private static readonly SeedKey SeedKey = SeedKey.NewSignature(); // The connection is reused, and accepts only one key.

    private readonly LpNetworkFixture fixture;
    private readonly UdpProxy container;
    private readonly LocalAddressScope localAddresses = new();
    private readonly long retransmissionTimeout;

    public RestartRemoteContainerTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.container = new(fixture.ServerNode.Address.Port);
        this.retransmissionTimeout = fixture.Client.PacketTerminal.RetransmissionTimeoutMics;
        fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IRemoteControl>();
        RemoteControlStub.RestartCount = 0;
        RemoteControlStub.Result = NetResult.Success;
    }

    public void Dispose()
    {
        RemoteControlStub.OnRestart = null;
        this.localAddresses.Dispose();
        this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = this.retransmissionTimeout;
        this.container.Dispose();
    }

    [Fact]
    public async Task TheCommandEndsWhenTheContainerAnswers()
    {
        var log = await this.Execute(TestContext.Current.CancellationToken);
        Assert.Equal(1, RemoteControlStub.RestartCount);
        Assert.Contains("Restart: Success", log);
        Assert.EndsWith($"Ping 127.0.0.1:{this.container.Port}: Success", log);
    }

    [Fact]
    public async Task AContainerThatDoesNotAnswerIsAnError()
    {
        RemoteControlStub.OnRestart = () =>
        {
            this.container.Cut();
            this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10); // Only the pings follow, and nobody answers them.
        };

        var log = await this.Execute(TestContext.Current.CancellationToken);
        Assert.Equal(1, RemoteControlStub.RestartCount);
        Assert.EndsWith($"[ERR {nameof(RestartRemoteContainerSubcommand)}] {HashedString.Get(Hashed.Error.NoPingFromContainer)}", log);
    }

    [Fact]
    public async Task AContainerThatIsNotRunningIsRestartedAndAFailedRestartEndsTheCommand()
    {
        using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode); // The command reuses it, so the short timeout applies only to the ping.
        Assert.NotNull(connection);
        this.container.Cut();
        this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        RemoteControlStub.Result = NetResult.InvalidOperation;
        var log = await this.Execute(TestContext.Current.CancellationToken);
        Assert.Equal(1, RemoteControlStub.RestartCount);
        Assert.Contains($"[ERR {nameof(RestartRemoteContainerSubcommand)}] {HashedString.Get(Hashed.Error.NoPingFromContainer)}", log);
        Assert.EndsWith($"[ERR {nameof(RestartRemoteContainerSubcommand)}] Restart: {NetResult.InvalidOperation}", log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterTheRestartTheCommandCanBeCanceledAtOnce(bool whilePinging)
    {
        using var source = new CancellationTokenSource();
        RemoteControlStub.OnRestart = () =>
        {
            this.container.Cut();
            this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
            if (!whilePinging)
            {// The command waits for the start of the container.
                source.Cancel();
            }
        };

        var command = ActivatorUtilities.CreateInstance<RestartRemoteContainerSubcommand>(this.fixture.ServiceProvider, this.fixture.Client);
        command.WaitInterval = whilePinging ? TimeSpan.Zero : TimeSpan.FromMinutes(1);
        command.PingInterval = TimeSpan.FromMinutes(1);
        var options = new RestartRemoteContainerOptions() { RunnerNode = this.fixture.ServerNode.ToString(), RemotePrivault = SeedKey.UnsafeToString(), ContainerPort = (ushort)this.container.Port, };
        var failedPing = $"Ping 127.0.0.1:{this.container.Port}: {NetResult.Timeout}";
        var log = await this.fixture.ReadLog(async () =>
        {
            var task = command.Execute(options, [], source.Token);
            if (whilePinging)
            {
                await Polling.WaitFor(async () => (await this.fixture.ReadLog()).Contains(failedPing));
                source.Cancel();
            }

            await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        });

        Assert.Equal(1, RemoteControlStub.RestartCount);
        Assert.EndsWith(whilePinging ? failedPing : "Waiting...", log);
    }

    [Fact]
    public async Task ACanceledCommandDoesNotRestartTheContainer()
    {
        this.container.Cut();
        var log = await this.Execute(new(true));
        Assert.Equal(0, RemoteControlStub.RestartCount);
        Assert.EndsWith($"Ping 127.0.0.1:{this.container.Port}: Canceled", log);
    }

    [Theory]
    [InlineData(1, true)] // The request to connect. The failure is not reported after the cancellation.
    [InlineData(3, false)] // The authentication, which follows the response
    public async Task ACommandThatIsCanceledWhileItConnectsDoesNotRestartTheContainer(int packet, bool cut)
    {
        this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = cut ? Mics.FromMilliseconds(10) : this.retransmissionTimeout;
        using var source = new CancellationTokenSource();
        using var runner = new UdpProxy(this.fixture.ServerNode.Address.Port); // Its own address, so the command cannot reuse a connection.
        var count = 0;
        runner.OnForward = () =>
        {
            if (Interlocked.Increment(ref count) == packet)
            {
                source.Cancel();
                if (cut)
                {
                    runner.Cut();
                }
            }
        };

        var log = await this.Execute(source.Token, runner: runner);
        Assert.True(source.IsCancellationRequested);
        Assert.Equal(0, RemoteControlStub.RestartCount);
        Assert.Empty(log);
    }

    [Fact]
    public async Task TheReasonOfAFailedAuthenticationIsLogged()
    {
        using (var connection = await this.fixture.Client.Connect(this.fixture.ServerNode))
        {// The command reuses this connection.
            Assert.NotNull(connection);
            Assert.Equal(NetResult.Success, await connection.SetAuthenticationToken(AuthenticationToken.CreateAndSign(SeedKey, connection)));
        }

        var log = await this.Execute(TestContext.Current.CancellationToken, SeedKey.NewSignature());
        Assert.Equal(0, RemoteControlStub.RestartCount);
        Assert.EndsWith($"[ERR {nameof(RestartRemoteContainerSubcommand)}] {HashedString.FromEnum(NetResult.InvalidOperation)}", log);
    }

    private Task<string> Execute(CancellationToken cancellationToken, SeedKey? seedKey = null, UdpProxy? runner = null)
    {// Returns the log of the command. A runner behind a proxy has no container, so no ping precedes the connection.
        var command = ActivatorUtilities.CreateInstance<RestartRemoteContainerSubcommand>(this.fixture.ServiceProvider, this.fixture.Client);
        command.WaitInterval = TimeSpan.Zero;
        command.PingInterval = TimeSpan.FromMilliseconds(1);
        var options = new RestartRemoteContainerOptions()
        {
            RunnerNode = (runner is null ? this.fixture.ServerNode : new(new NetAddress(IPAddress.Loopback, (ushort)runner.Port), this.fixture.ServerNode.PublicKey)).ToString(),
            RemotePrivault = (seedKey ?? SeedKey).UnsafeToString(),
            ContainerPort = runner is null ? (ushort)this.container.Port : (ushort)0,
        };

        return this.fixture.ReadLog(() => command.Execute(options, [], cancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
    }
}
