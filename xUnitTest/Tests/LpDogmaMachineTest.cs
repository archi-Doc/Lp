// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using BigMachines;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpDogmaMachine"/> on a node without a merger: the missing Lp credit is reported at most once an hour, not in every run.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LpDogmaMachineTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;

    public LpDogmaMachineTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task ANodeWithoutAMergerIsReportedOnce()
    {
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        var userInterfaceService = new ScriptedUserInterfaceService();
        var machine = CreateMachine(this.fixture, userInterfaceService, 2);
        Assert.False(merger.Initialized);
        for (var i = 0; i < 3; i++)
        {
            await machine.RunAsync();
        }

        Assert.False(machine.IsTerminated);
        Assert.Empty(userInterfaceService.Lines);
        Assert.Equal(2, (await this.fixture.ReadLog()).Split(HashedString.Get(Hashed.Dogma.NoLpCredit)).Length);
    }

    /// <summary>
    /// Gets or creates the machine, and puts it in the state in which it has the Lp key.
    /// </summary>
    /// <param name="fixture">The fixture.</param>
    /// <param name="userInterfaceService">Receives the output of the machine.</param>
    /// <param name="numberOfEvols">The number of evols that the machine processes.</param>
    /// <returns>The machine.</returns>
    internal static LpDogmaMachine.Handle CreateMachine(LpFixture fixture, IUserInterfaceService userInterfaceService, int numberOfEvols)
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        fixture.ServiceProvider.GetRequiredService<LpDogma>().Evols = Enumerable.Range(1, numberOfEvols)
            .Select(x => new LpDogma.Evol(x, x, publicKey, publicKey, publicKey))
            .ToArray();

        var handle = fixture.ServiceProvider.GetRequiredService<BigMachine>().LpDogmaMachine.GetOrCreate();
        var machine = (LpDogmaMachine)MachineField(handle);
        LpSeedKeyField(machine) = SeedKey.NewSignature(); // Only checked for null.
        UserInterfaceServiceField(machine) = userInterfaceService;
        Assert.Equal(ChangeStateResult.Success, handle.ChangeState(LpDogmaMachine.State.Maintain));
        return handle;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "Machine")]
    private static extern ref Machine MachineField(Machine.MachineHandle handle);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "lpSeedKey")]
    private static extern ref SeedKey? LpSeedKeyField(LpDogmaMachine machine);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "userInterfaceService")]
    private static extern ref IUserInterfaceService UserInterfaceServiceField(LpDogmaMachine machine);
}

/// <summary>
/// Tests <see cref="LpDogmaMachine"/> on a node with a merger: a storage that cannot be read is tried again.<br/>
/// It is separate from <see cref="LpDogmaMachineTest"/>, because it initializes the merger of its fixture.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LpDogmaMachineStorageTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;

    public LpDogmaMachineStorageTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task AStorageThatCannotBeReadIsTriedAgain()
    {
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        merger.Initialize(this.fixture.ServiceProvider.GetRequiredService<CrystalControl>(), SeedKey.NewSignature());

        var userInterfaceService = new ScriptedUserInterfaceService();
        var machine = LpDogmaMachineTest.CreateMachine(this.fixture, userInterfaceService, 0);
        await machine.RunAsync();
        Assert.Null(merger.GetCredit(LpConstants.LpCredit)); // Created only if there is an evol.

        LpDogmaMachineTest.CreateMachine(this.fixture, userInterfaceService, 1);
        await machine.RunAsync();
        Assert.Equal("Credit created: Lp", Assert.Single(userInterfaceService.Lines));

        var owners = merger.GetCredit(LpConstants.LpCredit)!.Owners;
        owners.Set(new OwnerData.GoshujinClass());
        Assert.True(await owners.StoreData(StoreMode.ForceRelease));

        var files = Directory.GetFiles(Path.Combine(this.fixture.DataDirectory, "Merger", "Storage"), "*", SearchOption.AllDirectories)
            .Select(x => new FileStream(x, FileMode.Open, FileAccess.Read, FileShare.None))
            .ToArray();
        Assert.NotEmpty(files);
        try
        {
            await machine.RunAsync();
            Assert.False(machine.IsTerminated);
            Assert.Contains($"[ERR {nameof(LpDogmaMachine)}]", await this.fixture.ReadLog());
            Assert.Contains(nameof(IOException), await this.fixture.ReadLog());
        }
        finally
        {
            Array.ForEach(files, x => x.Dispose());
        }

        await machine.RunAsync();
        Assert.False(machine.IsTerminated);
        Assert.NotNull(await owners.TryGet());
    }
}
