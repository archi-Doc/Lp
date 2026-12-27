// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="OwnerToken"/>: a token is valid only for its connection and its credit.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class OwnerTokenTest : IClassFixture<LpNetworkFixture>
{
    private readonly LpNetworkFixture fixture;

    public OwnerTokenTest(LpNetworkFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task ATokenIsValidOnlyForItsConnectionAndItsCredit()
    {
        using var connection = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        using var connection2 = await this.fixture.Client.Connect(this.fixture.ServerNode, Connection.ConnectMode.NoReuse);
        Assert.NotNull(connection);
        Assert.NotNull(connection2);

        var owner = SeedKey.NewSignature();
        var credit = new Credit(default, [SeedKey.NewSignature().GetSignaturePublicKey()]);
        foreach (var x in new[] { credit, null, })
        {
            var token = TinyhandSerializer.Deserialize<OwnerToken>(TinyhandSerializer.Serialize(OwnerToken.CreateAndSign(owner, connection, x)))!;
            Assert.Equal(owner.GetSignaturePublicKey(), token.PublicKey);
            Assert.Equal(x, token.Credit);
            Assert.True(connection.ValidateAndVerifyWithSalt(token));
            Assert.False(connection2.ValidateAndVerifyWithSalt(token));

            typeof(OwnerToken).GetProperty(nameof(OwnerToken.Credit))!.SetValue(token, new Credit(default, [owner.GetSignaturePublicKey()]));
            Assert.False(connection.ValidateAndVerifyWithSalt(token));
        }
    }
}
