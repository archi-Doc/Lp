// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using SimpleCommandLine;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the environment of the tests, <see cref="LpFixture"/> and <see cref="FastClockFixture"/>: a separate vault and data directory, a current clock, and loaded strings.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class TestEnvironmentTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;

    public TestEnvironmentTest(LpFixture fixture)
    {// The fixture loads the strings.
        this.fixture = fixture;
    }

    [Fact]
    public void ThePersistentDataIsLoadedFromTheDirectoryOfTheFixture()
    {// It must not depend on the environment variables of the developer, which may point to real data.
        Assert.Equal(this.fixture.DataDirectory, this.fixture.ServiceProvider.GetRequiredService<LpBase>().DataDirectory);

        var crystalControl = this.fixture.ServiceProvider.GetRequiredService<CrystalControl>();
        Assert.True(crystalControl.IsPrepared);
        Assert.Equal(new LocalDirectoryConfiguration(this.fixture.DataDirectory), crystalControl.Options.GlobalDirectory);
    }

    [Fact]
    public void TheCachedClockFollowsTheCurrentTime()
    {// Proofs are validated against Mics.FastCorrected, which is updated by FastClockFixture during the tests.
        for (var i = 0; i < 3; i++)
        {// Each iteration requires another update, which must not take long: the validation of a proof tolerates only a few seconds.
            var start = Mics.FastCorrected;
            Assert.True(SpinWait.SpinUntil(() => Mics.FastCorrected > start, TimeSpan.FromSeconds(1)));
        }
    }

    [Fact]
    public void TheVaultIsNotSharedWithOtherClasses()
        => Assert.Empty(this.fixture.ServiceProvider.GetRequiredService<VaultControl>().Root.GetNames());

    [Fact]
    public void TheStringsAreLoadedAndFormatted()
    {
        Assert.Equal("Could not save 'a': b", HashedString.Get(Hashed.Error.Save, "a", "b"));
        Assert.Equal("The vault could not be loaded, so it was moved to 'a'", HashedString.Get(Hashed.Vault.Preserved, "a"));
    }

    [Fact]
    public void TheNodeHintNamesAnExistingCommand()
    {
        var command = typeof(AddNetNodeSubcommand).GetCustomAttribute<SimpleCommandAttribute>()!.CommandName;
        Assert.Contains($"({command})", HashedString.Get(Hashed.Error.NoOnlineNode));
    }
}
