// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="Credit"/> and <see cref="CreditIdentity"/>: the list of mergers, equality, the text and the maximum size. <see cref="CreditTest"/> tests the text of the types that contain a credit.
/// </summary>
public class CreditStructureTest
{
    [Fact]
    public void CreationRejectsTooFewOrTooManyMergers()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(Credit.TryCreate(default, [], out _));
        Assert.False(Credit.TryCreate(default, Enumerable.Repeat(key, LpConstants.MaxMergers + 1).ToArray(), out _));
        Assert.True(Credit.TryCreate(default, [key], out var credit));
        Assert.Equal(1, credit.MergerCount);
        Assert.Equal(key, credit.PrimaryMerger);

        Assert.Throws<ArgumentOutOfRangeException>(() => new Credit(default, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Credit(default, Enumerable.Repeat(key, LpConstants.MaxMergers + 1).ToArray()));
    }

    [Fact]
    public void TheDefaultCreditHasNoMergerAndDoesNotValidate()
    {
        Assert.Equal(0, Credit.Default.MergerCount);
        Assert.False(Credit.Default.Validate());
        Assert.Equal(default, Credit.Default.PrimaryMerger);
        Assert.Equal(default, Credit.Default.GetMerger(0));
        Assert.Equal(default, Credit.Default.GetMerger(byte.MaxValue));
    }

    [Fact]
    public void TheMaximumBinarySizeIsTheSizeOfTheLargestCredit()
    {
        Assert.NotEqual(0, Credit.MaxBinarySize);
        Assert.Equal(TinyhandSerializer.SerializeObject(Credit.Max).Length, Credit.MaxBinarySize);

        var keys = Enumerable.Range(0, LpConstants.MaxMergers).Select(_ => SeedKey.NewSignature().GetSignaturePublicKey()).ToArray();
        var credit = new CreditIdentity(default, keys[0], keys).ToCredit();
        Assert.InRange(TinyhandSerializer.SerializeObject(credit).Length, 1, Credit.MaxBinarySize);
    }

    [Fact]
    public void GetMergerIndexReportsThePositionOfEachMerger()
    {
        var keys = Enumerable.Range(0, LpConstants.MaxMergers)
            .Select(_ => SeedKey.NewSignature().GetSignaturePublicKey())
            .ToArray();
        var absent = SeedKey.NewSignature().GetSignaturePublicKey();

        for (var count = 1; count <= LpConstants.MaxMergers; count++)
        {
            var credit = new Credit(default, keys.Take(count).ToArray());
            Assert.True(credit.Validate());
            for (var i = 0; i < count; i++)
            {
                var key = keys[i];
                Assert.Equal(i, credit.GetMergerIndex(ref key));
                Assert.Equal(key, credit.GetMerger((byte)i));
            }

            for (var i = count; i < LpConstants.MaxMergers; i++)
            {
                var key = keys[i];
                Assert.Equal(-1, credit.GetMergerIndex(ref key));
            }

            Assert.Equal(-1, credit.GetMergerIndex(ref absent));

            // An out-of-range index falls back to the primary merger.
            Assert.Equal(credit.PrimaryMerger, credit.GetMerger(byte.MaxValue));
        }
    }

    [Fact]
    public void GetMergerIndexReturnsMinusOneForACreditWithoutMergers()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.Equal(-1, Credit.Default.GetMergerIndex(ref key));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void StringConversionRoundTripsForEveryMergerCount(int mergerCount)
    {
        var keys = Enumerable.Range(0, mergerCount)
            .Select(_ => SeedKey.NewSignature().GetSignaturePublicKey())
            .ToArray();
        var credit = new Credit(default, keys);

        var text = credit.ToString();
        Assert.True(Credit.TryParse(text, out var parsed, out var read));
        Assert.Equal(text.Length, read);
        Assert.True(credit.Equals(parsed));
        Assert.Equal(credit.GetHashCode(), parsed.GetHashCode());

        var destination = new char[credit.GetStringLength()];
        Assert.True(credit.TryFormat(destination, out var written));
        Assert.Equal(text.Length, written);
        Assert.Equal(text, new string(destination, 0, written));
    }

    [Fact]
    public void FormattingFailsInsteadOfOverrunningAShortBuffer()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new Credit(default, [key]);
        var length = credit.GetStringLength();

        Assert.False(credit.TryFormat(Span<char>.Empty, out var written));
        Assert.Equal(0, written);

        var text = credit.ToString();
        Assert.True(length >= text.Length);
        Assert.False(credit.TryFormat(new char[text.Length - 1], out written));
        Assert.Equal(0, written);
    }

    [Theory]
    [InlineData("")]
    [InlineData("@")]
    [InlineData("Originator/Merger")]
    [InlineData("@Originator")]
    [InlineData("@{0}")]
    [InlineData("@{0}+{1}")]
    [InlineData("@{0}/x")]
    [InlineData("@{0}/{1}/{1}")]
    [InlineData("@{0}/{1}+")]
    [InlineData("@{0}/{1}+x")]
    [InlineData("@{0}/{1}+{1}/{1}")]
    [InlineData("@{0}/{1}+{1}+x")]
    [InlineData("@{0}/{1}+{1}+{1}+{1}")] // More than LpConstants.MaxMergers
    public void MalformedTextIsRejected(string text)
    {// {0} is a valid identifier, and {1} is a valid merger.
        Assert.False(Credit.TryParse(string.Format(text, LpConstants.LpIdentifier, LpConstants.LpPublicKey), out var credit, out _));
        Assert.Null(credit);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryMergerMustBeValid(int mergerCount)
    {
        var keys = Enumerable.Repeat(SeedKey.NewSignature().GetSignaturePublicKey(), mergerCount).ToArray();
        for (var i = 0; i < mergerCount; i++)
        {
            Assert.True(new Credit(default, keys).Validate());
            var invalidKeys = keys.ToArray();
            invalidKeys[i] = default;
            Assert.False(new Credit(default, invalidKeys).Validate());
        }
    }

    [Fact]
    public void EqualityDistinguishesIdentifiersAndMergerLists()
    {
        var key1 = SeedKey.NewSignature().GetSignaturePublicKey();
        var key2 = SeedKey.NewSignature().GetSignaturePublicKey();

        var credit = new Credit(default, [key1]);
        Assert.False(credit.Equals(null));
        Assert.True(credit.Equals(new Credit(default, [key1])));
        Assert.False(credit.Equals(new Credit(default, [key2])));
        Assert.False(credit.Equals(new Credit(default, [key1, key2])));
        Assert.False(credit.Equals(new CreditIdentity(default, key2, [key1]).ToCredit())); // The same merger, but another identifier.
    }

    [Fact]
    public void CreditIdentityValidatesItsMergerList()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(new CreditIdentity(default, key, []).Validate());
        Assert.False(new CreditIdentity(default, default, [key]).Validate());
        Assert.False(new CreditIdentity(default, key, [default]).Validate());

        var identity = new CreditIdentity(default, key, [key]);
        Assert.True(identity.Validate());
        Assert.NotNull(identity.ToCredit());
        Assert.Null(new CreditIdentity(default, key, []).ToCredit());
    }

    [Theory]
    [InlineData(LpConstants.MaxMergers, true)]
    [InlineData(LpConstants.MaxMergers + 1, false)]
    public void AReceivedIdentityWithTooManyMergersIsInvalid(int mergerCount, bool expected)
    {// Deserialization does not apply the limit.
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        byte[] data =
        [
            0x94, // [SourceIdentifier, Originator, nil, Mergers]
            .. TinyhandSerializer.Serialize(LpConstants.LpIdentifier),
            .. TinyhandSerializer.Serialize(key),
            0xc0,
            .. TinyhandSerializer.Serialize(Enumerable.Repeat(key, mergerCount).ToArray()),
        ];

        var identity = TinyhandSerializer.Deserialize<CreditIdentity>(data)!;
        Assert.Equal(mergerCount, identity.Mergers.Length);
        Assert.Equal(expected, identity.Validate());
        Assert.Equal(expected, identity.ToCredit() is not null);
    }

    [Fact]
    public void CreditIdentitiesAreComparedByContent()
    {
        var key1 = SeedKey.NewSignature().GetSignaturePublicKey();
        var key2 = SeedKey.NewSignature().GetSignaturePublicKey();
        var identity = new CreditIdentity(LpConstants.LpIdentifier, key1, [key1, key2]);

        foreach (var x in new[]
        {
            new CreditIdentity(LpConstants.LpIdentifier, key1, [key1, key2]),
            TinyhandSerializer.CloneObject(identity)!,
            TinyhandSerializer.Deserialize<CreditIdentity>(TinyhandSerializer.Serialize(identity))!,
        })
        {
            Assert.True(identity == x);
            Assert.True(identity.Equals(x));
            Assert.True(((Identity)identity).Equals(x));
            Assert.True(identity.Equals((object)x));
            Assert.Equal(identity.GetHashCode(), x.GetHashCode());
            Assert.Equal(identity.GetIdentifier(), x.GetIdentifier());
        }

        foreach (var x in new[]
        {
            new CreditIdentity(default, key1, [key1, key2]),
            new CreditIdentity(LpConstants.LpIdentifier, key2, [key1, key2]),
            new CreditIdentity(LpConstants.LpIdentifier, key1, [key2, key1]),
            new CreditIdentity(LpConstants.LpIdentifier, key1, [key1]),
            new CreditIdentity(LpConstants.LpIdentifier, key1, []),
        })
        {
            Assert.True(identity != x);
            Assert.False(identity.Equals((object)x));
            Assert.NotEqual(identity.GetIdentifier(), x.GetIdentifier());
        }
    }

    [Fact]
    public void CreditIdentityDescriptionIsBalanced()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var text = new CreditIdentity(default, key, [key]).ToString();
        Assert.Equal(text.Count(x => x == '{'), text.Count(x => x == '}'));
    }
}
