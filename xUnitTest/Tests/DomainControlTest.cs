// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class DomainControlTest
{
    private readonly DomainControl domainControl;

    public DomainControlTest(LpFixture fixture)
    {
        // The fixture does not prepare the crystals, so DomainControl is created here. CreditService (a crystal) is not used before a domain is added.
        this.domainControl = ActivatorUtilities.CreateInstance<DomainControl>(fixture.ServiceProvider, new CreditService(default!));
    }

    [Fact]
    public async Task ADomainWithoutItsSeedKeyIsReportedSeparatelyFromInvalidData()
    {// NoData makes the startup skip the domain, while InvalidData terminates it.
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var value = new Value(publicKey, 1, new Credit(default, [publicKey]));
        var proof = new CertificateProof(new MergedProof(value), new NetNode());
        var assignment = new DomainAssignment("test", "missing-authority", proof);

        Assert.Equal(T3csResult.NoData, await this.domainControl.AddDomain(assignment));
        Assert.Null(this.domainControl.GetDomainData(assignment.GetDomainHash()));

        Assert.Equal(T3csResult.InvalidData, await this.domainControl.AddDomain(string.Empty));
    }
}
