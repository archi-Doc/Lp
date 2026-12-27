// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using Lp;
using Lp.Net;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public sealed class NetSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{// The commands that send a request to another node
    private readonly LpNetworkFixture fixture;
    private readonly UdpClient silentSocket = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly NetNode silentNode; // Never answers.
    private readonly bool skipValidation = NetAddress.SkipValidation;

    public NetSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.silentNode = new(new NetAddress(IPAddress.Loopback, (ushort)((IPEndPoint)this.silentSocket.Client.LocalEndPoint!).Port), Alternative.PublicKey);
        NetAddress.SkipValidation = true; // The commands accept only public addresses, but the nodes use the loopback address.
    }

    public void Dispose()
    {
        NetAddress.SkipValidation = this.skipValidation;
        this.silentSocket.Dispose();
    }

    [Fact]
    public async Task PunchDoesNotIgnoreAnInvalidRelay()
    {
        var log = await this.Execute<PunchSubcommand>(x => x.Execute(new() { DestinationNode = this.silentNode.ToString(), RelayNode = "typo", }, [], TestContext.Current.CancellationToken));
        Assert.Contains("Could not parse: typo", log);
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.NoOwnAddress), log); // Ends before it needs its own address.
    }

    [Fact]
    public async Task AFailedRequestForTheNodeInformationIsReported()
    {
        var ui = new ScriptedUserInterfaceService();
        var log = await this.GetNodeInformation(this.silentNode, ui);
        Assert.Contains($"[ERR GetNodeInformationSubcommand] {HashedString.Get(Hashed.Error.Connect, this.silentNode.ToString())}", log);

        var node = new NetNode(new NetAddress(IPAddress.Loopback, (ushort)this.fixture.Client.Port), this.fixture.Client.NodePublicKey);
        var services = this.fixture.ClientContext.ServiceProvider.GetRequiredService<NetUnit>().Services;
        Assert.True(services.DisableService<IBasalService>());
        try
        {// The connection succeeds, but the request does not.
            log = await this.GetNodeInformation(node, ui);
        }
        finally
        {
            services.EnableNetService<IBasalService>();
        }

        Assert.Contains($"[ERR GetNodeInformationSubcommand] {HashedString.Get(Hashed.Error.Connect, node.ToString())}", log);
        Assert.Empty(ui.Lines);
    }

    private Task<string> GetNodeInformation(NetNode node, ScriptedUserInterfaceService ui)
        => this.Execute<GetNodeInformationSubcommand>(x => x.Execute([node.ToString()], TestContext.Current.CancellationToken), ui);

    private async Task<string> Execute<TCommand>(Func<TCommand, Task> execute, params object[] parameters)
    {// Returns the log of the command.
        var length = (await this.fixture.ReadLog()).Length;
        await execute(ActivatorUtilities.CreateInstance<TCommand>(this.fixture.ServiceProvider, parameters));
        return (await this.fixture.ReadLog())[length..];
    }
}
