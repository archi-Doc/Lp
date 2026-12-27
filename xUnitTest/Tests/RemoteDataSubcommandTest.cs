// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using Arc.Unit;
using Lp;
using Lp.Logging;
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
/// Keeps the lengths of the received data in memory.
/// </summary>
[NetObject]
public class RemoteDataStub : IRemoteData
{
    public static ConcurrentDictionary<string, long> Lengths { get; } = new();

    public static Func<string, NetResult> OnPut { get; set; } = default!;

    public static Func<NetResult> OnUpdateAgreement { get; set; } = default!;

    async Task<NetResult> INetServiceWithUpdateAgreement.UpdateAgreement(CertificateToken<ConnectionAgreement> token)
    {
        TransmissionContext.Current.ServerConnection.Agreement.AcceptAll(token.Target);
        return OnUpdateAgreement();
    }

    async Task<ReceiveStream?> IRemoteData.Get(string identifier) => default;

    async Task<SendStreamAndReceive<NetResult>?> IRemoteData.Put(string identifier, long maxLength)
    {
        var receiveStream = TransmissionContext.Current.GetReceiveStream<NetResult>();
        using var memoryStream = new MemoryStream();
        await NetHelper.ReceiveStreamToStream(receiveStream, memoryStream);
        Lengths[identifier] = memoryStream.Length;
        receiveStream.SendAndDispose(OnPut(identifier));
        return default;
    }
}

[Collection(LpFixtureCollection.Name)]
public sealed class RemoteDataSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{
    private const string Data = "RemoteData.data";
    private const string Log = "RemoteData.txt";
    private const int DataLength = 1024 * 1024;

    private readonly LpNetworkFixture fixture;
    private readonly string networkLogPath;
    private readonly LocalAddressScope localAddresses = new();

    public RemoteDataSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.networkLogPath = fixture.ServiceProvider.GetRequiredService<FileLogOutput<NetsphereLoggerOptions>>().GetCurrentPath();
        fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IRemoteData>();
        RemoteDataStub.Lengths.Clear();
        RemoteDataStub.OnPut = _ => NetResult.Success;
        RemoteDataStub.OnUpdateAgreement = () => NetResult.Success;
    }

    public void Dispose()
    {
        this.localAddresses.Dispose();
        File.Delete(this.networkLogPath);
    }

    [Fact]
    public async Task WithoutANetworkLogOnlyTheDataIsSent()
    {// The network log is usually disabled.
        var log = await this.Execute(TestContext.Current.CancellationToken);
        Assert.Equal(DataLength, RemoteDataStub.Lengths[Data]);
        Assert.False(RemoteDataStub.Lengths.ContainsKey(Log));
        Assert.EndsWith($"[WRN {nameof(RemoteDataSubcommand)}] {HashedString.Get(Hashed.Error.NoNetworkLog)}", log);
    }

    [Fact]
    public async Task TheNetworkLogIsSent()
    {
        RemoteDataStub.OnPut = this.CreateNetworkLog;
        Assert.DoesNotContain("[WRN", await this.Execute(TestContext.Current.CancellationToken));
        Assert.Equal(4, RemoteDataStub.Lengths[Log]);
    }

    [Theory]
    [InlineData(Data)]
    [InlineData(Log)]
    public async Task ACanceledUploadIsNotAnError(string name)
    {
        using var source = new CancellationTokenSource();
        RemoteDataStub.OnPut = x =>
        {
            if (x == name)
            {// The server has not responded yet, so the command is still waiting.
                source.Cancel();
            }

            return this.CreateNetworkLog(x);
        };

        var log = await this.Execute(source.Token);
        Assert.DoesNotContain("[ERR", log);
        Assert.DoesNotContain("[WRN", log);
        Assert.Equal(name == Log, RemoteDataStub.Lengths.ContainsKey(Log));
    }

    [Fact]
    public async Task ANodeThatRejectsTheConnectionIsAnError()
    {
        RemoteDataStub.OnUpdateAgreement = () => NetResult.NotAuthenticated;
        var log = await this.Execute(TestContext.Current.CancellationToken);
        Assert.EndsWith($"[ERR {nameof(RemoteDataSubcommand)}] {HashedString.Get(Hashed.Error.Connect, this.fixture.ServerNode.ToString())}", log);
        Assert.Empty(RemoteDataStub.Lengths);
    }

    [Fact]
    public async Task ARejectedUploadIsAnError()
    {
        RemoteDataStub.OnPut = _ => NetResult.InvalidOperation;
        Assert.Contains($"[ERR {nameof(RemoteDataSubcommand)}] Put(", await this.Execute(TestContext.Current.CancellationToken));
    }

    private NetResult CreateNetworkLog(string name)
    {
        if (name == Data)
        {// The command deletes the previous logs first.
            File.WriteAllText(this.networkLogPath, "Test");
        }

        return NetResult.Success;
    }

    private Task<string> Execute(CancellationToken cancellationToken)
    {// Returns the log of the command.
        var command = ActivatorUtilities.CreateInstance<RemoteDataSubcommand>(this.fixture.ServiceProvider, this.fixture.Client);
        var options = new RemoteDataOptions() { Node = this.fixture.ServerNode.ToString(), RemotePrivateKey = SeedKey.NewSignature().UnsafeToString(), };
        return this.fixture.ReadLog(() => command.Execute(options, [], cancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
    }
}
