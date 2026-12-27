// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using Arc.Unit;
using Lp;
using Lp.Net;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="RobustConnection"/>: the callers share one authenticated connection, and do not connect again too early.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class RobustConnectionTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;

    public RobustConnectionTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task TheConnectionIsSharedUntilItIsClosed()
    {
        var authentications = 0;
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) =>
        {
            Interlocked.Increment(ref authentications);
            return true;
        });

        robustConnection.DurationToSuppressReconnection = Mics.FromMinutes(1);

        Assert.False(robustConnection.IsConnected);
        var connections = await Task.WhenAll(Enumerable.Range(0, 5).Select(x => robustConnection.Get(TestContext.Current.CancellationToken).AsTask()));
        var connection = connections[0];
        Assert.NotNull(connection);
        Assert.All(connections, x => Assert.Same(connection, x));
        Assert.Equal(1, authentications);
        Assert.True(robustConnection.IsConnected);
        Assert.Equal("Server", await connection.GetService<IBasalService>().GetNodeInformation());

        robustConnection.Dispose();
        Assert.False(robustConnection.IsConnected);
        Assert.False(connection.IsActive);
        Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken)); // Suppressed, since it is too early to connect again.

        robustConnection.DurationToSuppressReconnection = 0;
        var newConnection = await robustConnection.Get(TestContext.Current.CancellationToken);
        Assert.NotNull(newConnection);
        Assert.NotSame(connection, newConnection);
        Assert.Equal(2, authentications);
    }

    [Fact]
    public async Task AConnectionThatHasBeenClosedIsReplaced()
    {
        using var robustConnection = this.fixture.CreateRobustConnection(null);
        robustConnection.DurationToSuppressReconnection = 0;
        var connection = await robustConnection.Get(TestContext.Current.CancellationToken);
        Assert.NotNull(connection);
        Assert.Same(connection, await robustConnection.Get(TestContext.Current.CancellationToken));

        connection.Close(); // For example by the other node
        Assert.False(robustConnection.IsConnected);
        var newConnection = await robustConnection.Get(TestContext.Current.CancellationToken);
        Assert.NotNull(newConnection);
        Assert.NotSame(connection, newConnection);
        Assert.Equal("Server", await newConnection.GetService<IBasalService>().GetNodeInformation());
    }

    [Fact]
    public async Task ANodeThatDoesNotAnswerIsNotAuthenticated()
    {
        using var silentSocket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)((IPEndPoint)silentSocket.Client.LocalEndPoint!).Port), Alternative.PublicKey);
        var authenticated = false;
        using var robustConnection = new RobustConnection.Factory(this.fixture.Client).Create(node, async (x, _) => authenticated = true);

        var packetTerminal = this.fixture.Client.PacketTerminal;
        var retransmissionTimeout = packetTerminal.RetransmissionTimeoutMics;
        packetTerminal.RetransmissionTimeoutMics = Mics.FromMilliseconds(10);
        try
        {
            Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken));
        }
        finally
        {
            packetTerminal.RetransmissionTimeoutMics = retransmissionTimeout;
        }

        Assert.False(robustConnection.IsConnected);
        Assert.False(authenticated);
    }

    [Fact]
    public async Task TheFirstConnectionIsNotSuppressed()
    {
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) => true);
        robustConnection.DurationToSuppressReconnection = Mics.GetSystem() + Mics.FromHours(1); // Longer than the time since the computer was started.
        Assert.NotNull(await robustConnection.Get(TestContext.Current.CancellationToken));

        robustConnection.Dispose();
        Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken));

        robustConnection.DurationToSuppressReconnection = long.MaxValue;
        Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASuppressedCallDoesNotExtendTheSuppression()
    {
        using var robustConnection = this.fixture.CreateRobustConnection(null);
        robustConnection.DurationToSuppressReconnection = Mics.FromSeconds(1);
        Assert.NotNull(await robustConnection.Get(TestContext.Current.CancellationToken));
        robustConnection.Dispose();

        ClientConnection? connection = default;
        for (var i = 0; i < 100 && connection is null; i++)
        {// These calls are suppressed until the suppression of the first one ends.
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
            connection = await robustConnection.Get(TestContext.Current.CancellationToken);
        }

        Assert.NotNull(connection);
    }

    [Fact]
    public async Task CallersThatWaitForAFailedAttemptDoNotRepeatIt()
    {
        var attempts = 0;
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) =>
        {// Takes longer than the suppression, like a node that does not answer.
            if (Interlocked.Increment(ref attempts) == 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(600), TestContext.Current.CancellationToken);
            }

            return false;
        });

        robustConnection.DurationToSuppressReconnection = Mics.FromMilliseconds(500);
        var connections = await Task.WhenAll(Enumerable.Range(0, 5).Select(x => robustConnection.Get(TestContext.Current.CancellationToken).AsTask()));
        Assert.All(connections, x => Assert.Null(x));
        Assert.Equal(1, attempts);

        robustConnection.DurationToSuppressReconnection = 0;
        Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken));
        Assert.Equal(2, attempts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACanceledAttemptDoesNotDelayTheNextOne(bool whileConnecting)
    {
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port);
        proxy.OnForward = whileConnecting ? source.Cancel : null;
        List<(ClientConnection Connection, CancellationToken Token)> authentications = [];
        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)proxy.Port), this.fixture.ServerNode.PublicKey);
        using var robustConnection = new RobustConnection.Factory(this.fixture.Client).Create(node, async (x, token) =>
        {
            authentications.Add((x, token));
            if (authentications.Count == 1 && !whileConnecting)
            {
                source.Cancel();
                return false;
            }

            return true;
        });

        robustConnection.DurationToSuppressReconnection = Mics.FromMinutes(1);
        Assert.Null(await robustConnection.Get(source.Token));
        Assert.True(source.IsCancellationRequested);
        Assert.False(robustConnection.IsConnected);
        Assert.Equal(whileConnecting ? 0 : 1, authentications.Count); // Nothing is sent after the cancellation.
        Assert.DoesNotContain(authentications, x => x.Connection.IsActive || x.Token != source.Token);

        var connection = await robustConnection.Get(TestContext.Current.CancellationToken);
        Assert.NotNull(connection);
        Assert.Equal((connection, TestContext.Current.CancellationToken), authentications.Last());
    }

    [Fact]
    public async Task ACallerThatWaitsForAnotherAttemptCanBeCanceled()
    {
        using var source = new CancellationTokenSource();
        var authentication = new TaskCompletionSource<bool>();
        using var robustConnection = this.fixture.CreateRobustConnection((_, _) => authentication.Task);
        var first = robustConnection.Get(TestContext.Current.CancellationToken).AsTask();
        try
        {
            var second = robustConnection.Get(source.Token).AsTask();
            Assert.False(second.IsCompleted);
            await source.CancelAsync();
            Assert.Null(await second.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            Assert.False(first.IsCompleted);
        }
        finally
        {// Otherwise, Dispose() waits for the first attempt.
            authentication.SetResult(true);
        }

        Assert.NotNull(await first);
    }

    [Fact]
    public async Task AConnectionThatIsNotAuthenticatedIsClosed()
    {
        ClientConnection? rejected = default;
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) =>
        {
            rejected = x;
            return false;
        });

        Assert.Null(await robustConnection.Get(TestContext.Current.CancellationToken));
        Assert.False(robustConnection.IsConnected);
        Assert.False(rejected!.IsActive);
    }

    [Fact]
    public async Task AFailedConnectionIsLoggedAsAnError()
    {
        var logger = this.fixture.ServiceProvider.GetRequiredService<ILogger<RobustConnectionTest>>();
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) => false);
        Assert.Null(await robustConnection.Get(logger, TestContext.Current.CancellationToken));

        var message = HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString());
        Assert.Contains($"[ERR {nameof(RobustConnectionTest)}] {message}", await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AFailedAuthenticationDoesNotBlockTheNextAttempt()
    {
        var fail = true;
        using var robustConnection = this.fixture.CreateRobustConnection(async (x, _) => fail ? throw new InvalidOperationException() : true);
        robustConnection.DurationToSuppressReconnection = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await robustConnection.Get(TestContext.Current.CancellationToken));
        fail = false;
        Assert.NotNull(await robustConnection.Get(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheAuthenticationTokenIsSetOnce()
    {
        var seedKey = SeedKey.NewSignature();
        using var robustConnection = this.fixture.CreateRobustConnection((x, _) => RobustConnection.SetAuthenticationToken(x, seedKey));
        var connection = await robustConnection.Get(TestContext.Current.CancellationToken);
        Assert.NotNull(connection);
        Assert.True(connection.GetContext().AuthenticationTokenEquals(seedKey.GetSignaturePublicKey()));
        Assert.True(await RobustConnection.SetAuthenticationToken(connection, seedKey));
    }

    [Fact]
    public async Task TheTokenOfAnAuthorityIsSetOnce()
    {
        var authority = new Authority(new byte[32], AuthorityLifecycle.Application, 0);
        var credit = new Credit(default, [SeedKey.NewSignature().GetSignaturePublicKey()]);
        await Test((x, _) => NetsphereHelper.SetAuthenticationToken(x, authority), authority.GetSeedKey());
        await Test((x, _) => NetsphereHelper.SetAuthenticationToken(x, authority, credit), authority.GetSeedKey(credit));

        async Task Test(RobustConnection.AuthenticationDelegate setAuthenticationToken, SeedKey seedKey)
        {
            using var robustConnection = this.fixture.CreateRobustConnection(setAuthenticationToken);
            var connection = await robustConnection.Get(TestContext.Current.CancellationToken);
            Assert.NotNull(connection);
            Assert.True(connection.GetContext().AuthenticationTokenEquals(seedKey.GetSignaturePublicKey()));
            Assert.True(await setAuthenticationToken(connection, TestContext.Current.CancellationToken));
        }
    }
}
