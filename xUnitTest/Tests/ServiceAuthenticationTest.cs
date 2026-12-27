// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using ValueLink;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests who can use the services of a node: the owner of a credit is connected to its merger, and only Lp gets the keys and signatures of the node.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class ServiceAuthenticationTest : IClassFixture<LpNetworkFixture>
{// Calls the services that require the key of an owner or of Lp from another node.
    private readonly LpNetworkFixture fixture;
    private readonly Merger merger;
    private readonly RelayMerger relayMerger;
    private readonly Linker linker;

    public ServiceAuthenticationTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.merger = fixture.ServiceProvider.GetRequiredService<Merger>();
        this.relayMerger = fixture.ServiceProvider.GetRequiredService<RelayMerger>();
        this.linker = fixture.ServiceProvider.GetRequiredService<Linker>();
        if (this.merger.Initialized)
        {
            return;
        }

        var crystalControl = fixture.ServiceProvider.GetRequiredService<CrystalControl>();
        this.merger.Initialize(crystalControl, SeedKey.NewSignature());
        this.relayMerger.Initialize(crystalControl, SeedKey.NewSignature());
        this.linker.Initialize(crystalControl, SeedKey.NewSignature());

        var services = fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        services.EnableNetService<IMergerService>();
        services.EnableNetService<LpDogmaNetService>();
    }

    [Fact]
    public async Task OnlyAnOwnerIsConnectedToTheMerger()
    {
        var owner = SeedKey.NewSignature();
        var credit = await this.CreateCreditWithOwner(owner.GetSignaturePublicKey());
        var evidence = CreateEvidence(this.fixture.ServerNode);
        var ui = new ScriptedUserInterfaceService();
        var service = ActivatorUtilities.CreateInstance<LpService>(this.fixture.ServiceProvider, ui, this.fixture.Client);

        using (var result = await service.ConnectAndAuthenticate<IMergerService>(evidence, owner, credit, TestContext.Current.CancellationToken))
        {
            Assert.True(result.IsSuccess);
            Assert.True(result.Connection.IsActive);
            Assert.NotNull(await result.Service.GetInformation());
        }

        await Fail(NetResult.NotFound, service.ConnectAndAuthenticate<IMergerService>(evidence, SeedKey.NewSignature(), credit, TestContext.Current.CancellationToken)); // Not an owner
        await Fail(NetResult.NotFound, service.ConnectAndAuthenticate<IMergerService>(credit, owner, TestContext.Current.CancellationToken)); // The address of the merger is not known.
        await Fail(NetResult.NoNetwork, service.ConnectAndAuthenticate<IMergerService>(CreateEvidence(null), owner, credit, TestContext.Current.CancellationToken));
        await Fail(NetResult.Canceled, service.ConnectAndAuthenticate<IMergerService>(evidence, owner, credit, new(true)));
        Assert.Empty(ui.Lines); // The caller shows the result.

        static async Task Fail(NetResult expected, Task<ConnectionAndService<IMergerService>> task)
        {
            using var result = await task;
            Assert.Equal(expected, result.Result);
            Assert.True(result.IsFailure);
            Assert.Null(result.Connection);
        }

        static CredentialEvidence CreateEvidence(NetNode? node)
            => new(new(SeedKey.NewSignature().GetSignaturePublicKey(), CredentialKind.Merger, new MergerState() { NetNode = node, }));
    }

    [Fact]
    public async Task TheKeysOfThisNodeAreUsedOnlyWithTheKeyOfLp()
    {
        var (evidence, linkage) = this.CreateUnsigned(this.merger.SeedKey, this.linker.PublicKey);
        using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        var service = connection.GetService<LpDogmaNetService>();
        Assert.Equal(NetResult.NotAuthenticated, (await service.Authenticate(AuthenticationToken.CreateAndSign(this.fixture.RemoteSeedKey, connection))).Result);

        Assert.Null(await service.GetInformation());
        Assert.Null(await service.SignContractableEvidence(evidence));
        Assert.Null(await service.SignLinkage(linkage));
        Assert.Equal(NetResult.NotAuthenticated, await service.AddCredentialEvidence(new(new(this.merger.PublicKey, CredentialKind.Merger, new MergerState()))));
    }

    [Fact]
    public async Task LpGetsTheKeysAndTheSignaturesOfThisNode()
    {// The private key of Lp is not available, so the agent is authenticated directly.
        var agent = ActivatorUtilities.CreateInstance<LpDogmaAgent>(this.fixture.ServiceProvider);
        GetAuthenticated(agent) = true;
        LpDogmaNetService service = agent;

        var nodeKey = this.fixture.ServiceProvider.GetRequiredService<NetBase>().NodePublicKey;
        Assert.Equal(new LpDogmaInformation(nodeKey, this.merger.PublicKey, this.relayMerger.PublicKey, this.linker.PublicKey), await service.GetInformation());

        var (evidence, linkage) = this.CreateUnsigned(this.merger.SeedKey, this.linker.PublicKey);
        Assert.False(evidence.ValidateAndVerify());
        Assert.False(linkage.ValidateAndVerify());
        Assert.True((await service.SignContractableEvidence(evidence))?.ValidateAndVerify());
        Assert.True((await service.SignLinkage(linkage))?.ValidateAndVerify());

        (evidence, linkage) = this.CreateUnsigned(SeedKey.NewSignature(), SeedKey.NewSignature().GetSignaturePublicKey());
        Assert.Null(await service.SignContractableEvidence(evidence)); // Another merger
        Assert.Null(await service.SignLinkage(linkage)); // Another linker
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "authenticated")]
    private static extern ref bool GetAuthenticated(LpDogmaAgent agent);

    private (ContractableEvidence Evidence, LinkLinkage Linkage) CreateUnsigned(SeedKey merger, SignaturePublicKey linker)
    {
        var credit = new Credit(default, [merger.GetSignaturePublicKey()]);
        var value = new Value(SeedKey.NewSignature().GetSignaturePublicKey(), 1, credit);
        var proof = new LinkProof(linker, value);
        Assert.True(merger.TrySign(proof, 60));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(60);
        var evidence1 = new ContractableEvidence(true, proof, proof, now, expiration);
        var evidence2 = new ContractableEvidence(false, proof, proof, now, expiration);
        Assert.True(merger.TrySign(evidence1));
        Assert.True(merger.TrySign(evidence2));
        Assert.True(LinkLinkage.TryCreate(evidence1, evidence2, out var linkage));
        return (new(true, proof, proof, now, expiration), linkage);
    }

    private async Task<Credit> CreateCreditWithOwner(SignaturePublicKey owner)
    {// There is no method to add an owner to a FullCredit yet.
        var (fullCredit, _) = await this.merger.GetOrCreateCredit(new CreditIdentity(default, owner, [this.merger.PublicKey]));
        Assert.NotNull(fullCredit);
        var owners = new OwnerData.GoshujinClass();
        using (var writer = owners.TryLock(owner, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer?.Commit());
        }

        fullCredit.Owners.Set(owners);
        return fullCredit.Credit;
    }
}
