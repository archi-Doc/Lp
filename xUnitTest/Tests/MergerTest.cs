// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Runtime.CompilerServices;
using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Logging;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Stats;
using Tinyhand;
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
    public async Task OnlyOneCallerCreatesACredit()
    {// The other caller gets the credit even if it did not exist when it looked for it. Among many credits, this happens often.
        var merger = this.GetMerger();
        var identities = Enumerable.Range(1, 3_000).Select(x => new CreditIdentity(new Identifier((ulong)x), merger.PublicKey, [merger.PublicKey])).ToArray();
        using var barrier = new Barrier(2);
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            barrier.SignalAndWait(TestContext.Current.CancellationToken);
            var list = new List<(FullCredit? FullCredit, bool Created)>();
            foreach (var x in identities)
            {
                list.Add(await merger.GetOrCreateCredit(x));
            }

            return list;
        })));

        for (var i = 0; i < identities.Length; i++)
        {
            Assert.Equal(identities[i].ToCredit(), results[0][i].FullCredit?.Credit);
            Assert.Same(results[0][i].FullCredit, results[1][i].FullCredit);
            Assert.NotEqual(results[0][i].Created, results[1][i].Created);
        }

        Assert.Equal((null, false), await merger.GetOrCreateCredit(new CreditIdentity(default, merger.PublicKey, [])));
    }

    [Fact]
    public async Task AMergerCreatesOnlyItsOwnCredits()
    {
        var merger = this.GetMerger();
        var other = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.Equal(T3csResult.InvalidData, await merger.CreateCredit(new CreditIdentity(default, other, [])));
        Assert.Equal(T3csResult.InvalidData, await merger.CreateCredit(new CreditIdentity(default, default, [merger.PublicKey])));

        foreach (var mergers in new SignaturePublicKey[][] { [other], [merger.PublicKey, other], [other, merger.PublicKey], })
        {
            var creditIdentity = new CreditIdentity(default, other, mergers);
            Assert.Equal(T3csResult.NotSupported, await merger.CreateCredit(creditIdentity));
            Assert.Null(await merger.GetEquityCredit(creditIdentity.ToCredit()!));
        }
    }

    [Fact]
    public async Task ADisabledRoleHasNeitherCreditsNorAState()
    {// LpDogmaMachine and LpControlMachine also use the roles that are not enabled.
        var merger = ActivatorUtilities.CreateInstance<Merger>(this.fixture.ServiceProvider);
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var creditIdentity = new CreditIdentity(default, publicKey, [publicKey]);
        var credit = creditIdentity.ToCredit()!;
        Assert.Equal((null, false), await merger.GetOrCreateCredit(creditIdentity));
        Assert.Equal(T3csResult.UnknownError, await merger.CreateCredit(creditIdentity));
        Assert.Null(merger.GetCredit(credit));
        Assert.Null(await merger.GetEquityCredit(credit));

        foreach (var x in new MergerBase[] { merger, ActivatorUtilities.CreateInstance<RelayMerger>(this.fixture.ServiceProvider), ActivatorUtilities.CreateInstance<Linker>(this.fixture.ServiceProvider), })
        {// An error of the node would be reported for each role.
            GetModestLogger(x).SetSuppressionTime(default);
            Assert.Empty(await this.fixture.ReadLog(x.UpdateState));
            Assert.False(x.GetState().IsActive);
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
        MergerBase[] roles = [this.GetMerger(), this.GetRelayMerger(), this.GetLinker()];
        Array.ForEach(roles, x => GetModestLogger(x).SetSuppressionTime(default)); // Otherwise, a role does not log an error in its first seconds.

        Assert.Null(netStats.OwnNetNode); // The own address is not known at the start.
        await AssertInactive(Hashed.Error.NoFixedNode);

        netBase.NetOptions.Port = Port;
        await netBase.PrepareAsync(this.fixture.Context, cancellationToken);
        netStats.SetOwnNetNodeForTest(new NetAddress(IPAddress.Loopback, Port), netBase.NodePublicKey);

        for (var i = 0; i < 2; i++)
        {// The role becomes active again after the node has recovered.
            Observe(NodeType.Direct, Port);
            foreach (var x in roles)
            {
                await x.UpdateState();
                Assert.Equal((true, x.GetName(), netStats.OwnNetNode), (x.GetState().IsActive, x.GetState().Name, x.GetState().NetNode));
            }

            Observe(NodeType.Cone, Port + 1);
            await AssertInactive(Hashed.Error.NoDirectConnection);
        }

        async Task AssertInactive(ulong error)
        {// Each role reports the error once.
            var log = await this.fixture.ReadLog(async () =>
            {
                foreach (var x in roles.Concat(roles))
                {
                    await x.UpdateState();
                    Assert.False(x.GetState().IsActive);
                }
            });

            Assert.Equal(roles.Select(x => $"[ERR {x.GetType().Name}] {HashedString.Get(error)}"), log.Split(Environment.NewLine).Select(x => x[x.IndexOf('[')..]));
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

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "modestLogger")]
    private static extern ref ModestLogger GetModestLogger(MergerBase merger);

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

    private Linker GetLinker()
    {
        var linker = this.fixture.ServiceProvider.GetRequiredService<Linker>();
        if (!linker.Initialized)
        {
            linker.Initialize(this.crystalControl, SeedKey.NewSignature());
        }

        return linker;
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
