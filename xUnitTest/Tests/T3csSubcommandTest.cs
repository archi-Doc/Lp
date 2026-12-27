// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.Subcommands.Credential;
using Lp.Subcommands.OperateCredit;
using Lp.Subcommands.T3cs;
using Lp.T3cs;
using Lp.T3cs.Domain;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Stats;
using Tinyhand;
using ValueLink;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the commands for certificates, credits, owners and domains.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class T3csSubcommandTest : IClassFixture<LpNetworkFixture>, IDisposable
{
    private const string MergerCode = "merger-key"; // The name of the key in the vault

    private readonly LpNetworkFixture fixture;
    private readonly NetStats netStats;
    private readonly SeedKey mergerKey = SeedKey.NewSignature();
    private readonly Credit credit;

    public T3csSubcommandTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.netStats = fixture.ServiceProvider.GetRequiredService<NetStats>();
        this.credit = new Credit(default, [Alternative.SeedKey.GetSignaturePublicKey(), this.mergerKey.GetSignaturePublicKey()]);

        var root = fixture.ServiceProvider.GetRequiredService<VaultControl>().Root;
        root.Remove(MergerCode);
        root.AddObject(MergerCode, this.mergerKey);
        this.netStats.ReportEndpoint(new(IPAddress.Parse("8.8.8.8"), 50_000)); // The own address
    }

    public void Dispose()
        => this.netStats.Reset();

    [Fact]
    public async Task ACertificateOfAMergerCanBeUsedToAddADomain()
    {
        var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"new-certificate-proof -Code {MergerCode} -Credit {this.credit}"));
        const string Source = "[INF NewCertificateProofSubcommand] ";
        var text = Assert.Single(log.Split('\n'), x => x.Contains(Source)).Split(Source)[1].Trim();

        var proof = StringHelper.DeserializeFromString<CertificateProof>(text);
        Assert.NotNull(proof);
        Assert.True(proof.ValidateAndVerify());
        Assert.Equal(this.mergerKey.GetSignaturePublicKey(), proof.MergedProof.Value.Owner);
        Assert.Equal(this.credit, proof.MergedProof.Value.Credit);
        Assert.Equal(this.netStats.GetOwnNetNode(), proof.NetNode);

        await this.fixture.Subcommand($"add-domain -Name certified -Code {MergerCode} -CertificateProof {text}");
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        Assert.True(domainControl.TryRemoveDomain("certified"));
    }

    [Fact]
    public async Task TheDomainsAreListed()
    {
        var ui = new ScriptedUserInterfaceService();
        var domainControl = this.Create<DomainControl>(ui); // Its own domains
        var assignment = TestDomain.Create("listed", this.mergerKey, string.Empty);
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));
        await this.Create<ListDomainSubcommand>(domainControl).Execute([], TestContext.Current.CancellationToken);
        Assert.True(domainControl.TryRemoveDomain(assignment.GetDomainHash()));
        Assert.Contains("listed", Assert.Single(ui.Lines));
    }

    [Fact]
    public async Task ACertificateNeedsTheKeyOfAMergerAndTheOwnAddress()
    {
        Assert.Equal([$"NetNode: {this.netStats.GetOwnNetNode()}", HashedString.Get(Hashed.Subcommands.CertificateProofNotCreated)], await NewCertificateProof(SeedKey.NewSignature().UnsafeToString()));

        this.netStats.Reset();
        Assert.Equal([HashedString.Get(Hashed.Error.NoOwnAddress)], await NewCertificateProof(MergerCode));

        async Task<string[]> NewCertificateProof(string code)
        {
            var ui = new ScriptedUserInterfaceService();
            var log = await this.fixture.ReadLog(() => this.Create<NewCertificateProofSubcommand>(ui).Execute(new() { Code = code, Credit = this.credit, }, [], TestContext.Current.CancellationToken));
            Assert.Empty(log); // The certificate would be logged.
            return ui.Lines.ToArray();
        }
    }

    [Fact]
    public async Task ACommandWithoutAKeyReportsItAndEnds()
    {
        const string Code = "unknown";
        var ui = new ScriptedUserInterfaceService();
        var lpService = this.Create<LpService>(ui);
        var token = TestContext.Current.CancellationToken;

        var log = await this.fixture.ReadLog(async () =>
        {
            await Check<NewCertificateProofSubcommand>(x => x.Execute(new() { Code = Code, Credit = this.credit, }, [], token));
            await Check<SignEvolProofSubcommand>(x => x.Execute(new() { KeyCode = Code, }, [], token));
            await Check<OperateCreditCommand>(x => x.Execute(new() { Code = Code, }, [], token));
        });
        Assert.Empty(log);

        async Task Check<TCommand>(Func<TCommand, Task> execute)
        {
            ui.Lines.Clear();
            await execute(this.Create<TCommand>(ui, lpService));
            Assert.Equal(HashedString.Get(Hashed.Error.NoPrivateKey), Assert.Single(ui.Lines));
        }
    }

    [Fact]
    public async Task ACreditIsNotCreatedWithAnotherKeyNamedLikeTheLpKey()
    {
        var authorityControl = this.fixture.ServiceProvider.GetRequiredService<AuthorityControl>();
        Assert.True(authorityControl.NewAuthority(LpConstants.DomainKeyAlias, string.Empty, new Authority(null, AuthorityLifecycle.Application, 0)));
        var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"lp-create-credit -Source {this.mergerKey.UnsafeToString()}#1{this.credit}"));
        Assert.True(authorityControl.RemoveAuthority(LpConstants.DomainKeyAlias));
        Assert.EndsWith($"[ERR LpCreateCreditSubcommand] {HashedString.Get(Hashed.Authority.KeyMismatch)}", log);
    }

    [Fact]
    public async Task ACreditWithoutAMergerCannotBeOperated()
    {
        var ui = new ScriptedUserInterfaceService();
        var identity = new CreditIdentity(default, this.mergerKey.GetSignaturePublicKey(), []);
        await this.Create<OperateCreditCommand>(ui).Execute(new() { Code = MergerCode, CreditIdentity = identity, }, [], TestContext.Current.CancellationToken);
        Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidCreditIdentity), Assert.Single(ui.Lines));
        Assert.Empty(ui.InputTokens); // The nested console has not started.
    }

    [Fact]
    public async Task TheCreditOfAnIdentityIsShown()
    {
        var identity = new CreditIdentity(new Identifier(1ul), this.mergerKey.GetSignaturePublicKey(), [this.mergerKey.GetSignaturePublicKey()]);
        foreach (var x in new[] { StringHelper.SerializeToString(identity), identity.ToString(), })
        {
            var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"identify-credit {x}"));
            Assert.EndsWith($"] Credit: {identity.ToCredit()}", log);
        }
    }

    [Fact]
    public async Task AnInvalidCreditIdentityIsReportedWithAnExampleThatIsAccepted()
    {
        var ui = new ScriptedUserInterfaceService();
        var command = this.Create<IdentifyCreditSubcommand>(ui);
        string[][] invalid = [[], ["invalid"], [StringHelper.SerializeToString(new CreditIdentity(default, this.mergerKey.GetSignaturePublicKey(), []))],];
        foreach (var x in invalid)
        {
            ui.Lines.Clear();
            await command.Execute(x, TestContext.Current.CancellationToken);
            Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidCreditIdentity), ui.Lines.First());
        }

        var example = ui.Lines.Last()[HashedString.Get(Hashed.Subcommands.Example).Length..].Trim();
        var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"identify-credit {example}"));
        Assert.EndsWith($"] Credit: {Example.Credit}", log);
    }

    [Fact]
    public async Task AnOwnerIsInspectedAtTheMergerOfTheCredit()
    {
        var merger = this.fixture.ServiceProvider.GetRequiredService<Merger>();
        merger.Initialize(this.fixture.ServiceProvider.GetRequiredService<CrystalControl>(), SeedKey.NewSignature());
        var identity = new CreditIdentity(default, merger.PublicKey, [merger.PublicKey]);
        var owner = SeedKey.NewSignature();
        var owners = new OwnerData.GoshujinClass();
        using (var w = owners.TryLock(owner.GetSignaturePublicKey(), AcquisitionMode.CreateOnly))
        {
            w!.Commit();
        }

        (await merger.GetOrCreateCredit(identity)).FullCredit!.Owners.Set(owners);

        var evidence = new CredentialNodesTest.VerifiedEvidence(new CredentialProof(merger.PublicKey, CredentialKind.Merger, new MergerState() { NetNode = this.fixture.ServerNode, Name = "InspectedMerger", }));
        var credentials = new Credentials();
        Assert.True(credentials.Nodes.TryAdd(evidence));
        try
        {
            var ui = new ScriptedUserInterfaceService();
            var command = this.Create<InspectOwnerSubcommand>(ui, this.Create<LpService>(ui, this.fixture.Client, credentials));
            this.fixture.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IMergerService>();

            Assert.Equal([HashedString.FromEnum(LpService.ParseResultCode.InvalidAuthority)], await Inspect($"unknown{identity.ToCredit()}"));
            Assert.Equal([HashedString.Get(Hashed.LpService.CredentialNotFound)], await Inspect($"{owner.UnsafeToString()}{this.credit}"));

            string[] expected = [nameof(InspectOwnerSubcommand), $"Credit:{identity.ToCredit()}", evidence.Proof.State.ToString(),];
            Assert.Equal(expected.Append(HashedString.FromEnum(NetResult.NotFound)), await Inspect($"{this.mergerKey.UnsafeToString()}{identity.ToCredit()}"));
            Assert.Equal(expected, await Inspect($"{owner.UnsafeToString()}{identity.ToCredit()}"));

            await this.Create<ShowCredentialsCommand>(ui, credentials).Execute([], TestContext.Current.CancellationToken);
            Assert.Contains(merger.PublicKey.ToString(Alias.Instance), ui.Lines.Last());

            async Task<string[]> Inspect(string source)
            {
                ui.Lines.Clear();
                await command.Execute(new() { Source = source, }, [], TestContext.Current.CancellationToken);
                return ui.Lines.ToArray();
            }
        }
        finally
        {
            Alias.Instance.Remove(merger.PublicKey);
        }
    }

    private T Create<T>(params object[] parameters)
        => ActivatorUtilities.CreateInstance<T>(this.fixture.ServiceProvider, parameters);
}
