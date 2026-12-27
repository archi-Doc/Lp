// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using System.Xml.Linq;
using CrystalData;
using Lp;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpService"/>: an authority with a point and a credit is parsed from text, and a failure of the parser or of a connection is reported with its reason.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class LpServiceTest : IClassFixture<LpFixture>
{
    private readonly string testAuthorityName = Guid.NewGuid().ToString("N");
    private readonly IServiceProvider serviceProvider;
    private readonly Authority authority;

    public LpServiceTest(LpFixture fixture)
    {
        this.serviceProvider = fixture.ServiceProvider;

        var authorityControl = this.serviceProvider.GetRequiredService<AuthorityControl>();
        this.authority = new Authority(default, AuthorityLifecycle.Application, 0);
        authorityControl.NewAuthority(this.testAuthorityName, string.Empty, this.authority);
    }

    [Fact]
    public async Task MalformedPointsAreRejectedInsteadOfSilentlyBecomingZero()
    {
        var service = this.serviceProvider.GetRequiredService<LpService>();
        var seed = SeedKey.NewSignature();
        foreach (var source in new[] { seed.UnsafeToString(), this.testAuthorityName })
        {
            foreach (var point in new[] { string.Empty, "abc", "9223372036854775808", "1#2" })
            {
                var result = await service.ParseAuthorityAndCredit($"{source}#{point}{LpConstants.LpCredit}", TestContext.Current.CancellationToken);
                Assert.False(result.IsSuccess);
                Assert.Equal(LpService.ParseResultCode.InvalidFormat, result.Code);
            }
        }

        Assert.Null(service.ResolveMerger(Credit.Default));
    }

    [Fact]
    public async Task OnlyAnUnknownAuthorityIsReportedAsNotFound()
    {
        var service = this.serviceProvider.GetRequiredService<LpService>();
        Assert.Equal(LpService.ParseResultCode.InvalidFormat, (await service.ParseAuthorityAndCredit(this.testAuthorityName, TestContext.Current.CancellationToken)).Code); // The credit is missing.
        Assert.Equal(LpService.ParseResultCode.InvalidAuthority, (await service.ParseAuthorityAndCredit("unknown" + LpConstants.LpCredit, TestContext.Current.CancellationToken)).Code);
    }

    [Theory]
    [InlineData("!!!abc!!!@", LpService.ParseResultCode.InvalidSeedKey)]
    [InlineData("", LpService.ParseResultCode.InvalidFormat)]
    [InlineData("(abc)@", LpService.ParseResultCode.InvalidFormat)] // A public key instead of a private key
    [InlineData("{0}@abc", LpService.ParseResultCode.InvalidCredit)]
    public async Task TheUserReadsWhichPartIsInvalid(string source, LpService.ParseResultCode expected)
    {
        var service = this.serviceProvider.GetRequiredService<LpService>();
        var result = await service.ParseAuthorityAndCredit(string.Format(source, SeedKey.NewSignature().UnsafeToString()), TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.Code);
        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task TheNameOfARoleIsTheCodeOfItsKey()
    {
        var merger = this.serviceProvider.GetRequiredService<Merger>();
        var relayMerger = this.serviceProvider.GetRequiredService<RelayMerger>();
        var linker = this.serviceProvider.GetRequiredService<Linker>();
        var service = this.serviceProvider.GetRequiredService<LpService>();
        string[] codes = ["merger", "RelayMerger", "LINKER"];
        foreach (var x in codes)
        {// This node does not have the role.
            Assert.Null(await service.GetSeedKeyFromCode(x, TestContext.Current.CancellationToken));
        }

        var crystalControl = this.serviceProvider.GetRequiredService<CrystalControl>();
        merger.Initialize(crystalControl, SeedKey.NewSignature());
        relayMerger.Initialize(crystalControl, SeedKey.NewSignature());
        linker.Initialize(crystalControl, SeedKey.NewSignature());
        var keys = new List<SeedKey?>();
        foreach (var x in codes)
        {
            keys.Add(await service.GetSeedKeyFromCode(x, TestContext.Current.CancellationToken));
        }

        Assert.Equal([merger.SeedKey, relayMerger.SeedKey, linker.SeedKey], keys);
    }

    [Fact]
    public void EveryFailureOfTheParserHasItsOwnText()
    {
        var texts = Enum.GetValues<LpService.ParseResultCode>().Where(x => x != LpService.ParseResultCode.Success).Select(x => HashedString.FromEnum(x)).ToArray();
        Assert.All(texts, x => Assert.NotEmpty(x));
        Assert.DoesNotContain(HashedString.NotFoundMessage, texts);
        Assert.Distinct(texts);
    }

    [Fact]
    public async Task AFailedConnectionToAMergerIsNotReportedAsAMissingNetwork()
    {// The network of the fixture is inactive, so nothing is sent.
        var ui = new ScriptedUserInterfaceService();
        var seedKey = SeedKey.NewSignature();
        var node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_000), Alternative.PublicKey);
        var credentialEvidence = new CredentialEvidence(new(seedKey.GetSignaturePublicKey(), CredentialKind.Merger, new MergerState() { NetNode = node, }));
        var service = ActivatorUtilities.CreateInstance<LpService>(this.serviceProvider, ui);
        using var result = await service.ConnectAndAuthenticate<IMergerService>(credentialEvidence, seedKey, default, TestContext.Current.CancellationToken);
        Assert.Equal(NetResult.Timeout, result.Result); // Not NoNetwork: the user would read that there is no network.
        Assert.Equal(HashedString.Get(Hashed.Error.Connect, node.ToString()), Assert.Single(ui.Lines));
    }

    [Fact]
    public async Task TheTestKeyCanBeFollowedByACredit()
    {
        var service = this.serviceProvider.GetRequiredService<LpService>();
        var result = await service.ParseAuthorityAndCredit($"{LpConstants.TestSecretKeyString}{LpConstants.LpCredit}", TestContext.Current.CancellationToken);
        Assert.Equal(LpService.ParseResultCode.Success, result.Code);
        Assert.Equal(LpConstants.TestSeedKey, result.SeedKey);
        Assert.Equal(LpConstants.TestSecretKeyString, LpConstants.TestSeedKey.UnsafeToString());
    }

    [Fact]
    public async Task Test1()
    {
        var lpService = this.serviceProvider.GetRequiredService<LpService>();

        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var mergerSeedKey = SeedKey.NewSignature();
        var mergerPublicKey = mergerSeedKey.GetSignaturePublicKey();
        var identity = new CreditIdentity(default, publicKey, [mergerPublicKey]);
        var identifier = identity.GetIdentifier();

        var st = $"{seedKey.UnsafeToString()}@{identifier}/{mergerPublicKey}";
        var r = await lpService.ParseAuthorityAndCredit(st, TestContext.Current.CancellationToken);
        r.IsSuccess.IsTrue();
        seedKey.Equals(r.SeedKey).IsTrue();
        r.Credit!.Identifier.Equals(identifier).IsTrue();
        r.Credit!.Mergers.SequenceEqual([mergerPublicKey]).IsTrue();

        st = $"{seedKey.UnsafeToString()}#999@{identifier}/{mergerPublicKey}";
        r = await lpService.ParseAuthorityAndCredit(st, TestContext.Current.CancellationToken);
        r.IsSuccess.IsTrue();
        seedKey.Equals(r.SeedKey).IsTrue();
        r.Point.Is(999);
        r.Credit!.Identifier.Equals(identifier).IsTrue();
        r.Credit!.Mergers.SequenceEqual([mergerPublicKey]).IsTrue();

        st = $"{seedKey.UnsafeToString()}#111@{LpConstants.LpAlias}/{LpConstants.LpKeyAlias}";
        r = await lpService.ParseAuthorityAndCredit(st, TestContext.Current.CancellationToken);
        r.IsSuccess.IsTrue();
        seedKey.Equals(r.SeedKey).IsTrue();
        r.Point.Is(111);
        r.Credit!.Identifier.Equals(LpConstants.LpIdentifier).IsTrue();
        r.Credit!.Mergers.SequenceEqual([LpConstants.LpPublicKey]).IsTrue();

        st = $"{this.testAuthorityName}#222@{LpConstants.LpAlias}/{LpConstants.LpKeyAlias}";
        r = await lpService.ParseAuthorityAndCredit(st, TestContext.Current.CancellationToken);
        r.IsSuccess.IsTrue();
        this.authority.GetSeedKey(LpConstants.LpCredit).Equals(r.SeedKey).IsTrue();
        r.Point.Is(222);
        r.Credit!.Identifier.Equals(LpConstants.LpIdentifier).IsTrue();
        r.Credit!.Mergers.SequenceEqual([LpConstants.LpPublicKey]).IsTrue();
    }
}
