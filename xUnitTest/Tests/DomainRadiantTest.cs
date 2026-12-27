// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="DomainRadiant"/>: its queue is limited, and is emptied every second.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class DomainRadiantTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;

    public DomainRadiantTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task TheQueueIsLimitedAndEmptiedEverySecond()
    {
        var radiant = this.fixture.ServiceProvider.GetRequiredService<DomainRadiant>();
        var domainControl = this.fixture.ServiceProvider.GetRequiredService<DomainControl>();
        var seedKey = SeedKey.NewSignature();
        var assignment = TestDomain.Create("radiant", seedKey, seedKey.UnsafeToString());
        Assert.Equal(T3csResult.Success, await domainControl.AddDomain(assignment, cancellationToken: TestContext.Current.CancellationToken));

        for (var round = 0; round < 2; round++)
        {// One message is for a known domain, and the others are for unknown domains.
            for (var i = 0; i < LpParameters.DomainRadiantQueueCapacity; i++)
            {
                Assert.True(radiant.TryEnqueue(new(default!, i == 0 ? assignment.GetDomainHash() : (ulong)i, assignment.CertificateProof)));
            }

            Assert.False(radiant.TryEnqueue(new(default!, 1, assignment.CertificateProof)));
            this.fixture.Context.Radio.Send<IClockHandTarget>().OnEverySecond();
        }

        Assert.True(domainControl.TryRemoveDomain(assignment.GetDomainHash()));
    }
}
