// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using CrystalData;
using Lp;
using Lp.Net;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using ValueLink;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="IDomainService"/> over the network: only the root of a domain creates a proof, and only for an owner that proves its key.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class DomainServiceTest : IClassFixture<LpNetworkFixture>
{// Calls DomainServiceAgent from another node.
    private readonly LpNetworkFixture fixture;
    private readonly DomainControl domainControl;

    public DomainServiceTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
        this.domainControl = fixture.ServiceProvider.GetRequiredService<DomainControl>();
    }

    [Fact]
    public async Task AnUnknownDomainIsNotFound()
    {
        using var connection = await this.Connect();
        var service = connection.GetService<IDomainService>();
        Assert.Equal(NetResult.NotFound, (await service.GetOverview(1)).Result);
        Assert.Equal((false, null), await service.Scout(1, CreateToken(connection, SeedKey.NewSignature())));
        Assert.Null(await service.Exchange(1, default));

        // The client also returns these values if the agent throws an exception, so call it directly.
        IDomainService agent = ActivatorUtilities.CreateInstance<DomainServiceAgent>(this.fixture.ServiceProvider);
        Assert.Equal((false, null), await agent.Scout(1, default));
        Assert.Null(await agent.Exchange(1, default));
    }

    [Fact]
    public async Task OnlyAnOwnerGetsAProofFromTheRoot()
    {
        var domainKey = SeedKey.NewSignature();
        var assignment = TestDomain.Create("scout", domainKey, domainKey.UnsafeToString());
        var hash = assignment.GetDomainHash();
        Assert.Equal(T3csResult.Success, await this.domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));

        var owner = SeedKey.NewSignature();
        await this.AddOwner(assignment, domainKey.GetSignaturePublicKey(), owner.GetSignaturePublicKey());

        using var connection = await this.Connect();
        using var connection2 = await this.Connect();
        var service = connection.GetService<IDomainService>();
        Assert.Null((await service.Scout(hash, CreateToken(connection, owner))).NewProof); // The role has not been determined.

        Assert.True(this.fixture.ServiceProvider.GetRequiredService<BigMachine>().DomainMachine.TryGet(hash, out var machine));
        await machine.RunAsync(); // Root
        await machine.RunAsync(); // Gets the credit.

        var proof = (await service.Scout(hash, CreateToken(connection, owner))).NewProof;
        Assert.NotNull(proof);
        Assert.True(proof.ValidateAndVerify());
        Assert.Equal(owner.GetSignaturePublicKey(), proof.Value.Owner);
        Assert.Equal(domainKey.GetSignaturePublicKey(), proof.GetSignatureKey());

        Assert.Null((await service.Scout(hash, default)).NewProof);
        Assert.Null((await service.Scout(hash, CreateToken(connection, SeedKey.NewSignature()))).NewProof); // Not an owner
        Assert.Null((await service.Scout(hash, CreateToken(connection2, owner))).NewProof); // The token of another connection

        Assert.True(this.domainControl.TryRemoveDomain(hash));
        Assert.Null((await service.Scout(hash, CreateToken(connection, owner))).NewProof);
    }

    private static CertificateToken<SignaturePublicKey> CreateToken(ClientConnection connection, SeedKey seedKey)
    {
        var token = new CertificateToken<SignaturePublicKey>(seedKey.GetSignaturePublicKey());
        connection.SignWithSalt(token, seedKey);
        return token;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "owners")]
    private static extern ref OwnerDataPoint.GoshujinClass GetOwners(EquityCredit credit);

    private async Task<ClientConnection> Connect()
    {
        await this.domainControl.Prepare(this.fixture.Context); // Enables the service.
        var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        return connection;
    }

    private async Task AddOwner(DomainAssignment assignment, SignaturePublicKey originator, SignaturePublicKey owner)
    {// There is no method to add an owner to an EquityCredit yet.
        var mergers = assignment.CertificateProof.MergedProof.Value.Credit.Mergers;
        var creditService = this.fixture.ServiceProvider.GetRequiredService<global::Lp.Services.CreditService>();
        using var credit = await creditService.CreateEquityCredit(new CreditIdentity(default, originator, mergers));
        Assert.True(credit.IsValid);
        using var ownerData = await GetOwners(credit.Data).TryLock(owner, AcquisitionMode.GetOrCreate, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken, _ =>
        {
            var data = new OwnerData();
            data.Initialize(owner);
            return data;
        });
        Assert.True(ownerData.IsValid);
    }
}
