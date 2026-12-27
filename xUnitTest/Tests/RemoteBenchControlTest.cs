// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.NetServices;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class RemoteBenchControlTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;
    private readonly RemoteBenchControl control;

    public RemoteBenchControlTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.control = fixture.ServiceProvider.GetRequiredService<RemoteBenchControl>();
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
        using var source = new CancellationTokenSource();
        var task = this.control.Start(new(), source.Token);
        Assert.NotNull(task);
        source.Cancel();
        await task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    private async Task<ClientConnection> Register()
    {
        var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        var token = new CertificateToken<ConnectionAgreement>(connection.Agreement with { EnableBidirectionalConnection = true, });
        connection.SignWithSalt(token, SeedKey.NewSignature());
        var serverConnection = connection.PrepareBidirectionalConnection();
        serverConnection.GetContext().EnableNetService<IRemoteBenchRunner>();
        Assert.Equal(NetResult.Success, await connection.GetService<IRemoteBenchHost>().ConnectBidirectionally(token));
        return connection;
    }
}

[NetObject]
public class TestBenchRunner : IRemoteBenchRunner
{// The third runner fails to start.
    private static int startCount;

    public static int StartCount => startCount;

    async Task<NetResult> IRemoteBenchRunner.Start(int total, int concurrent, string? remoteNode, string? remotePrivateKey)
    {
        if (Interlocked.Increment(ref startCount) == 3)
        {
            return NetResult.Refused;
        }

        var connection = TransmissionContext.Current.ServerConnection.PrepareBidirectionalConnection();
        _ = connection.GetService<IRemoteBenchHost>().Report(new() { SuccessCount = total, FailureCount = concurrent, });
        return NetResult.Success;
    }
}
