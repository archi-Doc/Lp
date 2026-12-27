// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using ValueLink;
using ValueLink.Integrality;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="CredentialProof"/>: a credential needs a public node and a name, and only a newer proof replaces a stored one.
/// </summary>
[Collection(LpFixtureCollection.Name)] // Other classes of the collection set NetAddress.SkipValidation, which accepts private addresses in the whole process.
public class CredentialProofTest
{
    [Theory]
    [InlineData("8.8.8.8", "2001:4860:4860::8888", "Name_1", true)]
    [InlineData(null, null, "Name_1", false)] // No node
    [InlineData("8.8.8.8", "::", "Name_1", false)] // Both protocols are required.
    [InlineData("0.0.0.0", "2001:4860:4860::8888", "Name_1", false)]
    [InlineData("192.168.0.1", "2001:4860:4860::8888", "Name_1", false)] // Not public
    [InlineData("8.8.8.8", "2001:4860:4860::8888", "", false)]
    [InlineData("8.8.8.8", "2001:4860:4860::8888", "Name 1", false)] // The name is used as an alias.
    [InlineData("8.8.8.8", "2001:4860:4860::8888", "1Name", false)]
    public void ACredentialNeedsAPublicNodeAndAName(string? address4, string? address6, string name, bool expected)
    {
        var state = new MergerState() { Name = name, };
        if (address4 is not null && address6 is not null)
        {
            state.NetNode = new(new NetAddress(IPAddress.Parse(address4), IPAddress.Parse(address6), 50_000), Alternative.PublicKey);
        }

        var key = SeedKey.NewSignature();
        Assert.Equal(expected, state.IsValid);
        Assert.Equal(expected, key.TrySignAndValidate(new CredentialProof(key.GetSignaturePublicKey(), CredentialKind.Merger, state), 60));
    }

    [Fact]
    public void OnlyANewerProofReplacesAStoredProof()
    {
        var goshujin = new CredentialProof.GoshujinClass();
        CheckReplacement(CredentialProof.Integrality.Default, goshujin, goshujin.GetArray, publicKey => new CredentialProof(publicKey, CredentialKind.Merger, CreateState("Name")));
    }

    internal static MergerState CreateState(string name)
        => new() { NetNode = new(new NetAddress(IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2001:4860:4860::8888"), 50_000), Alternative.PublicKey), Name = name, };

    internal static void CheckReplacement<TGoshujin, TProof>(Integrality<TGoshujin, TProof> integrality, TGoshujin goshujin, Func<TProof[]> getArray, Func<SignaturePublicKey, TProof> create)
        where TGoshujin : class, IGoshujin, IIntegralityGoshujin
        where TProof : Proof, ITinyhandSerializable<TProof>, IIntegralityObject
    {
        var key = SeedKey.NewSignature();
        var older = create(key.GetSignaturePublicKey());
        var newer = create(key.GetSignaturePublicKey());
        Assert.Equal(IntegralityResult.InvalidData, integrality.IntegrateObject(goshujin, older)); // Not signed
        Assert.Empty(getArray());

        Assert.True(key.TrySign(older, 60));
        do
        {
            Assert.True(key.TrySign(newer, 60));
        }
        while (newer.SignedMics <= older.SignedMics);

        Assert.Equal(IntegralityResult.Success, integrality.IntegrateObject(goshujin, older));
        Assert.Equal(IntegralityResult.Success, integrality.IntegrateObject(goshujin, newer));
        Assert.Same(newer, Assert.Single(getArray()));

        Assert.Equal(IntegralityResult.InvalidData, integrality.IntegrateObject(goshujin, older));
        Assert.Same(newer, Assert.Single(getArray()));
    }
}
