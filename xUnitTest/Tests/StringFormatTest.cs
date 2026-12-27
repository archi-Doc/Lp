// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <c>TryFormat()</c> of the credits, values and keys of T3cs: a buffer with the length of the text is accepted, and a shorter one is refused.
/// </summary>
public class StringFormatTest
{// GetStringLength() is a sufficient length, but the text may be shorter: a default identifier is one character, and a key may have an alias.
    [Fact]
    public void ABufferWithTheExactLengthIsAccepted()
    {
        var seedKey = SeedKey.NewSignature();
        var publicKey = seedKey.GetSignaturePublicKey();
        var mergerKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var credit = new Credit(default, [publicKey, publicKey]);

        Check(credit);
        Check(new Value(publicKey, 123, credit));
        Check(new CodeAndCredit("Code", credit));
        foreach (var key in new CryptoKey[] { new(ref publicKey, false), new(ref publicKey, true), new(seedKey, ref mergerKey, false), new(seedKey, ref mergerKey, true), })
        {
            Check(key);
            Check(new CryptoOwnership(key, credit));
        }
    }

    [Fact]
    public void ABufferWithTheExactLengthIsAcceptedForAnAlias()
    {
        var publicKey = SeedKey.NewSignature().GetSignaturePublicKey();
        Alias.Instance.Add("FormatAlias", publicKey);
        try
        {
            var key = new CryptoKey(ref publicKey, true);
            Assert.Contains("FormatAlias", key.ConvertToString(Alias.Instance));
            Check(key, Alias.Instance);
            Check(new CryptoOwnership(key, new CreditIdentity(default, publicKey, [publicKey]).ToCredit()!), Alias.Instance); // Netsphere needs the full length to write a default identifier.
        }
        finally
        {
            Alias.Instance.Remove(publicKey);
        }
    }

    private static void Check<T>(T value, IConversionOptions? conversionOptions = default)
        where T : IStringConvertible<T>
    {
        var text = value.ConvertToString(conversionOptions);
        Assert.NotEmpty(text);

        var buffer = new char[text.Length];
        Assert.True(value.TryFormat(buffer, out var written, conversionOptions));
        Assert.Equal(text, new string(buffer, 0, written));

        for (var i = 0; i < text.Length; i++)
        {// Too short: neither an exception nor a partial success.
            Assert.False(value.TryFormat(buffer.AsSpan(0, i), out var partial, conversionOptions));
            Assert.Equal(0, partial);
        }
    }
}
