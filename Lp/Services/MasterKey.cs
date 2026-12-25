// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Netsphere.Crypto;

namespace Lp.Services;

#pragma warning disable SA1204 // Static elements should appear before instance elements

[TinyhandObject]
public sealed partial class MasterKey : IStringConvertible<MasterKey>
{
    public const int Size = 64;

    public enum Kind : byte
    {
        Node,
        Merger,
        RelayMerger,
        Linker,
    }

    #region IStringConvertible

    static MasterKey()
    {
        MaxStringLength = FastBase64Url.GetEncodedLength(Size);
    }

    public static int MaxStringLength { get; }

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out MasterKey result, out int charsRead, IConversionOptions? conversionOptions = default)
    {
        if (source.Length < MaxStringLength)
        {
            result = null;
            charsRead = 0;
            return false;
        }

        Span<byte> seed = stackalloc byte[Size];
        try
        {
            if (!FastBase64Url.TryDecode(source.Slice(0, MaxStringLength), seed, out var decoded) || decoded != Size)
            {
                result = null;
                charsRead = 0;
                return false;
            }

            result = new MasterKey(seed.ToArray());
            charsRead = MaxStringLength;
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
        }
    }

    public int GetStringLength()
        => MaxStringLength;

    public bool TryFormat(Span<char> destination, out int charsWritten, IConversionOptions? conversionOptions = default)
    {
        if (destination.Length < MaxStringLength)
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = FastBase64Url.Encode(this.seed, destination);
        return true;
    }

    #endregion

    public static MasterKey New()
    {
        var seed = new byte[Size];
        RandomVault.Default.NextBytes(seed);
        return new MasterKey(seed);
    }

    [Key(0)]
    private byte[] seed;

    private MasterKey(byte[] seed)
    {
        if (seed.Length != Size)
        {
            throw new ArgumentException($"Seed must be {Size} bytes long.", nameof(seed));
        }

        this.seed = seed;
    }

    public (string Seedphrase, SeedKey SeedKey) CreateSeedKey(Kind kind)
    {
        var size = (Seedphrase.DefaultNumberOfWords - 1) * sizeof(ushort);

        Span<byte> cipher = stackalloc byte[size];
        this.seed.AsSpan(0, size).CopyTo(cipher);
        cipher[0] ^= (byte)kind;
        cipher[30] ^= (byte)kind;

        Span<byte> key32 = stackalloc byte[Aegis256.KeySize];
        Span<byte> keySource = stackalloc byte[Size];
        this.seed.CopyTo(keySource);
        keySource[0] ^= (byte)kind;
        keySource[24] ^= (byte)kind;
        Blake3.Get256Span(keySource, key32);
        // Restore
        // The shared seed no longer needs restoring because only keySource is modified.

        Span<byte> nonce32 = stackalloc byte[Aegis256.NonceSize];
        this.seed.AsSpan(0, Aegis256.NonceSize).CopyTo(nonce32);
        nonce32[0] ^= (byte)kind;
        nonce32[16] ^= (byte)kind;

        Aegis256.Encrypt(cipher, cipher, nonce32, key32, default, 0);
        var array = MemoryMarshal.Cast<byte, ushort>(cipher);
        for (var i = 0; i < array.Length; i++)
        {
            array[i] = (ushort)(array[i] & Seedphrase.Mask);
        }

        var seedphrase = Seedphrase.Create(array);
        var seed = Seedphrase.TryGetSeed(seedphrase);
        var orientation = kind switch
        {
            Kind.Node => KeyOrientation.Encryption,
            _ => KeyOrientation.Signature,
        };

        var seedKey = SeedKey.New(seed, orientation); // Copies the seed.

        // Clear the key material derived from the master seed.
        CryptographicOperations.ZeroMemory(cipher);
        CryptographicOperations.ZeroMemory(key32);
        CryptographicOperations.ZeroMemory(keySource);
        CryptographicOperations.ZeroMemory(nonce32);
        CryptographicOperations.ZeroMemory(seed);
        return (seedphrase, seedKey);
    }
}
