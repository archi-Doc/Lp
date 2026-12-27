// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Unit;
using CrystalData;
using Lp;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Stats;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="Merger"/> and <see cref="RelayMerger"/>: their files, configuration, credits and names, and when a role is active.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class MergerTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;
    private readonly CrystalControl crystalControl;

    public MergerTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.crystalControl = fixture.ServiceProvider.GetRequiredService<CrystalControl>();
    }

    [Fact]
    public async Task EachRoleHasItsOwnFiles()
    {
        foreach (var merger in new[] { this.GetMerger(), this.GetRelayMerger(), })
        {
            Assert.Equal(T3csResult.Success, await merger.CreateCredit(new CreditIdentity(default, merger.PublicKey, [merger.PublicKey])));
        }

        await this.crystalControl.Store(cancellationToken: TestContext.Current.CancellationToken);

        var files = Directory.GetFiles(this.fixture.DataDirectory, "*", SearchOption.AllDirectories)
            .Select(x => Path.GetRelativePath(this.fixture.DataDirectory, x).Replace('\\', '/'))
            .ToArray();
        string[] expected = [
            "MergerConfiguration", "Merger/Credits", "Merger/EquityCredits", "Merger/Storage/",
            "RelayMergerConfiguration", "RelayMerger/Credits", "RelayMerger/EquityCredits", "RelayMerger/Storage/", "Relay/Status",
        ];

        foreach (var x in expected)
        {// History files have a suffix.
            Assert.Contains(files, file => file.StartsWith(x));
        }
    }

    [Fact]
    public async Task AConfiguredSingleCreditIsKept()
    {
        foreach (var merger in new[] { this.GetMerger(), this.GetRelayMerger(), })
        {
            var configuration = merger.Configuration!;
            configuration.MergerType = MergerConfiguration.Type.Single;
            configuration.SingleCredit = null;
            await ((IUnitPreparable)merger).PrepareAsync(this.fixture.Context, TestContext.Current.CancellationToken);
            Assert.Equal(Credit.Default, configuration.SingleCredit);

            var credit = new CreditIdentity(default, merger.PublicKey, [merger.PublicKey]).ToCredit()!;
            configuration.SingleCredit = credit;
            await ((IUnitPreparable)merger).PrepareAsync(this.fixture.Context, TestContext.Current.CancellationToken);
            Assert.Equal(credit, configuration.SingleCredit);

            configuration.MergerType = MergerConfiguration.Type.Multi;
        }
    }

    [Fact]
    public async Task ACreditIsVisibleOnlyWithItsIdentity()
    {// The reader does not wait for the lock of CreateCredit.
        var merger = this.GetMerger();
        for (var i = 1; i <= 1_000; i++)
        {
            var creditIdentity = new CreditIdentity(new Identifier((ulong)i), merger.PublicKey, [merger.PublicKey]);
            var credit = creditIdentity.ToCredit()!;
            var creation = Task.Run(() => merger.CreateCredit(creditIdentity));

            (Credit, CreditIdentity)? visible;
            bool completed;
            do
            {
                completed = creation.IsCompleted;
                visible = await merger.GetEquityCredit(credit) is { } x ? (x.Credit, x.CreditIdentity) : null;
            }
            while (visible is null && !completed);

            Assert.Equal((credit, creditIdentity), visible);
            Assert.Equal(T3csResult.Success, await creation);
            Assert.Equal(T3csResult.AlreadyExists, await merger.CreateCredit(creditIdentity));
        }
    }

    [Fact]
    public async Task ARoleIsActiveOnlyWhileTheNodeIsDirect()
    {
        const int Port = 50_000;
        var cancellationToken = TestContext.Current.CancellationToken;
        var netStats = this.fixture.ServiceProvider.GetRequiredService<NetStats>();
        var netBase = this.fixture.ServiceProvider.GetRequiredService<NetBase>();
        var incomingCircuit = this.fixture.ServiceProvider.GetRequiredService<NetTerminal>().IncomingCircuit;
        var merger = this.GetMerger();

        netBase.NetOptions.Port = Port;
        await netBase.PrepareAsync(this.fixture.Context, cancellationToken);
        netStats.SetOwnNetNodeForTest(new NetAddress(IPAddress.Loopback, Port), netBase.NodePublicKey);

        for (var i = 0; i < 2; i++)
        {// The role becomes active again after the node has recovered.
            Observe(NodeType.Direct, Port);
            await merger.UpdateState();
            Assert.True(merger.State.IsActive);

            Observe(NodeType.Cone, Port + 1);
            await merger.UpdateState();
            Assert.False(merger.State.IsActive);
        }

        void Observe(NodeType nodeType, int outboundPort)
        {
            netStats.OutboundPort.Clear();
            for (var i = 0; i < 10; i++)
            {
                netStats.OutboundPort.Add(outboundPort);
            }

            netStats.Update(incomingCircuit);
            Assert.Equal(nodeType, netStats.OwnNodeType);
        }
    }

    [Fact]
    public async Task OnlyAnEnabledRoleLogsItsTermination()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        IUnitExecutable[] disabled = [
            ActivatorUtilities.CreateInstance<Merger>(this.fixture.ServiceProvider),
            ActivatorUtilities.CreateInstance<RelayMerger>(this.fixture.ServiceProvider),
        ];

        foreach (var x in disabled)
        {
            await x.TerminateAsync(this.fixture.Context, cancellationToken);
        }

        Assert.DoesNotContain("Merger] Terminated", await this.fixture.ReadLog());

        await ((IUnitExecutable)this.GetMerger()).TerminateAsync(this.fixture.Context, cancellationToken);
        Assert.Contains(" Merger] Terminated", await this.fixture.ReadLog());
        await ((IUnitExecutable)this.GetRelayMerger()).TerminateAsync(this.fixture.Context, cancellationToken);
        Assert.Contains(" RelayMerger] Terminated", await this.fixture.ReadLog());
    }

    [Theory]
    [InlineData("", "_M")]
    [InlineData("Server", "Server_M")]
    [InlineData("LpTestNodeTok1", "LpTestNodeTok1_M")]
    [InlineData("LpTestNodeTok12", "LpTestNodeTok1_M")]
    public void OnlyANodeNameThatIsTooLongIsShortened(string nodeName, string expected)
        => Assert.Equal(expected, MergerBase.CreateDefaultName(nodeName, "_M"));

    private Merger GetMerger()
    {
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        if (!merger.Initialized)
        {
            merger.Initialize(this.crystalControl, SeedKey.NewSignature());
        }

        return merger;
    }

    private RelayMerger GetRelayMerger()
    {
        var relayMerger = this.fixture.ServiceProvider.GetRequiredService<RelayMerger>();
        if (!relayMerger.Initialized)
        {
            relayMerger.Initialize(this.crystalControl, SeedKey.NewSignature());
        }

        return relayMerger;
    }
}

/// <summary>
/// Tests the default names of <see cref="Merger"/>, <see cref="RelayMerger"/> and <see cref="Linker"/>: a long node name is shortened, so that the suffix of the role remains.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class MergerNameTest : IClassFixture<MergerNameTest.Fixture>
{
    private readonly Fixture fixture;

    public MergerNameTest(Fixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public void ALongNodeNameKeepsTheSuffixOfTheRole()
    {
        var crystalControl = this.fixture.ServiceProvider.GetRequiredService<CrystalControl>();
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        merger.Initialize(crystalControl, SeedKey.NewSignature());
        var relayMerger = this.fixture.ServiceProvider.GetRequiredService<RelayMerger>();
        relayMerger.Initialize(crystalControl, SeedKey.NewSignature());
        var linker = this.fixture.ServiceProvider.GetRequiredService<Linker>();
        linker.Initialize(crystalControl, SeedKey.NewSignature());

        Assert.Equal(["LpTestNodeToky_M", "LpTestNodeTok_RM", "LpTestNodeToky_L"], [merger.GetName(), relayMerger.GetName(), linker.GetName()]);
    }

    /// <summary>
    /// An <see cref="LpFixture"/> with a node name that is as long as the name of a role can be (<see cref="Alias.MaxAliasLength"/>), so there is no room for a suffix.
    /// </summary>
    public sealed class Fixture : LpFixture
    {
        public Fixture()
            : base(new() { NodeName = "LpTestNodeTokyo1", })
        {// As long as a name can be (Alias.MaxAliasLength).
        }
    }
}
