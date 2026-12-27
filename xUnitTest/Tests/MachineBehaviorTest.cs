// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using BigMachines;
using Lp;
using Lp.Machines;
using Lp.Services;
using Lp.T3cs;
using Lp.T3cs.Domain;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class MachineBehaviorTest : IClassFixture<LpNetworkFixture>
{// The timer of BigMachine is not started: each test runs the machine itself.
    private readonly LpNetworkFixture fixture;
    private readonly BigMachine bigMachine;

    public MachineBehaviorTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.bigMachine = fixture.ServiceProvider.GetRequiredService<BigMachine>();
    }

    [Fact]
    public async Task TheRootOfADomainCreatesItsCredit()
    {
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var assignment = TestDomain.Create("root", seedKey, seedKey.UnsafeToString());
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(this.bigMachine.DomainMachine.TryGet(assignment.GetDomainHash(), out var machine));
        await machine.RunAsync();
        Assert.True(machine.TryGetState(out var state));
        Assert.Equal(DomainMachine.State.MaintainRoot, state);
        Assert.Equal(DomainRole.Root, domainControl.GetDomainData(assignment.GetDomainHash())!.Role);

        var creditPoints = this.fixture.ServiceProvider.GetRequiredService<CreditPoint.GoshujinClass>();
        var credit = new CreditIdentity(default, publicKey, [publicKey]).ToCredit()!;
        Assert.Null(await creditPoints.TryGet(credit, TestContext.Current.CancellationToken));
        await machine.RunAsync();
        Assert.NotNull(await creditPoints.TryGet(credit, TestContext.Current.CancellationToken));

        Assert.True(domainControl.TryRemoveDomain(assignment.GetDomainHash()));
    }

    [Fact]
    public async Task TheRootDoesNotTakeTheLockOfItsCreditAfterACancellation()
    {
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        var creditService = this.fixture.ServiceProvider.GetRequiredService<CreditService>();
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var assignment = TestDomain.Create("canceled", seedKey, seedKey.UnsafeToString());
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        var domainData = domainControl.GetDomainData(assignment.GetDomainHash())!;

        using var source = new CancellationTokenSource();
        Task task;
        using (var scope = await creditService.CreateEquityCredit(new CreditIdentity(default, publicKey, [publicKey]), TestContext.Current.CancellationToken))
        {
            Assert.True(scope.IsValid);
            task = domainData.MaintainRoot(source.Token); // Waits for the lock.
            source.Cancel();
        }

        await task;
        Assert.Null(GetEquityCredit(domainData));

        await domainData.MaintainRoot(TestContext.Current.CancellationToken);
        Assert.NotNull(GetEquityCredit(domainData));
        Assert.True(domainControl.TryRemoveDomain(assignment.GetDomainHash()));
    }

    [Fact]
    public async Task TheRootTriesAgainIfItsCreditCannotBeRead()
    {// For example, a backup or an antivirus program is using the file.
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var assignment = TestDomain.Create("unreadable", seedKey, seedKey.UnsafeToString());
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(this.bigMachine.DomainMachine.TryGet(assignment.GetDomainHash(), out var machine));
        await machine.RunAsync(); // Root
        await machine.RunAsync(); // Creates the credit.

        var creditPoints = this.fixture.ServiceProvider.GetRequiredService<CreditPoint.GoshujinClass>();
        var credit = new CreditIdentity(default, publicKey, [publicKey]).ToCredit()!;
        Assert.True(await creditPoints.GetObject(credit)!.StoreData(Tinyhand.StoreMode.ForceRelease));
        GetEquityCredit(domainControl.GetDomainData(assignment.GetDomainHash())!) = default; // After a restart, the credit has not been loaded.

        var files = Directory.GetFiles(Path.Combine(this.fixture.DataDirectory, "Storage"), "*", SearchOption.AllDirectories)
            .Select(x => new FileStream(x, FileMode.Open, FileAccess.Read, FileShare.None)).ToArray();
        try
        {
            await machine.RunAsync();
        }
        finally
        {
            Array.ForEach(files, x => x.Dispose());
        }

        Assert.True(this.bigMachine.DomainMachine.TryGet(assignment.GetDomainHash(), out _));
        Assert.Contains(nameof(IOException), await this.fixture.ReadLog());
        Assert.Null(GetEquityCredit(domainControl.GetDomainData(assignment.GetDomainHash())!));

        await machine.RunAsync();
        Assert.NotNull(GetEquityCredit(domainControl.GetDomainData(assignment.GetDomainHash())!));
        Assert.True(domainControl.TryRemoveDomain(assignment.GetDomainHash()));
    }

    [Fact]
    public async Task AMachineWithoutItsDomainTerminates()
    {
        var machine = this.bigMachine.DomainMachine.GetOrCreate(1);
        await machine.RunAsync();
        Assert.False(this.bigMachine.DomainMachine.TryGet(1, out _));
    }

    [Fact]
    public async Task ADomainWithAnInvalidCertificateHasNoRoot()
    {// Even if this node has the key of its merger.
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        var seedKey = SeedKey.NewSignature();
        var assignment = TestDomain.CreateUnsigned("invalid", seedKey, seedKey.UnsafeToString());
        var hash = assignment.GetDomainHash();
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash, out var machine));

        await machine.RunAsync();
        Assert.False(this.bigMachine.DomainMachine.TryGet(hash, out _));
        Assert.NotEqual(DomainRole.Root, domainControl.GetDomainData(hash)!.Role);
        Assert.True(domainControl.TryRemoveDomain(hash));
    }

    [Fact]
    public async Task TheDogmaMachineStopsIfTheAuthorityIsNotUsable()
    {
        var authorityControl = this.fixture.ServiceProvider.GetRequiredService<AuthorityControl>();
        var machine = this.bigMachine.LpDogmaMachine.GetOrCreate();
        await machine.RunAsync();
        Assert.True(this.bigMachine.LpDogmaMachine.TryGet(out _)); // Waits for the authority.

        Assert.True(authorityControl.NewAuthority(LpConstants.DomainKeyAlias, string.Empty, new Authority(new byte[32], AuthorityLifecycle.Application, 0))); // Not the Lp key.
        await machine.RunAsync();
        Assert.False(this.bigMachine.LpDogmaMachine.TryGet(out _));

        Assert.True(authorityControl.RemoveAuthority(LpConstants.DomainKeyAlias));
    }

    [Fact]
    public async Task TheNodeControlMachineReportsThatNoNodeIsOnline()
    {
        var machine = this.bigMachine.NodeControlMachine.GetOrCreate();
        await machine.RunAsync(); // Consumes the lifeline nodes (none).
        Assert.True(machine.TryGetState(out var state));
        Assert.Equal(NodeControlMachine.State.MaintainNode, state);

        await machine.RunAsync();
        Assert.Contains(Tinyhand.HashedString.Get(Hashed.Error.NoOnlineNode), await this.fixture.ReadLog());
        machine.Terminate();
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "equityCredit")]
    private static extern ref EquityCredit? GetEquityCredit(DomainData domainData);
}

[Collection(LpFixtureCollection.Name)]
public class LifespanTest : IClassFixture<LifespanTest.Fixture>
{
    private readonly Fixture fixture;

    public LifespanTest(Fixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task TheApplicationIsTerminatedAfterTheLifespan()
    {
        var machine = this.fixture.ServiceProvider.GetRequiredService<BigMachine>().LpControlMachine.GetOrCreate();
        await machine.RunAsync(); // One run per second
        Assert.False(this.fixture.Context.ExecutionRoot.IsTerminated);
        await machine.RunAsync();
        Assert.True(this.fixture.Context.ExecutionRoot.IsTerminated);
    }

    public sealed class Fixture : LpFixture
    {
        public Fixture()
            : base(new() { Lifespan = 2, })
        {
        }
    }
}
