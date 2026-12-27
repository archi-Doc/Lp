// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using Arc.Crypto;
using Arc.Unit;
using Lp;
using Lp.Logging;
using Lp.NetServices;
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
/// Tests <see cref="RemoteBenchControl"/>: the records of the runners are aggregated, also if a runner fails, is disconnected or reports too late, and the log is only sent to the specified node.<br/>
/// It also tests <see cref="IRemoteBenchHost"/>: a runner and a higher limit need a token of the connection, and the received data is returned or hashed.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class RemoteBenchControlTest : IClassFixture<LpNetworkFixture>
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly LpNetworkFixture fixture;
    private readonly RemoteBenchControl control;
    private readonly NetNode clientNode; // Receives the uploads.
    private int position; // The log of the test starts here.

    public RemoteBenchControlTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.control = fixture.ServiceProvider.GetRequiredService<RemoteBenchControl>();
        this.control.CheckInterval = TimeSpan.FromMilliseconds(10);
        this.clientNode = new(new NetAddress(IPAddress.Loopback, (ushort)fixture.Client.Port), fixture.Client.NodePublicKey);
    }

    [Fact]
    public async Task TheRecordsOfTheRunnersAreAggregated()
    {// A runner that cannot start is not waited for.
        using var connection1 = await this.Register();
        using var connection2 = await this.Register();
        using var connection3 = await this.Register();

        var task = this.control.Start(new() { Total = 100, Concurrent = 7, }, TestContext.Current.CancellationToken);
        Assert.NotNull(task);
        await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

        Assert.Equal(3, TestBenchRunner.StartCount);
        var log = await this.fixture.ReadLog();
        Assert.Contains("2 Records:", log);
        Assert.Contains("Success/Failure 200/14", log);
        Assert.Contains("Unregistered:", log);
    }

    [Fact]
    public async Task ACanceledAggregationEnds()
    {
        using var connection = await this.Register();
        using var source = new CancellationTokenSource();
        var task = this.control.Start(new() { Total = TestBenchRunner.NoReport, }, source.Token);
        Assert.NotNull(task);
        source.Cancel();
        await task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken); // Otherwise, it waits one minute for the record.
    }

    [Fact]
    public async Task ABenchmarkThatIsCanceledDuringTheTimeCorrectionIsNotStarted()
    {
        using var connection = await this.Register();
        var command = ActivatorUtilities.CreateInstance<RemoteBenchSubcommand>(this.fixture.ServiceProvider);
        var options = new RemoteBenchOptions() { Total = TestBenchRunner.NoReport, };
        Assert.Empty(await this.fixture.ReadLog(() => command.Execute(options, [], new(true))));
        await this.Run(options, () => this.WaitForLog("Start: ")); // The runner is still registered.
    }

    [Fact]
    public async Task AClosedConnectionIsNotStarted()
    {
        this.fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IConnectionTestService>();
        using (var connection = await this.Register())
        {
            Assert.Equal(NetResult.Closed, await connection.GetService<IConnectionTestService>().Close());
        }

        using var connection2 = await this.Register();
        var log = await this.Run(new() { Total = TestBenchRunner.NoReport, }, () => this.WaitForLog("Start: "));
        Assert.DoesNotContain("Unregistered:", log);
    }

    [Fact]
    public async Task ARecordOfACanceledRunIsIgnored()
    {
        var options = new RemoteBenchOptions() { Total = TestBenchRunner.NoReport, };
        using var connection1 = await this.Register();
        await this.Run(options, () => this.WaitForLog("Start: "));

        using var connection2 = await this.Register();
        var log = await this.Run(options, async () =>
        {
            await this.WaitForLog("Start: ");
            await connection1.GetService<IRemoteBenchHost>().Report(new() { SuccessCount = 1, });
            await connection2.GetService<IRemoteBenchHost>().Report(new() { SuccessCount = 2, });
            await this.WaitForLog("Success/Failure");
        });

        Assert.Contains("1 Records:", log);
        Assert.Contains("Success/Failure 2/0", log);
    }

    [Fact]
    public async Task ARunWithoutARunnerEnds()
    {
        var log = await this.Run(new(), () => this.WaitForLog("No record"));
        Assert.DoesNotContain("Records:", log);
    }

    [Fact]
    public async Task ARejectedStartChangesNothing()
    {
        using var connection1 = await this.Register();
        ClientConnection? connection2 = default;
        var options = new RemoteBenchOptions() { Total = TestBenchRunner.NoReport, };
        var log = await this.Run(options, async () =>
        {
            await this.WaitForLog("Start: ");
            connection2 = await this.Register();
            Assert.Null(this.control.Start(options, TestContext.Current.CancellationToken));
            await connection1.GetService<IRemoteBenchHost>().Report(new() { SuccessCount = 1, });
            await this.WaitForLog("ecord"); // Record or records
        });

        Assert.Contains("1 Records:", log);
        using (connection2)
        {
            await this.Run(options, () => this.WaitForLog("Start: ")); // The second runner is still registered.
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMissingNetworkLogIsReportedOnlyIfTheUploadIsRequested(bool requested)
    {// The network log is usually disabled.
        var options = new RemoteBenchOptions() { Node = requested ? this.fixture.ServerNode.ToString() : string.Empty, };
        var log = await this.fixture.ReadLog(() => this.control.Start(options, TestContext.Current.CancellationToken)!.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Equal(requested, log.Contains($"[WRN {nameof(RemoteBenchControl)}] {HashedString.Get(Hashed.Error.NoNetworkLog)}"));
        Assert.DoesNotContain("[ERR", log);
    }

    [Fact]
    public async Task AFailedUploadIsReported()
    {
        using var connection = await this.Register();
        var path = this.fixture.ServiceProvider.GetRequiredService<FileLogOutput<NetsphereLoggerOptions>>().GetCurrentPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "Previous");
        try
        {
            var error = $"[ERR {nameof(RemoteBenchControl)}] {HashedString.Get(Hashed.Error.Save, "RemoteBench.Server.txt", string.Empty)}";
            await this.Run(new() { Total = TestBenchRunner.NoReport, Node = this.fixture.ServerNode.ToString(), }, async () =>
            {// The key is missing.
                await Polling.WaitFor(() => !File.Exists(path)); // The previous log is deleted at the start.
                File.WriteAllText(path, "Test");
                await connection.GetService<IRemoteBenchHost>().Report(new());
                await this.WaitForLog(error);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("typo", null)]
    [InlineData(null, "typo")]
    public async Task AnInvalidUploadOptionIsNotReplacedByTheEnvironment(string? node, string? remotePrivateKey)
    {// Neither here nor by the runners, which also get the options.
        var clientNode = this.clientNode.ToString();
        var seedKey = SeedKey.NewSignature().UnsafeToString();
        using var environment = new RemoteEnvironmentScope(clientNode, seedKey);
        using var connection = await this.Register();

        var error = node is null ? HashedString.Get(Hashed.Error.InvalidPrivateKey) : HashedString.Get(Hashed.Error.Connect, node);
        var log = await this.RunAndUpload(connection, new() { Node = node ?? clientNode, RemotePrivateKey = remotePrivateKey ?? seedKey, });
        Assert.Empty(RemoteDataStub.Lengths);
        Assert.EndsWith($"[ERR {nameof(RemoteBenchControl)}] {error}", log);
        Assert.DoesNotContain("Start: ", log);

        await this.Run(new() { Total = TestBenchRunner.NoReport, }, () => this.WaitForLog("Start: ")); // The runner is still registered.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheLogIsUploadedToTheResolvedNode(bool onlyAddress)
    {
        using var environment = new RemoteEnvironmentScope("typo", null);
        using var connection1 = await this.Register();
        using var connection2 = await this.Register();
        TestBenchRunner.RemoteNodes.Clear();

        var node = this.clientNode;
        var log = await this.RunAndUpload(connection1, new() { Node = onlyAddress ? node.Address.ToString() : node.ToString(), RemotePrivateKey = SeedKey.NewSignature().UnsafeToString(), }, connection2);
        Assert.DoesNotContain("[ERR", log);
        Assert.Equal(("RemoteBench.Server.txt", 4), Assert.Single(RemoteDataStub.Lengths.Select(x => (x.Key, x.Value))));
        await Polling.WaitFor(() => TestBenchRunner.RemoteNodes.Contains(node.ToString())); // The second runner uploads its log to the same node.
    }

    [Fact]
    public async Task ARunnerNeedsATokenOfItsConnection()
    {
        using var connection1 = await this.Connect();
        using var connection2 = await this.Connect();
        var log = await this.fixture.ReadLog(async () =>
        {
            var service = connection1.GetService<IRemoteBenchHost>();
            Assert.Equal(NetResult.NotAuthenticated, await service.ConnectBidirectionally(default));
            Assert.Equal(NetResult.NotAuthenticated, await service.ConnectBidirectionally(this.CreateToken(connection2, connection2.Agreement)));
        });

        Assert.DoesNotContain("Registered(", log);
    }

    [Fact]
    public async Task ALimitIsRaisedOnlyWithATokenOfTheConnection()
    {
        using var connection1 = await this.Connect();
        using var connection2 = await this.Connect();
        var service = connection1.GetService<IRemoteBenchHost>();
        var length = connection1.Agreement.MaxStreamLength + 1;
        var agreement = connection1.Agreement with { MaxStreamLength = length, };
        Assert.Equal(NetResult.NotAuthenticated, await service.UpdateAgreement(this.CreateToken(connection2, agreement)));
        Assert.Null(await service.GetHash(length));
        Assert.Equal(NetResult.Success, await service.UpdateAgreement(this.CreateToken(connection1, agreement)));
        Assert.NotNull(await service.GetHash(length));
    }

    [Fact]
    public async Task TheReceivedDataIsReturnedOrHashed()
    {
        var data = RandomNumberGenerator.GetBytes(250_000); // The agent reads a stream in several parts.
        using var connection = await this.Connect();
        var service = connection.GetService<IRemoteBenchHost>();
        Assert.Equal(data, await service.Pingpong(data));
        Assert.Equal(FarmHash.Hash64(data), await service.GetHash(data));

        var stream = await service.GetHash(data.Length);
        Assert.NotNull(stream);
        Assert.Equal(NetResult.Success, await stream.Send(data, TestContext.Current.CancellationToken));
        var result = await stream.CompleteSendAndReceive(TestContext.Current.CancellationToken);
        Assert.Equal((NetResult.Success, XxHash3.Hash64(data)), (result.Result, result.Value));
    }

    private async Task<string> Run(RemoteBenchOptions options, Func<Task> action)
    {// Starts the runners, cancels the aggregation after the action, and returns the log.
        this.position = (await this.fixture.ReadLog()).Length;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var task = this.control.Start(options, source.Token);
        Assert.NotNull(task);
        try
        {
            await action();
        }
        finally
        {
            source.Cancel();
            await task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        }

        return await this.ReadLog();
    }

    private async Task<string> RunAndUpload(ClientConnection connection, RemoteBenchOptions options, ClientConnection? connection2 = null)
    {// Runs until the end, with a network log of four bytes, and returns the log. The client receives the upload.
        this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetBase>().AllowUnsafeConnection = true; // The client reveals its public key.
        this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IRemoteData>();
        RemoteDataStub.Lengths.Clear();
        RemoteDataStub.OnPut = _ => NetResult.Success;
        RemoteDataStub.OnUpdateAgreement = () => NetResult.Success;

        var path = this.fixture.ServiceProvider.GetRequiredService<FileLogOutput<NetsphereLoggerOptions>>().GetCurrentPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "Previous");
        try
        {
            return await this.fixture.ReadLog(async () =>
            {
                var task = this.control.Start(options with { Total = TestBenchRunner.NoReport, }, TestContext.Current.CancellationToken);
                Assert.NotNull(task);
                await Polling.WaitFor(() => task.IsCompleted || !File.Exists(path)); // The previous log is deleted at the start.
                if (!task.IsCompleted)
                {
                    File.WriteAllText(path, "Test");
                    await connection.GetService<IRemoteBenchHost>().Report(new());
                    if (connection2 is not null)
                    {
                        await connection2.GetService<IRemoteBenchHost>().Report(new());
                    }
                }

                await task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    private async Task<string> ReadLog()
        => (await this.fixture.ReadLog())[this.position..];

    private Task WaitForLog(string text)
        => Polling.WaitFor(async () => (await this.ReadLog()).Contains(text));

    private async Task<ClientConnection> Register()
    {
        var connection = await this.Connect();
        var token = this.CreateToken(connection, connection.Agreement with { EnableBidirectionalConnection = true, });
        var serverConnection = connection.PrepareBidirectionalConnection();
        serverConnection.GetContext().EnableNetService<IRemoteBenchRunner>();
        Assert.Equal(NetResult.Success, await connection.GetService<IRemoteBenchHost>().ConnectBidirectionally(token));
        return connection;
    }

    private async Task<ClientConnection> Connect()
    {
        var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        return connection;
    }

    private CertificateToken<ConnectionAgreement> CreateToken(ClientConnection connection, ConnectionAgreement agreement)
    {
        var token = new CertificateToken<ConnectionAgreement>(agreement);
        connection.SignWithSalt(token, this.fixture.RemoteSeedKey);
        return token;
    }
}

/// <summary>
/// Reports the specified numbers as its record instead of running a benchmark, or nothing if the total is <see cref="NoReport"/>.<br/>
/// Of the starts that would report a record, the third one in the process is refused.
/// </summary>
[NetObject]
public class TestBenchRunner : IRemoteBenchRunner
{// The third runner fails to start.
    public const int NoReport = 0;

    private static int startCount;

    public static int StartCount => startCount;

    public static ConcurrentBag<string?> RemoteNodes { get; } = new();

    async Task<NetResult> IRemoteBenchRunner.Start(int total, int concurrent, string? remoteNode, string? remotePrivateKey)
    {
        RemoteNodes.Add(remoteNode);
        if (total == NoReport)
        {
            return NetResult.Success;
        }

        if (Interlocked.Increment(ref startCount) == 3)
        {
            return NetResult.Refused;
        }

        var connection = TransmissionContext.Current.ServerConnection.PrepareBidirectionalConnection();
        _ = connection.GetService<IRemoteBenchHost>().Report(new() { SuccessCount = total, FailureCount = concurrent, });
        return NetResult.Success;
    }
}
