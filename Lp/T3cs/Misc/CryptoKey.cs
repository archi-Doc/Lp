// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Arc.Collections;
using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.T3cs;

#pragma warning disable SA1310 // Field names should not contain underscore

/// <summary>
/// The public key of an owner, either raw or encrypted. Only the owner and one merger can decrypt an encrypted key. Only types that are not used yet contain it.<br/>
/// After <c>TryDecrypt</c> and until <see cref="ClearDecrypted"/>, <see cref="TryGetPublicKey"/> returns the decrypted key, and the decrypted key is also written when the object is serialized.<br/>
/// The optional sub key is a random number with a checksum. Keys with different sub keys are not equal.
/// </summary>
[TinyhandObject]
public sealed partial record class CryptoKey : IValidatable, IEquatable<CryptoKey>, IStringConvertible<CryptoKey>
{// (!raw), (1234!raw), (:encrypted), (1234:encrypted)
    public const int EncryptedDataSize = 32 + 32 + sizeof(uint) + sizeof(uint); // PublicKey, Encrypted, EncryptionSalt, OriginalHash
    public const int SubIdMaxLength = 10;

    public static readonly int EncryptedStringLength = FastBase64Url.GetEncodedLength(EncryptedDataSize);

    private const uint SubKey_HashMask = 0x3FFU; // 10 bits
    private const uint SubKey_IdMask = ~SubKey_HashMask; // 32 bits

    #region IStringConvertible

    public static int MaxStringLength => 3 + BaseHelper.UInt32MaxDecimalChars + EncryptedStringLength; // (id:encrypted)

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out CryptoKey result, out int charsRead, IConversionOptions? conversionOptions = null)
    {// (:encrypted), (!raw), (id:encrypted), (id!raw)
        uint subKey = 0;
        result = null;
        if (source.Length < 3)
        {
            goto Failure;
        }

        if (source[0] != SeedKeyHelper.PublicKeyOpenBracket)
        {
            goto Failure;
        }

        var last = source.IndexOf(SeedKeyHelper.PublicKeyCloseBracket);
        if (last < 2 || last >= MaxStringLength)
        {
            goto Failure;
        }

        source = source.Slice(1, last - 1);
        charsRead = last + 1;

        // :encrypted, !raw, id:encrypted, id!raw
        if (source[0] == SeedKeyHelper.PublicKeySeparator)
        {// :encrypted
            return TryParseEncrypted(subKey, source.Slice(1), out result, conversionOptions);
        }
        else if (source[0] == SeedKeyHelper.PublicKeySeparator2)
        {// !raw
            return TryParseRaw(subKey, source.Slice(1), out result, conversionOptions);
        }

        var encryptedIndex = source.IndexOf(SeedKeyHelper.PublicKeySeparator);
        if (encryptedIndex > 0)
        {// id:encrypted
            if (!TryParseSubKey(source.Slice(0, encryptedIndex), out subKey))
            {
                return false;
            }

            source = source.Slice(encryptedIndex + 1);
            return TryParseEncrypted(subKey, source, out result, conversionOptions);
        }

        var rawIndex = source.IndexOf(SeedKeyHelper.PublicKeySeparator2);
        if (rawIndex > 0)
        {// id:raw
            if (!TryParseSubKey(source.Slice(0, rawIndex), out subKey))
            {
                return false;
            }

            source = source.Slice(rawIndex + 1);
            return TryParseRaw(subKey, source, out result, conversionOptions);
        }

Failure:
        charsRead = 0;
        return false;

        bool TryParseSubKey(ReadOnlySpan<char> source, out uint subKey)
        {// Accept only what TryFormat() writes: digits without a sign, a leading zero, or trailing characters.
            return uint.TryParse(source, NumberStyles.None, CultureInfo.InvariantCulture, out subKey) &&
                source.Length == BaseHelper.CountDecimalChars(subKey) &&
                ValidateSubKey(subKey);
        }

        bool TryParseEncrypted(uint subKey, ReadOnlySpan<char> source, [MaybeNullWhen(false)] out CryptoKey? result, IConversionOptions? conversionOptions)
        {
            Span<byte> destination = stackalloc byte[EncryptedDataSize];
            if (!FastBase64Url.TryDecode(source, destination, out var w) ||
                w != EncryptedDataSize)
            {
                result = null;
                return false;
            }

            result = new CryptoKey(subKey, destination);
            return true;
        }

        bool TryParseRaw(uint subKey, ReadOnlySpan<char> source, [MaybeNullWhen(false)] out CryptoKey? result, IConversionOptions? conversionOptions)
        {
            if (!SignaturePublicKey.TryParse(source, out var publicKey, out var read, conversionOptions) ||
                read != source.Length)
            {// The key must be the whole text before the closing bracket.
                result = null;
                return false;
            }

            result = new CryptoKey(ref publicKey, false);
            result.subKey = subKey;
            return true;
        }
    }

    public int GetStringLength()
    {
        var length = 3;
        if (this.IsEncrypted)
        {
            length += EncryptedStringLength;
        }
        else
        {
            length += SeedKeyHelper.RawPublicKeyLengthInBase64;
        }

        if (this.subKey != 0)
        {
            length += BaseHelper.CountDecimalChars(this.subKey);
        }

        return length;
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, IConversionOptions? conversionOptions = null)
    {
        charsWritten = 0;
        if (destination.IsEmpty)
        {// Do not compare with GetStringLength(): the text is shorter if the key has an alias.
            return false;
        }

        int w;
        var span = destination;
        span[0] = SeedKeyHelper.PublicKeyOpenBracket;
        span = span.Slice(1);

        if (this.subKey != 0)
        {// (id:encrypted), (id!raw)
            if (!this.subKey.TryFormat(span, out w))
            {
                return false;
            }

            span = span.Slice(w);
        }

        if (this.IsEncrypted)
        {// (:encrypted), (id:encrypted)
            if (span.Length < 1 + EncryptedStringLength)
            {
                return false;
            }

            span[0] = SeedKeyHelper.PublicKeySeparator;
            span = span.Slice(1);

            Span<byte> encrypted = stackalloc byte[EncryptedDataSize];
            this.WriteEncryptedSpan(encrypted);
            w = FastBase64Url.Encode(encrypted, span);
            span = span.Slice(w);
        }
        else
        {// (!raw), (id!raw)
            if (span.IsEmpty)
            {
                return false;
            }

            span[0] = SeedKeyHelper.PublicKeySeparator2;
            span = span.Slice(1);

            var publicKey = new SignaturePublicKey(this.x0, this.x1, this.x2, this.x3);
            if (!publicKey.TryFormatWithoutBracket(span, out w, conversionOptions))
            {
                return false;
            }

            span = span.Slice(w);
        }

        if (span.IsEmpty)
        {
            return false;
        }

        span[0] = SeedKeyHelper.PublicKeyCloseBracket;
        span = span.Slice(1);

        charsWritten = destination.Length - span.Length;
        return true;
    }

    #endregion

    #region FieldAndProperty

    [Key(0)]
    private readonly ulong x0; // Shared with an unencrypted public key and a public key used for encryption.

    [Key(1)]
    private readonly ulong x1;

    [Key(2)]
    private readonly ulong x2;

    [Key(3)]
    private readonly ulong x3;

    [Key(4)]
    private byte[]? encrypted;

    [Key(5, Level = TinyhandWriter.DefaultLevel)]
    private byte[]? decrypted;

    [Key(6)]
    private uint subKey;

    [Key(7)]
    private uint encryptionSalt;

    [Key(8)]
    private uint originalHash;

    public bool IsEncrypted => this.encrypted is not null;

    public bool IsDecrypted => this.decrypted is not null;

    public uint SubKey => this.subKey;

    #endregion

    public CryptoKey(ref SignaturePublicKey publicKey, bool subId = false)
    {// Raw
        var b = publicKey.AsSpan();
        this.x0 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x1 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x2 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x3 = BitConverter.ToUInt64(b);

        if (subId)
        {
            this.subKey = GenerateSubKey();
        }
    }

    public unsafe CryptoKey(SeedKey originalSeedKey, ref EncryptionPublicKey mergerPublicKey, bool subId = false)
    {// Encrypt
        if (subId)
        {
            this.subKey = GenerateSubKey();
        }

        var originalPublicKeySpan = originalSeedKey.GetSignaturePublicKey().AsSpan();
        var salt = RandomVault.Default.NextUInt32();
        this.encryptionSalt = salt;
        this.originalHash = (uint)XxHash3Slim.Hash64(originalPublicKeySpan);

        using var temporalKey = SeedKey.New(originalSeedKey, new ReadOnlySpan<byte>(&salt, sizeof(uint)));
        Span<byte> material = stackalloc byte[CryptoBox.SharedSecretSize + sizeof(uint)]; // KeyMaterial + Salt
        temporalKey.DeriveKeyMaterial(mergerPublicKey, material.Slice(0, CryptoBox.SharedSecretSize));
        MemoryMarshal.Write(material.Slice(CryptoBox.SharedSecretSize), salt); // Salt
        Blake3.Get256Span(material, material.Slice(0, Blake3.HashLength));

        byte[] ciphertext = new byte[originalPublicKeySpan.Length];
        Aegis128L.Encrypt(ciphertext, originalPublicKeySpan, material.Slice(0, Aegis128L.NonceSize), material.Slice(Aegis128L.NonceSize, Aegis128L.KeySize), default, 0);
        material.Clear();

        this.encrypted = ciphertext;

        var b = temporalKey.GetEncryptionPublicKeySpan();
        this.x0 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x1 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x2 = BitConverter.ToUInt64(b);
        b = b.Slice(sizeof(ulong));
        this.x3 = BitConverter.ToUInt64(b);
    }

    private CryptoKey(uint subKey, ReadOnlySpan<byte> span)
    {
        if (span.Length != EncryptedDataSize)
        {
            throw new InvalidOperationException();
        }

        this.subKey = subKey;
        this.x0 = MemoryMarshal.Read<ulong>(span);
        span = span.Slice(sizeof(ulong));
        this.x1 = MemoryMarshal.Read<ulong>(span);
        span = span.Slice(sizeof(ulong));
        this.x2 = MemoryMarshal.Read<ulong>(span);
        span = span.Slice(sizeof(ulong));
        this.x3 = MemoryMarshal.Read<ulong>(span);
        span = span.Slice(sizeof(ulong));

        this.encrypted = span.Slice(0, 32).ToArray();
        span = span.Slice(32);
        this.encryptionSalt = MemoryMarshal.Read<uint>(span);
        span = span.Slice(sizeof(uint));
        this.originalHash = MemoryMarshal.Read<uint>(span);
    }

    public bool TryGetPublicKey(out SignaturePublicKey publicKey)
    {
        if (this.IsEncrypted)
        {
            if (this.decrypted is not null)
            {
                publicKey = new(this.decrypted);
                return true;
            }
            else
            {
                publicKey = default;
                return false;
            }
        }
        else
        {// Raw public key
            publicKey = new(this.x0, this.x1, this.x2, this.x3);
            return true;
        }
    }

    /// <summary>
    /// Decrypts the public key with the encryption key of the merger.
    /// </summary>
    /// <param name="mergerSeedKey">The seed key of the merger. It is not checked if the public key is raw or already decrypted.</param>
    /// <returns><see langword="true"/> if the public key is available.</returns>
    public bool TryDecrypt(SeedKey mergerSeedKey)
    {
        if (!this.IsEncrypted || this.IsDecrypted)
        {
            return true;
        }

        return this.TryDecryptCore(mergerSeedKey, new(this.x0, this.x1, this.x2, this.x3));
    }

    /// <summary>
    /// Decrypts the public key with the seed key of the owner who encrypted it.
    /// </summary>
    /// <param name="originalSeedKey">The seed key of the owner. It is not checked if the public key is raw or already decrypted.</param>
    /// <param name="mergerPublicKey">The encryption key of the merger that was used to encrypt the public key.</param>
    /// <returns><see langword="true"/> if the public key is available.</returns>
    public unsafe bool TryDecrypt(SeedKey originalSeedKey, ref EncryptionPublicKey mergerPublicKey)
    {
        if (!this.IsEncrypted || this.IsDecrypted)
        {
            return true;
        }

        var salt = this.encryptionSalt;
        using var temporalKey = SeedKey.New(originalSeedKey, new ReadOnlySpan<byte>(&salt, sizeof(uint)));
        return this.TryDecryptCore(temporalKey, mergerPublicKey);
    }

    /// <summary>
    /// Checks that a public key is set and that the sub key is valid. The encrypted key is checked only when it is decrypted.
    /// </summary>
    /// <returns><see langword="true"/> if this key can identify an owner.</returns>
    public bool Validate()
        => this.x0 != 0 && this.ValidateSubKey();

    public bool ValidateSubKey()
        => this.subKey == 0 ? true : ValidateSubKey(this.subKey);

    public void ClearDecrypted()
    {// Do not overwrite the array: a copy created with a 'with' expression shares it.
        this.decrypted = null;
    }

    public override int GetHashCode()
        => (int)this.x0;

    public bool Equals(CryptoKey? other)
    {
        if (other is null)
        {
            return false;
        }

        if (this.x0 != other.x0 ||
            this.x1 != other.x1 ||
            this.x2 != other.x2 ||
            this.x3 != other.x3)
        {
            return false;
        }

        if (this.encrypted is null)
        {
            if (other.encrypted is null)
            {
                return this.subKey == other.subKey;
            }
            else
            {
                return false;
            }
        }
        else
        {
            if (other.encrypted is null)
            {
                return false;
            }

            return this.subKey == other.subKey &&
                this.encryptionSalt == other.encryptionSalt &&
                this.originalHash == other.originalHash &&
                this.encrypted.AsSpan().SequenceEqual(other.encrypted.AsSpan());
        }
    }

    public override string ToString() => this.ConvertToString();

    public string ToString(IConversionOptions? conversionOptions) => this.ConvertToString(conversionOptions);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe uint GenerateSubKey()
    {
        var id = RandomVault.Default.NextUInt32() & SubKey_IdMask;
        ReadOnlySpan<byte> bytes = new ReadOnlySpan<byte>(&id, sizeof(uint));
        return id | ((uint)XxHash3Slim.Hash64(bytes) & SubKey_HashMask);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe bool ValidateSubKey(uint subId)
    {
        var id = subId & SubKey_IdMask;
        ReadOnlySpan<byte> bytes = new ReadOnlySpan<byte>(&id, sizeof(uint));
        var hash = (uint)XxHash3Slim.Hash64(bytes);
        return (subId & SubKey_HashMask) == (hash & SubKey_HashMask);
    }

    [TinyhandOnDeserialized]
    private void OnDeserialized()
    {// The constructors always create 32 bytes, and the other methods depend on it.
        if ((this.encrypted is not null && this.encrypted.Length != SeedKeyHelper.PublicKeySize) ||
            (this.decrypted is not null && this.decrypted.Length != SeedKeyHelper.PublicKeySize))
        {
            throw new TinyhandException("The size of the encrypted or decrypted public key is not valid.");
        }
    }

    private bool TryDecryptCore(SeedKey seedKey, EncryptionPublicKey publicKey)
    {
        Span<byte> material = stackalloc byte[CryptoBox.SharedSecretSize + sizeof(uint)]; // KeyMaterial + Salt
        if (!seedKey.TryDeriveKeyMaterial(publicKey, material.Slice(0, CryptoBox.SharedSecretSize)))
        {// Unusable public key.
            return false;
        }

        MemoryMarshal.Write(material.Slice(CryptoBox.SharedSecretSize), this.encryptionSalt); // Salt
        Blake3.Get256Span(material, material.Slice(0, Blake3.HashLength));

        Span<byte> plaintext = stackalloc byte[SeedKeyHelper.PublicKeySize];
        var result = Aegis128L.TryDecrypt(plaintext, this.encrypted, material.Slice(0, Aegis128L.NonceSize), material.Slice(Aegis128L.NonceSize, Aegis128L.KeySize), default, 0);
        material.Clear();

        if (!result)
        {
            return false;
        }

        if ((uint)XxHash3Slim.Hash64(plaintext) != this.originalHash)
        {// Original public key hash does not match.
            return false;
        }

        this.decrypted = plaintext.ToArray();
        return true;
    }

    private void WriteEncryptedSpan(Span<byte> span)
    {
        if (span.Length != EncryptedDataSize ||
            this.encrypted?.Length != 32)
        {
            throw new InvalidOperationException();
        }

        MemoryMarshal.Write(span, this.x0);
        span = span.Slice(sizeof(ulong));
        MemoryMarshal.Write(span, this.x1);
        span = span.Slice(sizeof(ulong));
        MemoryMarshal.Write(span, this.x2);
        span = span.Slice(sizeof(ulong));
        MemoryMarshal.Write(span, this.x3);
        span = span.Slice(sizeof(ulong));

        this.encrypted.AsSpan().CopyTo(span);
        span = span.Slice(32);
        MemoryMarshal.Write(span, this.encryptionSalt);
        span = span.Slice(sizeof(uint));
        MemoryMarshal.Write(span, this.originalHash);
    }
}

/*/// <summary>
/// Represents a crypto key (Raw or Encrypted SignaturePublicKey).
/// </summary>
[TinyhandObject]
public sealed partial record class CryptoKey : IStringConvertible<CryptoKey>, IEquatable<CryptoKey>
{
    public const int EncodedLength = 36 + EncryptedLength;
    private const int RawLength = sizeof(byte) + (sizeof(ulong) * 4); // 33
    private const int EncryptedLength = 48;
    private const int RawStringLength = (RawLength * 4 / 3) + 3;
    private const uint EncryptionMask = 0xFFFFFFFE;

    #region Static

    public static int MaxStringLength => (EncodedLength * 4 / 3) + 2;

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out CryptoKey? instance)
    {
        var span = source.Trim();
        if (span.Length < RawStringLength)
        {
            instance = default;
            return false;
        }

        if (span[0] != '[' || span[^1] != ']')
        {
            instance = default;
            return false;
        }

        Span<byte> destination = stackalloc byte[EncodedLength];
        int written;
        if (span[1] == '!')
        {// Raw
            if (span.Length != RawStringLength ||
                !FastBase64.Url.FromStringToSpan(span.Slice(2, span.Length - 3), destination, out written))
            {
                instance = default;
                return false;
            }
        }
        else
        {
            if (span.Length != MaxStringLength ||
                !FastBase64.Url.FromStringToSpan(span.Slice(1, span.Length - 2), destination, out written))
            {
                instance = default;
                return false;
            }
        }

        instance = new(destination.Slice(0, written));
        return true;
    }

    public static bool TryCreateEncrypted(SignaturePrivateKey originalKey, EncryptionPublicKey mergerKey, uint encryption, [MaybeNullWhen(false)] out CryptoKey cryptoKey)
    {
        while ((encryption &= EncryptionMask) == 0)
        {
            encryption = RandomVault.Default.NextUInt32();
        }

        Span<byte> encryptionKeySource = stackalloc byte[4 + KeyHelper.PrivateKeyLength + 4]; // Seed[4] + PrivateKey[32] + Seed[4]
        var span = encryptionKeySource;
        MemoryMarshal.Write(span, encryption);
        span = span.Slice(4);
        originalKey.UnsafeTryWriteX(span, out _);
        span = span.Slice(KeyHelper.PrivateKeyLength);
        MemoryMarshal.Write(span, encryption);

        // Span<byte> cryptoKeySource = stackalloc byte[KeyHelper.PrivateKeyLength];
        // Sha3Helper.Get256Span(buffer, cryptoKeySource);

        var encrypted = new byte[EncryptedLength];
        var originalPublicKey = originalKey.ToPublicKey();
        var encryptionKey = EncryptionPrivateKey.Create(encryptionKeySource);
        using (var ecdh = encryptionKey.TryGetEcdh())
        using (var cache = mergerKey.TryGetEcdh())
        {
            if (ecdh is null || cache.Object is null)
            {
                cryptoKey = default;
                return false;
            }

            try
            {
                var material = ecdh.DeriveKeyMaterial(cache.Object.PublicKey);

                // Hash key material
                Sha3Helper.Get256Span(material, material);

                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Key = material;

                    Span<byte> source = stackalloc byte[EncryptedLength];
                    Span<byte> iv = stackalloc byte[16];

                    span = source;
                    MemoryMarshal.Write(span, RandomVault.Default.NextUInt32()); // Salt
                    span = span.Slice(4);
                    MemoryMarshal.Write(span, (uint)originalPublicKey.GetChecksum()); // Checksum
                    span = span.Slice(4);
                    originalPublicKey.TryWriteBytes(span, out _); // Original PublicKey

                    aes.TryEncryptCbc(source, iv, encrypted, out _, PaddingMode.None);
                }
            }
            catch
            {
                cryptoKey = default;
                return false;
            }
        }

        var encryptionPublicKey = encryptionKey.ToPublicKey();
        cryptoKey = new(encryption, ref encryptionPublicKey, encrypted);
        return true;
    }

    public static CryptoKey CreateRaw(SignaturePublicKey originalKey)
        => new(originalKey);

    #endregion

    #region FieldAndProperty

    [Key(0)]
    private uint encryptionAndYTilde; // 0 bit: YTilde, 1-31 bit: Encryption

    [Key(1)]
    private ulong x0; // Shared with an unencrypted public key and a public key used for encryption.

    [Key(2)]
    private ulong x1;

    [Key(3)]
    private ulong x2;

    [Key(4)]
    private ulong x3;

    [Key(5)]
    private byte[]? encrypted;

    public uint Encryption => this.encryptionAndYTilde & EncryptionMask;

    public bool IsEncrypted => this.Encryption != 0;

    private uint YTilde => this.encryptionAndYTilde & 1;

    private byte KeyValue => KeyHelper.CreatePublicKeyValue(KeyClass.Signature, this.YTilde);

    #endregion

    public CryptoKey()
    {
    }

    private CryptoKey(uint encryption, ref EncryptionPublicKey encryptionKey, byte[] encrypted)
    {// Encrypted
        this.encryptionAndYTilde = encryption | KeyHelper.GetYTilde(encryptionKey.KeyValue);
        this.x0 = encryptionKey.X0;
        this.x1 = encryptionKey.X1;
        this.x2 = encryptionKey.X2;
        this.x3 = encryptionKey.X3;
        this.encrypted = encrypted;
    }

    private CryptoKey(SignaturePublicKey publicKey)
    {// Raw
        this.encryptionAndYTilde = KeyHelper.GetYTilde(publicKey.KeyValue);
        this.x0 = publicKey.X0;
        this.x1 = publicKey.X1;
        this.x2 = publicKey.X2;
        this.x3 = publicKey.X3;
    }

    private CryptoKey(ReadOnlySpan<byte> bytes)
    {// Byte array
        var span = bytes;

        if (bytes.Length == RawLength)
        {
            this.encryptionAndYTilde = KeyHelper.GetYTilde(span[0]);
            span = span.Slice(sizeof(byte));
            this.x0 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x1 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x2 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x3 = MemoryMarshal.Read<ulong>(span);
        }
        else if (bytes.Length == EncodedLength)
        {
            this.encryptionAndYTilde = MemoryMarshal.Read<uint>(span);
            span = span.Slice(sizeof(uint));
            this.x0 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x1 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x2 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));
            this.x3 = MemoryMarshal.Read<ulong>(span);
            span = span.Slice(sizeof(ulong));

            this.encrypted = span.ToArray();
        }
        else
        {
            throw new InvalidDataException();
        }
    }

    public bool IsOriginalKey(SignaturePrivateKey originalKey)
    {
        if (this.IsEncrypted)
        {// Encrypted
            var encryption = this.Encryption & EncryptionMask;
            Span<byte> encryptionKeySource = stackalloc byte[4 + KeyHelper.PrivateKeyLength + 4]; // Seed[4] + PrivateKey[32] + Seed[4]
            var span = encryptionKeySource;
            MemoryMarshal.Write(span, encryption);
            span = span.Slice(4);
            originalKey.UnsafeTryWriteX(span, out _);
            span = span.Slice(KeyHelper.PrivateKeyLength);
            MemoryMarshal.Write(span, encryption);
            var encryptionKey = EncryptionPrivateKey.Create(encryptionKeySource).ToPublicKey();

            return this.x0 == encryptionKey.X0 &&
                this.x1 == encryptionKey.X1 &&
                this.x2 == encryptionKey.X2 &&
                this.x3 == encryptionKey.X3 &&
                this.YTilde == encryptionKey.YTilde;
        }
        else
        {// Raw
            var originalPublicKey = originalKey.ToPublicKey();
            return originalPublicKey.X0 == this.x0 &&
                originalPublicKey.X1 == this.x1 &&
                originalPublicKey.X2 == this.x2 &&
                originalPublicKey.X3 == this.x3 &&
                this.YTilde == originalPublicKey.YTilde;
        }
    }

    public bool TryGetRawKey(out SignaturePublicKey originalKey)
    {
        if (this.IsEncrypted)
        {
            originalKey = default;
            return false;
        }

        originalKey = new SignaturePublicKey(this.x0, this.x1, this.x2, this.x3, this.YTilde);
        return true;
    }

    public bool TryGetEncryptedKey(EncryptionPrivateKey mergerKey, [MaybeNullWhen(false)] out SignaturePublicKey originalKey)
    {
        if (!this.IsEncrypted || this.encrypted is null)
        {
            originalKey = default;
            return false;
        }

        var encryptionKey = new EncryptionPublicKey(this.x0, this.x1, this.x2, this.x3, this.YTilde);
        using (var ecdh = mergerKey.TryGetEcdh())
        using (var cache = encryptionKey.TryGetEcdh())
        {
            if (ecdh is null || cache.Object is null)
            {
                originalKey = default;
                return false;
            }

            try
            {
                var material = ecdh.DeriveKeyMaterial(cache.Object.PublicKey);

                // Hash key material
                Sha3Helper.Get256Span(material, material);

                using (var aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Key = material;

                    Span<byte> destination = stackalloc byte[EncryptedLength];
                    Span<byte> iv = stackalloc byte[16];
                    aes.TryDecryptCbc(this.encrypted, iv, destination, out _, PaddingMode.None);

                    var span = destination;
                    span = span.Slice(4); // Salt
                    var checksum = MemoryMarshal.Read<uint>(span); // Checksum
                    span = span.Slice(4);
                    var keyValue = MemoryMarshal.Read<byte>(span); // KeyValue
                    span = span.Slice(1);

                    originalKey = new SignaturePublicKey(keyValue, span);
                    if (checksum != (uint)originalKey.GetChecksum())
                    {
                        originalKey = default;
                        return false;
                    }
                    else
                    {
                        return true;
                    }
                }
            }
            catch
            {
                originalKey = default;
                return false;
            }
        }
    }

    public override string ToString()
    {
        Span<byte> span = stackalloc byte[EncodedLength];
        this.TryWriteBytes(span, out var w);
        span = span.Slice(0, w);
        return this.IsEncrypted ? $"[{FastBase64.Url.FromBytesToString(span)}]" : $"[!{FastBase64.Url.FromBytesToString(span)}]";
    }

    public override int GetHashCode()
    {
        if (this.encrypted is null)
        {
            return HashCode.Combine(this.encryptionAndYTilde, this.x0, this.x1, this.x2, this.x3);
        }
        else
        {
            return HashCode.Combine(this.encryptionAndYTilde, this.x0, this.x1, this.x2, this.x3, this.encrypted);
        }
    }

    public bool Equals(CryptoKey? other)
    {
        if (other is null)
        {
            return false;
        }

        if (this.encrypted is null)
        {
            if (other.encrypted is not null)
            {
                return false;
            }
        }
        else
        {
            if (other.encrypted is null)
            {
                return false;
            }

            if (this.encrypted.SequenceEqual(other.encrypted) == false)
            {
                return false;
            }
        }

        return this.encryptionAndYTilde == other.encryptionAndYTilde &&
            this.x0 == other.x0 &&
            this.x1 == other.x1 &&
            this.x2 == other.x2 &&
            this.x3 == other.x3;
    }

    public string ToBase64()
    {
        Span<byte> span = stackalloc byte[EncodedLength];
        this.TryWriteBytes(span, out var written);
        span = span.Slice(0, written);
        return $"{FastBase64.Url.FromBytesToString(span)}";
    }

    public int GetStringLength()
        => this.IsEncrypted ? MaxStringLength : RawStringLength;

    public bool TryFormat(Span<char> destination, out int written)
    {
        if (destination.Length < this.GetStringLength())
        {
            written = 0;
            return false;
        }

        Span<byte> span = stackalloc byte[EncodedLength];
        this.TryWriteBytes(span, out var w);

        var c = destination;
        c[0] = '[';
        c = c.Slice(1);
        if (!this.IsEncrypted)
        {
            c[0] = '!';
            c = c.Slice(1);
        }

        FastBase64.Url.FromBytesToSpan(span, c, out written);
        c = c.Slice(written);
        c[0] = ']';

        written += this.IsEncrypted ? 2 : 3;
        return true;
    }

    private bool TryWriteBytes(Span<byte> span, out int written)
    {
        if (span.Length < EncodedLength)
        {
            written = 0;
            return false;
        }

        var b = span;
        if (!this.IsEncrypted)
        {
            b[0] = this.KeyValue;
            b = b.Slice(sizeof(byte));
        }
        else
        {
            MemoryMarshal.Write(b, this.encryptionAndYTilde);
            b = b.Slice(sizeof(uint));
        }

        MemoryMarshal.Write(b, this.x0);
        b = b.Slice(sizeof(ulong));
        MemoryMarshal.Write(b, this.x1);
        b = b.Slice(sizeof(ulong));
        MemoryMarshal.Write(b, this.x2);
        b = b.Slice(sizeof(ulong));
        MemoryMarshal.Write(b, this.x3);
        b = b.Slice(sizeof(ulong));

        if (this.IsEncrypted)
        {
            this.encrypted.CopyTo(b);
            written = EncodedLength;
            return true;
        }
        else
        {
            written = RawLength;
            return true;
        }
    }
}*/
