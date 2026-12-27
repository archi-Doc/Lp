// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using CrystalData;
using Lp;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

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
