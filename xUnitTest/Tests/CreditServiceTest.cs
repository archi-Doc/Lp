// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using ValueLink;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="CreditService"/>: a credit is created once and then locked, and an invalid identity creates no credit.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class CreditServiceTest : IClassFixture<LpFixture>
{
    private readonly CreditService creditService;

    public CreditServiceTest(LpFixture fixture)
    {
        this.creditService = fixture.ServiceProvider.GetRequiredService<CreditService>();
    }

    [Fact]
    public async Task ACreditIsCreatedOnceAndLocked()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var identity = new CreditIdentity(default, publicKey, [publicKey]);
        EquityCredit equityCredit;
        Task<DataScope<EquityCredit>> task;
        using (var scope = await this.creditService.CreateEquityCredit(identity, TestContext.Current.CancellationToken))
        {
            Assert.True(scope.IsValid);
            equityCredit = scope.Data;
            Assert.Equal(identity, equityCredit.CreditIdentity);
            Assert.Equal(identity.ToCredit(), equityCredit.Credit);

            using var source = new CancellationTokenSource();
            task = this.creditService.CreateEquityCredit(identity, source.Token).AsTask();
            Assert.False(task.IsCompleted); // Waits for the lock.
            source.Cancel();
        }

        using var canceled = await task;
        Assert.False(canceled.IsValid); // It does not take the lock that has been released.
        using var next = await this.creditService.CreateEquityCredit(identity, TestContext.Current.CancellationToken);
        Assert.Same(equityCredit, next.Data);
    }

    [Fact]
    public async Task AnInvalidIdentityCreatesNoCredit()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        foreach (var x in new CreditIdentity[] { new(default, publicKey, []), new(default, default, [publicKey]), new(default, publicKey, [default]), })
        {
            using var scope = await this.creditService.CreateEquityCredit(x, TestContext.Current.CancellationToken);
            Assert.False(scope.IsValid);
        }
    }
}
