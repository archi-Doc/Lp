// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests the text of <see cref="Credit"/>, <see cref="Value"/>, <see cref="CodeAndCredit"/> and <see cref="CryptoOwnership"/>: formatting, parsing, white space and aliases.
/// </summary>
public class CreditTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(111)]
    [InlineData(-111)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void ValueFormatsIntoAnExactlySizedBuffer(long point)
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var value = new Value(key, point, new Credit(default, [key]));
        var expected = value.ToString();
        var destination = new char[expected.Length];
        Assert.True(value.TryFormat(destination, out var written));
        Assert.Equal(expected.Length, written);
        Assert.Equal(expected, new string(destination));
        Assert.False(value.TryFormat(destination.AsSpan(1), out written));
        Assert.Equal(0, written);
        Assert.False(value.TryFormat(Span<char>.Empty, out written));
        Assert.Equal(0, written);
    }

    [Fact]
    public void TestCodeAndCredit()
    {
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var creditIdentity = new CreditIdentity(default, publicKey, [publicKey]);
        Credit.TryCreate(creditIdentity, out var credit).IsTrue();

        var code = "Code";
        var st = $"{code}{credit!.ToString()}";
        var codeAndCredit = new CodeAndCredit(code, credit!);
        codeAndCredit.Validate().IsTrue();
        codeAndCredit.Code.Is(code);
        codeAndCredit.Credit.Is(credit);
        codeAndCredit.ConvertToString().Is(st);
        CodeAndCredit.TryParse(st, out var codeAndCredit2, out var read).IsTrue();
        codeAndCredit2!.Equals(codeAndCredit).IsTrue();

        code = seedKey.UnsafeToString();
        st = $"{code}{credit!.ToString()}";
        codeAndCredit = new CodeAndCredit(code, credit!);
        codeAndCredit.Validate().IsTrue();
        codeAndCredit.Code.Is(code);
        codeAndCredit.Credit.Is(credit);
        codeAndCredit.ConvertToString().Is(st);
        CodeAndCredit.TryParse(st, out codeAndCredit2, out read).IsTrue();
        codeAndCredit2!.Equals(codeAndCredit).IsTrue();
    }

    [Fact]
    public void Test1()
    {
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var creditIdentity = new CreditIdentity(default, publicKey, [publicKey]);
        Credit.TryCreate(creditIdentity, out var credit).IsTrue();

        var st = credit!.ToString();
        Credit.TryParse(st, out var credit2, out var read).IsTrue();
        credit.Equals(credit2).IsTrue();
        read.Is(st.Length);

        Value.TryCreate(publicKey, 111, credit, out var value).IsTrue();
        st = value!.ToString();
        Value.TryParse(st, out var value2, out read).IsTrue();
        value.Equals(value2).IsTrue();
        read.Is(st.Length);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    [InlineData(0, 2)]
    [InlineData(2, 3)]
    public void TheNumberOfReadCharactersIncludesTheLeadingWhiteSpace(int leading, int trailing)
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new Credit(default, [publicKey]);
        Check(credit);
        Check(new Value(publicKey, 111, credit));
        Check(new CodeAndCredit("Code", credit));

        void Check<T>(T value)
            where T : class, IStringConvertible<T>, IEquatable<T>
        {
            var text = value.ConvertToString();
            Assert.True(T.TryParse(new string(' ', leading) + text + new string(' ', trailing), out var parsed, out var read));
            Assert.Equal(leading + text.Length, read);
            if (typeof(T) != typeof(CodeAndCredit))
            {// The white-space belongs to the code.
                Assert.True(value.Equals(parsed));
            }
        }
    }

    [Fact]
    public void WhiteSpaceBetweenTheKeyAndTheCreditIsCounted()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var ownership = new CryptoOwnership(new CryptoKey(ref publicKey, false), new Credit(default, [publicKey]));
        var text = $"{ownership.Owner.ConvertToString()}  {ownership.Credit}";
        Assert.True(CryptoOwnership.TryParse(text, out var parsed, out var read));
        Assert.Equal(text.Length, read);
        Assert.True(ownership.Equals(parsed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void WhiteSpaceIsNeitherACreditNorAValue(string text)
    {
        Assert.False(Credit.TryParse(text, out _, out _));
        Assert.False(Value.TryParse(text, out _, out _));
    }

    [Fact]
    public void AValueIsParsedOnlyIfTheWholeOwnerIsValid()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new Credit(default, [publicKey]);
        Value.TryCreate(publicKey, 111, credit, out var value).IsTrue();

        var st = value!.ToString();
        Value.TryParse(st.Insert(st.IndexOf(LpConstants.PointSymbol), "x"), out _, out _).IsFalse();

        // A value formatted with aliases is parsed with the same options.
        var alias = "V" + Guid.NewGuid().ToString("N").Substring(0, 12);
        Alias.Instance.Add(alias, publicKey);
        try
        {
            st = value.ToString(Alias.Instance);
            st.StartsWith(alias + LpConstants.PointSymbol).IsTrue();
            Value.TryParse(st, out var value2, out var read, Alias.Instance).IsTrue();
            value.Equals(value2).IsTrue();
            read.Is(st.Length);
        }
        finally
        {
            Alias.Instance.Remove(publicKey);
        }
    }
}
