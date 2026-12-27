// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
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
/// Keeps the lengths of the received data in memory. Its state is static: a test has to clear <see cref="Lengths"/>, and to set <see cref="OnUpdateAgreement"/> and <see cref="OnPut"/>, which return the results of the agreement and of an upload.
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

/// <summary>
/// Tests <see cref="RemoteDataSubcommand"/>: the data and the network log are sent, a canceled upload is not an error, and only an omitted option is replaced by the environment.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class RemoteDataSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{
    private const string Data = "RemoteData.data";
    private const string Log = "RemoteData.txt";
    private const int DataLength = 1024 * 1024;

    private readonly LpNetworkFixture fixture;
    private readonly string networkLogPath;
    private readonly LocalAddressScope localAddresses = new();
    private readonly long retransmissionTimeout;

    public RemoteDataSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.retransmissionTimeout = fixture.Client.PacketTerminal.RetransmissionTimeoutMics;
        this.networkLogPath = fixture.ServiceProvider.GetRequiredService<FileLogOutput<NetsphereLoggerOptions>>().GetCurrentPath();
        Directory.CreateDirectory(Path.GetDirectoryName(this.networkLogPath)!); // The first log creates it, but there may be none yet.
        fixture.ServiceProvider.GetRequiredService<LpUnit>().NetUnit.Services.EnableNetService<IRemoteData>();
        fixture.ClientContext.ServiceProvider.GetRequiredService<NetBase>().AllowUnsafeConnection = true; // As in LpUnit. Otherwise, an address is not resolved.
        RemoteDataStub.Lengths.Clear();
        RemoteDataStub.OnPut = _ => NetResult.Success;
        RemoteDataStub.OnUpdateAgreement = () => NetResult.Success;
    }

    public void Dispose()
    {
        this.localAddresses.Dispose();
        this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = this.retransmissionTimeout;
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
    [InlineData("typo", null)]
    [InlineData("127.0.0.1:0(key)", null)] // It can be parsed, but its text form is not valid.
    [InlineData(null, "typo")]
    public async Task AnInvalidOptionIsNotReplacedByTheEnvironment(string? node, string? remotePrivateKey)
    {// Otherwise, the data is sent to another node, or with another key.
        var serverNode = this.fixture.ServerNode.ToString();
        var seedKey = SeedKey.NewSignature().UnsafeToString();
        using var environment = new RemoteEnvironmentScope(serverNode, seedKey);
        File.WriteAllText(this.networkLogPath, "Previous");
        node = node?.Replace("(key)", this.fixture.ServerNode.PublicKey.ToString());

        var error = node is null ? HashedString.Get(Hashed.Error.InvalidPrivateKey) : HashedString.Get(Hashed.Error.Connect, node);
        var log = await this.Execute(TestContext.Current.CancellationToken, node ?? serverNode, remotePrivateKey ?? seedKey);
        Assert.Empty(RemoteDataStub.Lengths);
        Assert.EndsWith($"[ERR {nameof(RemoteDataSubcommand)}] {error}", log);
        Assert.True(File.Exists(this.networkLogPath)); // The command did nothing.
    }

    [Fact]
    public async Task AnOmittedOptionIsReplacedByTheEnvironment()
    {
        using var environment = new RemoteEnvironmentScope(this.fixture.ServerNode.ToString(), SeedKey.NewSignature().UnsafeToString());
        Assert.DoesNotContain("[ERR", await this.Execute(TestContext.Current.CancellationToken, string.Empty, string.Empty));
        Assert.Equal(DataLength, RemoteDataStub.Lengths[Data]);
    }

    [Fact]
    public async Task TheNodeOfAnAddressIsRequested()
    {
        using var environment = new RemoteEnvironmentScope("typo", null);
        Assert.DoesNotContain("[ERR", await this.Execute(TestContext.Current.CancellationToken, this.fixture.ServerNode.Address.ToString()));
        Assert.Equal(DataLength, RemoteDataStub.Lengths[Data]);
    }

    [Theory]
    [InlineData(true, false)] // The failure is not reported after the cancellation.
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ACommandThatIsCanceledWhileItConnectsDoesNotStartTheUpload(bool cut, bool onlyAddress)
    {// The command requests the public key first if the option is only an address.
        this.fixture.Client.PacketTerminal.RetransmissionTimeoutMics = cut ? Mics.FromMilliseconds(10) : this.retransmissionTimeout;
        using var source = new CancellationTokenSource();
        using var proxy = new UdpProxy(this.fixture.ServerNode.Address.Port); // Its own address, so the command cannot reuse a connection.
        proxy.OnForward = () =>
        {
            source.Cancel();
            if (cut)
            {
                proxy.Cut();
            }
        };

        var address = new NetAddress(IPAddress.Loopback, (ushort)proxy.Port);
        var log = await this.Execute(source.Token, onlyAddress ? address.ToString() : new NetNode(address, this.fixture.ServerNode.PublicKey).ToString());
        Assert.True(source.IsCancellationRequested);
        Assert.EndsWith($"[INF {nameof(RemoteDataSubcommand)}] RemoteData", log); // The first message is the only one.
        Assert.Empty(RemoteDataStub.Lengths);
    }

    [Theory]
    [InlineData(Data)]
    [InlineData(Log)]
    public async Task ACanceledUploadIsNotAnError(string name)
    {
        using var source = new CancellationTokenSource();
        RemoteDataStub.OnPut = x =>
        {
            var result = this.CreateNetworkLog(x); // First, because the test deletes the log as soon as the canceled command returns.
            if (x == name)
            {// The server has not responded yet, so the command is still waiting.
                source.Cancel();
            }

            return result;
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

    private Task<string> Execute(CancellationToken cancellationToken, string? node = null, string? remotePrivateKey = null)
    {// Returns the log of the command.
        var command = ActivatorUtilities.CreateInstance<RemoteDataSubcommand>(this.fixture.ServiceProvider, this.fixture.Client);
        var options = new RemoteDataOptions() { Node = node ?? this.fixture.ServerNode.ToString(), RemotePrivateKey = remotePrivateKey ?? SeedKey.NewSignature().UnsafeToString(), };
        return this.fixture.ReadLog(() => command.Execute(options, [], cancellationToken).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
    }
}
