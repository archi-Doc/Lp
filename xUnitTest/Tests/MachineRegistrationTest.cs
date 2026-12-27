// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using BigMachines;
using Lp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the registration of the machines in <see cref="LpUnit"/>: each machine can be created repeatedly, and there is only one <see cref="BigMachine"/>.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class MachineRegistrationTest : IClassFixture<LpFixture>
{
    private readonly IServiceProvider serviceProvider;
    private readonly BigMachine bigMachine;

    public MachineRegistrationTest(LpFixture fixture)
    {
        this.serviceProvider = fixture.ServiceProvider;
        this.bigMachine = fixture.ServiceProvider.GetRequiredService<BigMachine>();
    }

    public static TheoryData<Type> MachineTypes
        => new(typeof(LpUnit).Assembly.GetTypes().Where(x => x.IsSubclassOf(typeof(Machine)) && !x.IsAbstract));

    [Theory]
    [MemberData(nameof(MachineTypes))]
    public void EveryMachineIsRegisteredAsTransient(Type machineType)
    {// BigMachines creates every machine instance through the service provider, so a singleton registration makes re-creation throw.
        var machine = this.serviceProvider.GetRequiredService(machineType);
        Assert.NotSame(machine, this.serviceProvider.GetRequiredService(machineType));
    }

    [Fact]
    public void TheBaseClassIsTheMachineControlThatTheUnitStarts()
    {// Another instance would never be started or stopped.
        Assert.Same(this.bigMachine, this.serviceProvider.GetRequiredService<BigMachineBase>());
    }

    [Fact]
    public void ATerminatedMachineCanBeCreatedAgain()
    {
        var machine = this.bigMachine.RelayPeerMachine.GetOrCreate();
        Assert.True(machine.Terminate());

        var recreated = this.bigMachine.RelayPeerMachine.GetOrCreate();
        Assert.NotSame(machine, recreated);
        Assert.True(recreated.Terminate());
    }
}
