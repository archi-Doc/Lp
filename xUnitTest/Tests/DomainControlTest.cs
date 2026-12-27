// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.T3cs;
using Lp.T3cs.Domain;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class DomainControlTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;
    private readonly DomainControl domainControl;
    private readonly BigMachine bigMachine;

    public DomainControlTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.domainControl = fixture.ServiceProvider.GetRequiredService<DomainControl>();
        this.bigMachine = fixture.ServiceProvider.GetRequiredService<BigMachine>();
    }

    [Fact]
    public async Task ADomainWithoutItsSeedKeyIsReportedSeparatelyFromInvalidData()
    {// NoData makes the startup skip the domain, while InvalidData terminates it.
        var assignment = TestDomain.CreateUnsigned("test", SeedKey.NewSignature(), "missing-authority");

        Assert.Equal(T3csResult.NoData, await this.domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Null(this.domainControl.GetDomainData(assignment.GetDomainHash()));

        Assert.Equal(T3csResult.InvalidData, await this.domainControl.AddDomain(string.Empty, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EachDomainHasItsOwnMachineUntilItIsRemoved()
    {
        var seedKey1 = SeedKey.NewSignature();
        var seedKey2 = SeedKey.NewSignature();
        var assignment1 = TestDomain.CreateUnsigned("domain1", seedKey1, seedKey1.UnsafeToString());
        var assignment2 = TestDomain.CreateUnsigned("domain2", seedKey2, seedKey2.UnsafeToString());
        var hash1 = assignment1.GetDomainHash();
        var hash2 = assignment2.GetDomainHash();

        Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment1, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment2, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Same(assignment1, this.domainControl.GetDomainData(hash1)?.DomainAssignment);
        Assert.Same(assignment2, this.domainControl.GetDomainData(hash2)?.DomainAssignment);
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash1, out _));
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash2, out _));

        Assert.True(this.domainControl.TryRemoveDomain("domain1"));
        Assert.Null(this.domainControl.GetDomainData(hash1));
        Assert.False(this.bigMachine.DomainMachine.TryGet(hash1, out _));
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash2, out _));

        Assert.True(this.domainControl.TryRemoveDomain(hash2));
        Assert.False(this.domainControl.TryRemoveDomain(hash2));
    }

    [Fact]
    public async Task ATextThatCannotBeParsedIsNotLogged()
    {// The code can be a private key.
        var seedKey = SeedKey.NewSignature();
        var code = seedKey.UnsafeToString();
        var text = TestDomain.Create("malformed", seedKey, code).ToString();
        Assert.Contains(code, text);

        Assert.Equal(T3csResult.InvalidData, await this.domainControl.AddDomain(text[..^1], cancellationToken: TestContext.Current.CancellationToken));
        var log = await this.fixture.ReadLog();
        Assert.DoesNotContain(code, log);
        Assert.Contains(HashedString.Get(Hashed.Domain.ParseError), log);
    }

    [Fact]
    public async Task AMissingSeedKeyIsLoggedOnlyIfRequested()
    {
        var assignment = TestDomain.Create("quiet", SeedKey.NewSignature(), "missing-authority");
        var message = HashedString.Get(Hashed.Domain.FailedToRetrieveSeedKey, "quiet");

        Assert.Equal(T3csResult.NoData, await this.domainControl.AddDomain(assignment, verbose: false, TestContext.Current.CancellationToken));
        Assert.Equal(T3csResult.NoData, await this.domainControl.AddDomain(assignment.ToString(), verbose: false, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(message, await this.fixture.ReadLog());

        Assert.Equal(T3csResult.NoData, await this.domainControl.AddDomain(assignment, verbose: true, TestContext.Current.CancellationToken));
        Assert.Contains(message, await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AStoredDomainWithoutACodeGetsItsMachineAtTheStartup()
    {// This node does not have the key of the domain.
        var assignment = TestDomain.Create("no-code", SeedKey.NewSignature(), string.Empty);
        var hash = assignment.GetDomainHash();
        Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash, out var machine));
        Assert.True(machine.Terminate()); // After a restart, only the data exists.

        await this.domainControl.Prepare(this.fixture.Context);
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash, out _));
        var log = await this.fixture.ReadLog();
        Assert.DoesNotContain(HashedString.Get(Hashed.Domain.FailedToRetrieveSeedKey, "no-code"), log);
        Assert.Contains(HashedString.Get(Hashed.Domain.Added, "no-code"), log);

        Assert.True(this.domainControl.TryRemoveDomain(hash));
    }

    [Fact]
    public async Task AStoredDomainIsKeptIfItsSeedKeyIsMissingAtTheStartup()
    {// The authority can be added again.
        var assignment = TestDomain.Create("lost-key", SeedKey.NewSignature(), "missing-authority");
        var hash = assignment.GetDomainHash();
        this.domainControl.AddDomainInternal(assignment, SeedKey.NewSignature());
        Assert.True(this.bigMachine.DomainMachine.TryGet(hash, out var machine));
        Assert.True(machine.Terminate()); // After a restart, only the data exists.

        await this.domainControl.Prepare(this.fixture.Context);
        Assert.Same(assignment, this.domainControl.GetDomainData(hash)?.DomainAssignment);
        Assert.False(this.bigMachine.DomainMachine.TryGet(hash, out _));
        var log = await this.fixture.ReadLog();
        Assert.Contains(HashedString.Get(Hashed.Domain.FailedToRetrieveSeedKey, "lost-key"), log);
        Assert.DoesNotContain(HashedString.Get(Hashed.Domain.Added, "lost-key"), log);

        Assert.True(this.domainControl.TryRemoveDomain(hash));
    }

    [Fact]
    public async Task OnlyTheNodeWithTheKeyOfThePrimaryMergerIsTheRoot()
    {
        var seedKey = SeedKey.NewSignature();
        foreach (var x in new[] { null, SeedKey.NewSignature(), seedKey, })
        {
            var assignment = TestDomain.Create("root", seedKey, x?.UnsafeToString() ?? string.Empty);
            Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
            var domainData = this.domainControl.GetDomainData(assignment.GetDomainHash())!;
            domainData.DetermineRole();
            Assert.Equal(x == seedKey, domainData.Role == DomainRole.Root);
        }

        Assert.True(this.domainControl.TryRemoveDomain("root"));
    }

    [Fact]
    public void TheListContainsTheNameOfEveryDomain()
    {
        var ui = new ScriptedUserInterfaceService();
        var domainControl = ActivatorUtilities.CreateInstance<DomainControl>(this.fixture.ServiceProvider, ui); // Has its own domains.
        domainControl.ListDomain();
        Assert.Empty(ui.Lines);

        string[] names = ["list-1", "list-2"];
        foreach (var x in names)
        {
            domainControl.AddDomainInternal(TestDomain.Create(x, SeedKey.NewSignature(), string.Empty), default);
        }

        domainControl.ListDomain();
        Assert.Equal(names.Length, ui.Lines.Count);
        Assert.All(names, x => Assert.Single(ui.Lines, y => y.Contains(x)));
        Assert.All(names, x => Assert.True(domainControl.TryRemoveDomain(x)));
    }

    [Fact]
    public async Task ADomainWithAnInvalidCertificateIsReportedAndRemovedAtTheStartup()
    {
        var seedKey = SeedKey.NewSignature();
        var assignment = TestDomain.CreateUnsigned("unsigned", seedKey, seedKey.UnsafeToString());
        var hash = assignment.GetDomainHash();
        Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));

        await this.domainControl.Prepare(this.fixture.Context);
        Assert.Null(this.domainControl.GetDomainData(hash));
        Assert.False(this.bigMachine.DomainMachine.TryGet(hash, out _));
        Assert.Contains(HashedString.Get(Hashed.Domain.Invalid, "unsigned"), await this.fixture.ReadLog());
    }

    [Fact]
    public async Task TheCommandConfirmsTheDomain()
    {// This node is not the root of the domain, so there is no other output.
        var ui = new ScriptedUserInterfaceService();
        var assignment = TestDomain.Create("command", SeedKey.NewSignature(), SeedKey.NewSignature().UnsafeToString());
        await this.AddDomain(ui, assignment);
        Assert.Equal(HashedString.Get(Hashed.Domain.Added, "command"), Assert.Single(ui.Lines));
        Assert.True(this.domainControl.TryRemoveDomain(assignment.GetDomainHash()));
    }

    [Fact]
    public async Task TheCommandRequiresACodeAndAValidCertificate()
    {
        var ui = new ScriptedUserInterfaceService();
        var assignment = TestDomain.Create("command", SeedKey.NewSignature(), string.Empty);
        await this.AddDomain(ui, assignment); // The parser accepts an empty code.
        Assert.Equal(HashedString.Get(Hashed.Error.NoPrivateKey), Assert.Single(ui.Lines));
        Assert.Null(this.domainControl.GetDomainData(assignment.GetDomainHash()));

        ui.Lines.Clear();
        assignment = TestDomain.CreateUnsigned("command", SeedKey.NewSignature(), "missing-authority");
        await this.AddDomain(ui, assignment);
        Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidCertificateProof), Assert.Single(ui.Lines));
        Assert.Null(this.domainControl.GetDomainData(assignment.GetDomainHash()));
    }

    private Task AddDomain(ScriptedUserInterfaceService ui, DomainAssignment assignment)
    {
        _ = this.fixture.ServiceProvider.GetRequiredService<LpUnit>(); // Creates the parser.
        var command = ActivatorUtilities.CreateInstance<AddDomainSubcommand>(this.fixture.ServiceProvider, ui);
        return command.Execute(new() { Name = assignment.Name, Code = assignment.Code, CertificateProof = assignment.CertificateProof, }, [], TestContext.Current.CancellationToken);
    }
}
