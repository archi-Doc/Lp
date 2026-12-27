// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Net.Sockets;
using Lp;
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

    private async Task<string> Execute<TCommand>(Func<TCommand, Task> execute, params object[] parameters)
    {// Returns the log of the command.
        var length = (await this.fixture.ReadLog()).Length;
        await execute(ActivatorUtilities.CreateInstance<TCommand>(this.fixture.ServiceProvider, parameters));
        return (await this.fixture.ReadLog())[length..];
    }
}
