// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using CrystalData;
using Lp;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using ValueLink;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the authentication of <see cref="IMergerService"/> and <see cref="IMergerAdministration"/> over the network, and that each service belongs to its merger.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class MergerServiceTest : IClassFixture<LpNetworkFixture>
{// Calls the services of the merger and of the relay merger from another node.
    private readonly LpNetworkFixture fixture;
    private readonly Merger merger;
    private readonly RelayMerger relayMerger;

    public MergerServiceTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.merger = fixture.ServiceProvider.GetRequiredService<Merger>();
        this.relayMerger = fixture.ServiceProvider.GetRequiredService<RelayMerger>();
        if (this.merger.Initialized)
        {
            return;
        }

        var crystalControl = fixture.ServiceProvider.GetRequiredService<CrystalControl>();
        this.merger.Initialize(crystalControl, SeedKey.NewSignature());
        this.relayMerger.Initialize(crystalControl, SeedKey.NewSignature());

        var services = fixture.ServiceProvider.GetRequiredService<NetUnit>().Services;
        services.EnableNetService<IMergerService>();
        services.EnableNetService<IMergerAdministration>();
        services.EnableNetService<IRelayMergerService>();
    }

    [Fact]
    public async Task OnlyAnOwnerOfTheCreditIsAuthenticated()
    {
        var owner = SeedKey.NewSignature();
        var stranger = SeedKey.NewSignature();
        var credit = await this.CreateCreditWithOwner(owner.GetSignaturePublicKey());
        var unknownCredit = new CreditIdentity(default, stranger.GetSignaturePublicKey(), [this.merger.PublicKey]).ToCredit();
        using var connection = await this.Connect();
        using var connection2 = await this.Connect();
        var service = connection.GetService<IMergerService>();

        Assert.Equal(NetResult.Success, await service.Authenticate(OwnerToken.CreateAndSign(owner, connection, credit)));
        Assert.Equal(NetResult.NotFound, await service.Authenticate(OwnerToken.CreateAndSign(stranger, connection, credit)));
        Assert.Equal(NetResult.NotFound, await service.Authenticate(OwnerToken.CreateAndSign(owner, connection, unknownCredit)));
        Assert.Equal(NetResult.InvalidData, await service.Authenticate(OwnerToken.CreateAndSign(owner, connection, default)));
        Assert.Equal(NetResult.NotAuthenticated, await service.Authenticate(OwnerToken.CreateAndSign(owner, connection2, credit))); // The token of another connection

        var forgedToken = OwnerToken.CreateAndSign(stranger, connection, credit);
        forgedToken.PublicKey = owner.GetSignaturePublicKey();
        Assert.Equal(NetResult.NotAuthenticated, await service.Authenticate(forgedToken));
    }

    [Fact]
    public async Task ACreditIsRequestedOnlyWithTheKeyOfTheProof()
    {
        var seedKey = SeedKey.NewSignature();
        var proof = new CreateCreditProof(default);
        Assert.True(seedKey.TrySign(proof, 60));

        using var connection = await this.Connect();
        var service = connection.GetService<IMergerService>();
        Assert.Equal(T3csResult.NotAuthenticated, (await service.CreateCredit(new(proof))).Result);
        Assert.True(await RobustConnection.SetAuthenticationToken(connection, SeedKey.NewSignature()));
        Assert.Equal(T3csResult.NotAuthenticated, (await service.CreateCredit(new(proof))).Result); // Another key

        using var connection2 = await this.Connect();
        Assert.True(await RobustConnection.SetAuthenticationToken(connection2, seedKey));
        var unsignedProof = new CreateCreditProof(seedKey.GetSignaturePublicKey());
        Assert.Equal(T3csResult.InvalidData, (await connection2.GetService<IMergerService>().CreateCredit(new(unsignedProof))).Result);
    }

    [Fact]
    public async Task OnlyTheRemoteKeyCanAdministrateTheMerger()
    {
        var creditIdentity = new CreditIdentity(default, SeedKey.NewSignature().GetSignaturePublicKey(), [this.merger.PublicKey]);
        var credit = creditIdentity.ToCredit()!;
        var domainKey = SeedKey.NewSignature();
        var domain = TestDomain.Create("test", domainKey, string.Empty);
        using var administrator = await this.Connect();
        var administratorService = administrator.GetService<IMergerAdministration>();
        Assert.Equal(NetResult.Success, (await administratorService.Authenticate(AuthenticationToken.CreateAndSign(this.fixture.RemoteSeedKey, administrator))).Result);

        using var connection = await this.Connect();
        var service = connection.GetService<IMergerAdministration>();
        await AssertRefused(); // Another connection has been authenticated.
        Assert.Equal(NetResult.NotAuthenticated, (await service.Authenticate(AuthenticationToken.CreateAndSign(SeedKey.NewSignature(), connection))).Result);
        await AssertRefused();
        Assert.Equal(NetResult.NotAuthenticated, (await service.Authenticate(AuthenticationToken.CreateAndSign(this.fixture.RemoteSeedKey, administrator))).Result); // The token of another connection
        await AssertRefused();

        Assert.Equal(this.merger.PublicKey, await administratorService.GetMergerKey());
        Assert.Equal(T3csResult.Success, await administratorService.CreateCredit(creditIdentity));
        Assert.Equal(creditIdentity, (await this.merger.GetEquityCredit(credit))?.CreditIdentity);
        Assert.Equal(T3csResult.NotSupported, await administratorService.AssignDomain(domain)); // Not implemented yet

        async Task AssertRefused()
        {
            Assert.Equal(default, await service.GetMergerKey());
            Assert.Equal(T3csResult.NotAuthenticated, await service.CreateCredit(creditIdentity));
            Assert.Equal(T3csResult.NotAuthenticated, await service.AssignDomain(domain));
            Assert.Null(await this.merger.GetEquityCredit(credit));
        }
    }

    [Fact]
    public async Task EachServiceBelongsToItsMerger()
    {
        using var connection = await this.Connect();
        Assert.Equal("Server_M", (await connection.GetService<IMergerService>().GetInformation())?.MergerName);
        Assert.Equal("Server_RM", (await connection.GetService<IRelayMergerService>().GetInformation())?.MergerName);

        // The owner of a credit of the merger is not an owner of a credit of the relay merger.
        var owner = SeedKey.NewSignature();
        var credit = await this.CreateCreditWithOwner(owner.GetSignaturePublicKey());
        Assert.Equal(NetResult.Success, await connection.GetService<IMergerService>().Authenticate(OwnerToken.CreateAndSign(owner, connection, credit)));
        Assert.Equal(NetResult.NotFound, await connection.GetService<IRelayMergerService>().Authenticate(OwnerToken.CreateAndSign(owner, connection, credit)));
    }

    private async Task<ClientConnection> Connect()
    {
        var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        return connection;
    }

    private async Task<Credit> CreateCreditWithOwner(SignaturePublicKey owner)
    {// There is no method to add an owner to a FullCredit yet.
        var (fullCredit, created) = await this.merger.GetOrCreateCredit(new CreditIdentity(default, owner, [this.merger.PublicKey]));
        Assert.True(created);
        var owners = new OwnerData.GoshujinClass();
        using (var writer = owners.TryLock(owner, AcquisitionMode.CreateOnly))
        {
            Assert.NotNull(writer?.Commit());
        }

        fullCredit!.Owners.Set(owners);
        return fullCredit.Credit;
    }
}
