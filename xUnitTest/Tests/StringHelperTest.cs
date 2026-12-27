// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Buffers;
using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="StringHelper"/>: prefixes, lists of mergers, quotes, control characters, and the text format of objects.
/// </summary>
public class StringHelperTest
{
    private const string Control = "\u0001";

    [Fact]
    public void AppendPrefixReturnsNothingForAnEmptyMessage()
    {
        var (rent, length) = StringHelper.AppendPrefix("> ", string.Empty);
        Assert.Equal(0, length);
        Assert.Empty(rent);
    }

    [Theory]
    [InlineData("abc", "> abc")]
    [InlineData("a\nb", "> a\n> b")]
    [InlineData("a\r\nb", "> a\n> b")]
    [InlineData("a\n", "> a\n> ")]
    public void AppendPrefixPrefixesEveryLineAndDropsCarriageReturns(string message, string expected)
    {
        var (rent, length) = StringHelper.AppendPrefix("> ", message);
        try
        {
            Assert.Equal(expected, new string(rent, 0, length));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(rent);
        }
    }

    [Fact]
    public void MergerStringUsesTheSeparatorSymbolBetweenMergers()
    {
        var merger1 = SeedKey.NewSignature().GetSignaturePublicKey();
        var merger2 = SeedKey.NewSignature().GetSignaturePublicKey();

        Assert.Equal($"/{merger1}", new[] { merger1 }.ToMergerString(default));
        Assert.Equal($"/{merger1}+{merger2}", new[] { merger1, merger2 }.ToMergerString(default));
        Assert.Equal(string.Empty, Array.Empty<SignaturePublicKey>().ToMergerString(default));
    }

    [Fact]
    public void MergerStringRefusesMoreMergersThanTheStackBufferHolds()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var tooMany = Enumerable.Repeat(key, LpConstants.MaxMergers + 1).ToArray();
        Assert.Equal(string.Empty, tooMany.ToMergerString(default));
    }

    [Theory]
    [InlineData("'quoted'", "quoted")]
    [InlineData("''", "")]
    [InlineData("'", "'")]
    [InlineData("unquoted", "unquoted")]
    [InlineData("'mismatched", "'mismatched")]
    public void UnwrapQuoteRemovesOnlyAMatchingPairOfSingleQuotes(string input, string expected)
        => Assert.Equal(expected, input.UnwrapQuote());

    [Theory]
    [InlineData("", "")]
    [InlineData("plain", "plain")]
    [InlineData("  padded  ", "padded")]
    [InlineData("   ", "")]
    [InlineData("ab", "ab")]
    [InlineData(" a", "a")]
    [InlineData("a ", "a")]
    [InlineData("a\tb", "ab")]
    [InlineData("a\u0001b", "ab")]
    [InlineData(" a\u0001b ", "ab")]
    [InlineData("\u0001ab", "ab")]
    [InlineData("ab\u0001", "ab")]
    [InlineData("\u0001", "")]
    public void CleanupInputTrimsWhitespaceAndDropsControlCharacters(string input, string expected)
        => Assert.Equal(expected, input.CleanupInput());

    [Fact]
    public void CleanupInputReturnsTheSameInstanceWhenNothingChanges()
    {
        var input = "nothing to clean";
        Assert.Same(input, input.CleanupInput());

        var large = new string('x', 1024);
        Assert.Same(large, large.CleanupInput());
    }

    [Fact]
    public void CleanupInputHandlesInputsLargerThanTheStackBuffer()
    {
        // The implementation switches strategy above 256 characters.
        var withControl = "  " + new string('x', 600) + Control + new string('y', 600) + "  ";
        Assert.Equal(new string('x', 600) + new string('y', 600), withControl.CleanupInput());

        var trimmedOnly = "  " + new string('x', 600) + "  ";
        Assert.Equal(new string('x', 600), trimmedOnly.CleanupInput());
    }

    [Fact]
    public void ShortAndLongInputsAreCleanedByTheSameRules()
    {
        var padding = new string('a', 300);
        Assert.Equal("bc", (" b" + Control + "c ").CleanupInput());
        Assert.Equal(padding + "bc", (" " + padding + "b" + Control + "c ").CleanupInput());
    }

    [Fact]
    public void SerializeRoundTripsThroughTheStrictStringFormat()
    {
        var assignment = new DomainAssignment("name", "code", CertificateProof.UnsafeConstructor());
        var text = StringHelper.SerializeToString(assignment);
        var restored = StringHelper.DeserializeFromString<DomainAssignment>(text);
        Assert.NotNull(restored);
        Assert.Equal("name", restored.Name);
        Assert.Equal("code", restored.Code);
    }

    [Fact]
    public void MalformedTextDeserializesToNullInsteadOfThrowing()
        => Assert.Null(StringHelper.DeserializeFromString<DomainAssignment>("{ this is not tinyhand"));

    [Fact]
    public void AnIdentityWithAnInvalidValueIsNotReplacedByAnotherIdentity()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var identity = new CreditIdentity(LpConstants.LpIdentifier, publicKey, [publicKey]);
        var text = StringHelper.SerializeToString(identity);
        Assert.Equal(identity, StringHelper.DeserializeFromString<CreditIdentity>(text));

        var identifier = LpConstants.LpIdentifier.ToString();
        Assert.Contains(identifier, text);
        var last = identifier[^1] == 'A' ? 'B' : 'A';
        foreach (var x in new[] { identifier[..^1] + last, identifier[..^1], identifier[1..], identifier + "A", "LpId", "x", string.Empty, })
        {
            Assert.Null(StringHelper.DeserializeFromString<CreditIdentity>(text.Replace(identifier, x)));
        }

        foreach (var x in new[] { publicKey.ToString()[..^2] + ")", "LpKey", "x", string.Empty, })
        {
            Assert.Null(StringHelper.DeserializeFromString<CreditIdentity>(text.Replace(publicKey.ToString(), x)));
        }

        // The default identifier has a text of its own.
        identity = identity with { SourceIdentifier = default };
        text = StringHelper.SerializeToString(identity);
        Assert.Contains("\"*\"", text);
        Assert.Equal(identity, StringHelper.DeserializeFromString<CreditIdentity>(text));
    }

    [Fact]
    public void ProofsRoundTripThroughTheText()
    {
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var identity = new CreditIdentity(default, publicKey, [publicKey, publicKey]);
        var value = new Value(publicKey, 1, identity.ToCredit()!);
        foreach (var linker in new[] { publicKey, default })
        {
            foreach (var destination in new Identity?[] { identity, null })
            {
                var proof = new EvolProof(linker, value, value, destination);
                Check(proof);
                Assert.True(seedKey.TrySign(proof, 60));
                Check(proof);
            }
        }

        static void Check(EvolProof proof)
        {
            var restored = StringHelper.DeserializeFromString<EvolProof>(StringHelper.SerializeToString(proof));
            Assert.NotNull(restored);
            Assert.True(new Contract(proof).Equals(new Contract(restored)));
        }
    }
}
