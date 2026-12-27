// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Threading;
using Lp;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class RemoteCommandFailureTest : IClassFixture<LpFixture>
{// The network is inactive, so every connection fails at once.
    private static readonly NetNode Node = new(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_000), Alternative.PublicKey);

    private readonly LpFixture fixture;

    public RemoteCommandFailureTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Theory]
    [InlineData("remote -Node {0} -Code {1}", nameof(RemoteSubcommand))]
    [InlineData("restart-remote-container -RunnerNode {0} -RemotePrivault {1}", nameof(RestartRemoteContainerSubcommand))]
    public async Task AFailedConnectionIsAnError(string command, string source)
    {
        await this.Execute(string.Format(command, Node, SeedKey.NewSignature().UnsafeToString()));
        Assert.Contains($"[ERR {source}] {HashedString.Get(Hashed.Error.Connect, Node.ToString())}", await this.fixture.ReadLog());
    }

    private async Task Execute(string command)
    {
        using var group = new ExecutionGroup(this.fixture.Context.ExecutionRoot);
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand(command, group.CancellationToken);
    }
}
