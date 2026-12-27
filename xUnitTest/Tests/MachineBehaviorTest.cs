// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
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
        var mergedProof = new MergedProof(new Value(publicKey, 1, new Credit(default, [publicKey])));
        Assert.True(seedKey.TrySignAndValidate(mergedProof, 60));
        var netNode = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_000), Alternative.PublicKey); // A certificate needs a public address. Nothing connects to it.
        var certificateProof = new CertificateProof(mergedProof, netNode);
        Assert.True(seedKey.TrySignAndValidate(certificateProof, 60));
        var assignment = new DomainAssignment("root", seedKey.UnsafeToString(), certificateProof);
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
    public async Task AMachineWithoutItsDomainTerminates()
    {
        var machine = this.bigMachine.DomainMachine.GetOrCreate(1);
        await machine.RunAsync();
        Assert.False(this.bigMachine.DomainMachine.TryGet(1, out _));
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
