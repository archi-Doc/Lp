// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="CryptoKey"/> and <see cref="CryptoOwnership"/>: encryption, decryption, the text and binary formats, and the rejection of malformed keys.
/// </summary>
public class CryptoKeyTest
{
    [Theory]
    [InlineData("()x")]
    [InlineData("(")]
    [InlineData("(:)")]
    [InlineData("(!)")]
    [InlineData("not a key")]
    public void MalformedKeysDoNotThrow(string text)
    {
        Assert.False(CryptoKey.TryParse(text, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnershipRoundTripsWithTrailingCredit(bool encrypted)
    {
        var original = SeedKey.NewSignature();
        var publicKey = original.GetSignaturePublicKey();
        var mergerKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var key = encrypted ? new CryptoKey(original, ref mergerKey, true) : new CryptoKey(ref publicKey, true);
        var credit = new Credit(default, [publicKey, publicKey, publicKey]);
        var ownership = new CryptoOwnership(key, credit);
        var text = ownership.ToString();
        Assert.True(CryptoOwnership.TryParse(text, out var parsed, out var read));
        Assert.Equal(text.Length, read);
        Assert.Equal(ownership, parsed);
        Assert.True(CryptoKey.TryParse(text, out var parsedKey, out read));
        Assert.Equal(key.ToString().Length, read);
        Assert.Equal(key, parsedKey);
    }

    [Fact]
    public void Test1()
    {
        var originalKey = SeedKey.NewSignature();
        var mergerKey = SeedKey.NewEncryption();
        var originalPublicKey = originalKey.GetSignaturePublicKey();
        var mergerPublicKey = mergerKey.GetEncryptionPublicKey();

        var cryptoKey = new CryptoKey(ref originalPublicKey, false);
        cryptoKey.SubKey.Is(0u);
        cryptoKey.ValidateSubKey().IsTrue();
        cryptoKey.TryGetPublicKey(out var publicKey).IsTrue();
        publicKey.Is(originalPublicKey);

        cryptoKey = new CryptoKey(ref originalPublicKey, true);
        cryptoKey.SubKey.IsNot(0u);
        cryptoKey.ValidateSubKey().IsTrue();
        cryptoKey.TryGetPublicKey(out publicKey).IsTrue();
        publicKey.Is(originalPublicKey);

        var encryptionPublicKey = mergerKey.GetEncryptionPublicKey();

        cryptoKey = new CryptoKey(originalKey, ref encryptionPublicKey, false);
        cryptoKey.SubKey.Is(0u);
        cryptoKey.ValidateSubKey().IsTrue();
        cryptoKey.TryGetPublicKey(out publicKey).IsFalse();
        cryptoKey.TryDecrypt(mergerKey).IsTrue();
        cryptoKey.TryGetPublicKey(out publicKey).IsTrue();
        publicKey.Is(originalPublicKey);

        cryptoKey.ClearDecrypted();
        cryptoKey.TryGetPublicKey(out publicKey).IsFalse();
        cryptoKey.TryDecrypt(originalKey, ref mergerPublicKey).IsTrue();
        cryptoKey.TryGetPublicKey(out publicKey).IsTrue();
        publicKey.Is(originalPublicKey);
    }

    [Fact]
    public void TestString()
    {
        var originalKey = SeedKey.NewSignature();
        var mergerKey = SeedKey.NewEncryption();
        var originalPublicKey = originalKey.GetSignaturePublicKey();
        var mergerPublicKey = mergerKey.GetEncryptionPublicKey();

        var cryptoKey = new CryptoKey(ref originalPublicKey, false);
        var st = cryptoKey.ToString();
        CryptoKey.TryParse(st, out var cryptoKey2, out _).IsTrue();
        cryptoKey2!.Equals(cryptoKey).IsTrue();

        cryptoKey = new CryptoKey(ref originalPublicKey, true);
        st = cryptoKey.ToString();
        CryptoKey.TryParse(st, out cryptoKey2, out _).IsTrue();
        cryptoKey2!.Equals(cryptoKey).IsTrue();

        cryptoKey = new CryptoKey(originalKey, ref mergerPublicKey, false);
        st = cryptoKey.ToString();
        CryptoKey.TryParse(st, out cryptoKey2, out _).IsTrue();
        cryptoKey2!.Equals(cryptoKey).IsTrue();

        cryptoKey = new CryptoKey(originalKey, ref mergerPublicKey, true);
        st = cryptoKey.ToString();
        CryptoKey.TryParse(st, out cryptoKey2, out _).IsTrue();
        cryptoKey2!.Equals(cryptoKey).IsTrue();
    }

    [Fact]
    public void TestInvalidString()
    {
        CryptoKey.TryParse("(3570670142!_X-juYNIBmIlFtzLi9zo5ij_JBGYFnAYsWASWh0FyVf8a1Im)", out var cryptoKey, out _).IsTrue();
        CryptoKey.TryParse("(3570670143!_X-juYNIBmIlFtzLi9zo5ij_JBGYFnAYsWASWh0FyVf8a1Im)", out cryptoKey, out _).IsFalse();
    }

    [Fact]
    public void TryDecryptReturnsFalseForAnotherKey()
    {
        var original = SeedKey.NewSignature();
        var merger = SeedKey.NewEncryption();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var key = new CryptoKey(original, ref mergerPublicKey);

        Assert.False(key.TryDecrypt(SeedKey.NewEncryption()));
        Assert.False(key.TryDecrypt(SeedKey.NewSignature(), ref mergerPublicKey));
        Assert.False(key.IsDecrypted);
        Assert.True(key.TryDecrypt(merger));
    }

    [Fact]
    public void AnEncryptedKeyIsNotEqualToTheRawKeyWithTheSameBytes()
    {
        var mergerPublicKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var key = new CryptoKey(SeedKey.NewSignature(), ref mergerPublicKey);
        var raw = key with { };
        Assert.Equal(key, raw);

        Encrypted(raw) = null;
        Assert.False(key.Equals(raw));
        Assert.False(raw.Equals(key));
    }

    [Fact]
    public void DecryptingAKeyWithAKnownPublicKeyKeepsIt()
    {
        var original = SeedKey.NewSignature();
        var publicKey = original.GetSignaturePublicKey();
        var merger = SeedKey.NewEncryption();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var decrypted = new CryptoKey(original, ref mergerPublicKey);
        Assert.True(decrypted.TryDecrypt(merger));
        foreach (var key in new[] { new CryptoKey(ref publicKey), decrypted, })
        {
            Assert.True(key.TryDecrypt(SeedKey.NewEncryption()));
            Assert.True(key.TryDecrypt(SeedKey.NewSignature(), ref mergerPublicKey));
            Assert.True(key.TryGetPublicKey(out var actual));
            Assert.Equal(publicKey, actual);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AKeyRoundTripsThroughBinaryData(bool encrypted, bool subKey)
    {
        var original = SeedKey.NewSignature();
        var merger = SeedKey.NewEncryption();
        var publicKey = original.GetSignaturePublicKey();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var key = encrypted ? new CryptoKey(original, ref mergerPublicKey, subKey) : new CryptoKey(ref publicKey, subKey);

        var restored = TinyhandSerializer.Deserialize<CryptoKey>(TinyhandSerializer.Serialize(key))!;
        Assert.Equal(key, restored);
        Assert.Equal(key.ToString(), restored.ToString());
        Assert.True(restored.TryDecrypt(merger));
        Assert.True(restored.TryGetPublicKey(out var restoredPublicKey));
        Assert.Equal(publicKey, restoredPublicKey);
    }

    [Fact]
    public void TryDecryptReturnsFalseForAnUnusablePublicKey()
    {// No key can be derived from a public key of zeros.
        var original = SeedKey.NewSignature();
        var merger = SeedKey.NewEncryption();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var defaultPublicKey = default(EncryptionPublicKey);

        Assert.True(CryptoKey.TryParse($"(:{new string('A', CryptoKey.EncryptedStringLength)})", out var key, out _));
        Assert.False(key.TryDecrypt(merger));
        Assert.False(key.TryDecrypt(original, ref mergerPublicKey));
        Assert.False(key.IsDecrypted);

        key = new CryptoKey(original, ref mergerPublicKey);
        Assert.False(key.TryDecrypt(original, ref defaultPublicKey));
        Assert.False(key.IsDecrypted);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(100)]
    public void DataWithAnotherLengthIsNotDeserialized(int length)
    {
        var original = SeedKey.NewSignature();
        var merger = SeedKey.NewEncryption();
        var publicKey = original.GetSignaturePublicKey();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var key = new CryptoKey(original, ref mergerPublicKey, true);
        Assert.True(key.TryDecrypt(merger));

        var encryptedChanged = key with { };
        Encrypted(encryptedChanged) = new byte[length];
        var decryptedChanged = key with { };
        Decrypted(decryptedChanged) = new byte[length];
        foreach (var malformed in new[] { encryptedChanged, decryptedChanged, })
        {
            var ownership = new CryptoOwnership(malformed, new Credit(default, [publicKey]));
            Assert.Throws<TinyhandException>(() => TinyhandSerializer.Deserialize<CryptoKey>(TinyhandSerializer.Serialize(malformed)));
            Assert.Throws<TinyhandException>(() => TinyhandSerializer.Deserialize<CryptoOwnership>(TinyhandSerializer.Serialize(ownership)));
        }
    }

    [Fact]
    public void ClearDecryptedDoesNotChangeACopy()
    {
        var original = SeedKey.NewSignature();
        var merger = SeedKey.NewEncryption();
        var mergerPublicKey = merger.GetEncryptionPublicKey();
        var key = new CryptoKey(original, ref mergerPublicKey);
        Assert.True(key.TryDecrypt(merger));

        var copy = key with { };
        copy.ClearDecrypted();
        Assert.False(copy.IsDecrypted);
        Assert.False(copy.TryGetPublicKey(out _));
        Assert.True(key.TryGetPublicKey(out var publicKey));
        Assert.Equal(original.GetSignaturePublicKey(), publicKey);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("317", "")]
    [InlineData("", "#junk")]
    [InlineData("", "/junk")]
    [InlineData("", "+junk")]
    [InlineData("317", "/junk")]
    [InlineData("317", "+junk")]
    [InlineData(" 317", "")]
    [InlineData("317 ", "")]
    [InlineData("+317", "")]
    [InlineData("0317", "")]
    [InlineData("317\0", "")]
    public void OnlyTheTextOfTheSubKeyAndTheKeyIsAccepted(string subKey, string trailing)
    {// 317 is a valid sub key.
        var original = SeedKey.NewSignature();
        var publicKey = original.GetSignaturePublicKey();
        var mergerKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var valid = subKey is "" or "317" && trailing.Length == 0;
        foreach (var key in new CryptoKey[] { new(ref publicKey), new(original, ref mergerKey), CryptoKey.UnsafeConstructor(), })
        {
            var text = key.ToString();
            text = $"({subKey}{text[1..^1]}{trailing})";
            Assert.Equal(valid, CryptoKey.TryParse(text, out var parsed, out var read));
            if (valid)
            {
                Assert.Equal(text.Length, read);
                Assert.Equal(text, parsed!.ToString());
            }
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnOwnershipNeedsAValidOwner(bool encrypted, bool subKey)
    {
        var original = SeedKey.NewSignature();
        var publicKey = original.GetSignaturePublicKey();
        var mergerPublicKey = SeedKey.NewEncryption().GetEncryptionPublicKey();
        var credit = new Credit(default, [publicKey]);
        var key = encrypted ? new CryptoKey(original, ref mergerPublicKey, subKey) : new CryptoKey(ref publicKey, subKey);
        Assert.True(key.Validate());
        Assert.True(CryptoOwnership.TryCreate(key, credit, out _));
        Assert.False(CryptoOwnership.TryCreate(key, Credit.UnsafeConstructor(), out _));

        SubKey(key) = 316; // The lower 10 bits are not the hash of the upper bits.
        Assert.False(key.ValidateSubKey());
        Assert.False(CryptoOwnership.TryCreate(key, credit, out _));
        var restored = TinyhandSerializer.Deserialize<CryptoOwnership>(TinyhandSerializer.Serialize(new CryptoOwnership(key, credit)))!;
        Assert.False(restored.Validate());
    }

    [Fact]
    public void AnOwnershipNeedsAnOwner()
    {
        var credit = new Credit(default, [SeedKey.NewSignature().GetSignaturePublicKey()]);
        Assert.False(CryptoOwnership.TryCreate(CryptoKey.UnsafeConstructor(), credit, out _));
        Assert.False(CryptoOwnership.TryParse($"(!*){credit}", out _, out _));
        Assert.False(CryptoOwnership.TryParse($"(:{new string('A', CryptoKey.EncryptedStringLength)}){credit}", out _, out _));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "encrypted")]
    private static extern ref byte[]? Encrypted(CryptoKey key);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "decrypted")]
    private static extern ref byte[]? Decrypted(CryptoKey key);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "subKey")]
    private static extern ref uint SubKey(CryptoKey key);
}
