// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Threading;
using Lp;
using Lp.Services;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="RemoteSubcommand"/> and <see cref="RestartRemoteContainerSubcommand"/> without a network: a failed connection is an error, and an unknown key name is not replaced by the key of the environment.
/// </summary>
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

    [Theory]
    [InlineData("remote -Node typo -Code {1}", "Could not parse: typo")]
    [InlineData("remote -Node {0} -Code unknown", null)] // The missing key is only shown on the console.
    [InlineData("restart-remote-container -RunnerNode typo -RemotePrivault {1}", nameof(Hashed.Error.Connect))]
    [InlineData("restart-remote-container -RunnerNode {0}", nameof(Hashed.Error.InvalidPrivateKey))]
    public async Task AnInvalidNodeOrKeyEndsTheCommandBeforeItConnects(string command, string? expected)
    {
        var previous = Environment.GetEnvironmentVariable(NetConstants.RemoteSecretKeyName);
        Environment.SetEnvironmentVariable(NetConstants.RemoteSecretKeyName, null);
        try
        {
            var log = await this.fixture.ReadLog(() => this.Execute(string.Format(command, Node, SeedKey.NewSignature().UnsafeToString())));
            Assert.DoesNotContain(HashedString.Get(Hashed.Error.Connect, Node.ToString()), log);
            expected = expected switch
            {
                nameof(Hashed.Error.Connect) => HashedString.Get(Hashed.Error.Connect, "typo"),
                nameof(Hashed.Error.InvalidPrivateKey) => HashedString.Get(Hashed.Error.InvalidPrivateKey),
                _ => expected,
            };

            if (expected is null)
            {
                Assert.Empty(log);
            }
            else
            {
                Assert.EndsWith(expected, log);
                Assert.Contains("[ERR", log);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(NetConstants.RemoteSecretKeyName, previous);
        }
    }

    [Fact]
    public async Task AnUnknownNameIsNotReplacedByTheKeyOfTheEnvironment()
    {
        var previous = Environment.GetEnvironmentVariable(NetConstants.RemoteSecretKeyName);
        Environment.SetEnvironmentVariable(NetConstants.RemoteSecretKeyName, SeedKey.NewSignature().UnsafeToString());
        try
        {
            var node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_001), Alternative.PublicKey);
            var error = HashedString.Get(Hashed.Error.Connect, node.ToString());

            await this.Execute($"restart-remote-container -RunnerNode {node} -RemotePrivault unknown-key");
            Assert.DoesNotContain(error, await this.fixture.ReadLog());

            await this.Execute($"restart-remote-container -RunnerNode {node}"); // The key of the environment
            Assert.Contains(error, await this.fixture.ReadLog());
        }
        finally
        {
            Environment.SetEnvironmentVariable(NetConstants.RemoteSecretKeyName, previous);
        }
    }

    [Fact]
    public async Task TheKeyOfTheVaultIsUsed()
    {
        var node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_002), Alternative.PublicKey);
        this.fixture.ServiceProvider.GetRequiredService<VaultControl>().Root.AddObject("remote-key", SeedKey.NewSignature());

        var log = await this.fixture.ReadLog(() => this.Execute($"restart-remote-container -RunnerNode {node} -RemotePrivault remote-key"));
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.InvalidPrivateKey), log);
        Assert.Contains(HashedString.Get(Hashed.Error.Connect, node.ToString()), log);
    }

    private async Task Execute(string command)
    {
        using var group = new ExecutionGroup(this.fixture.Context.ExecutionRoot);
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand(command, group.CancellationToken);
    }
}
