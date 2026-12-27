// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text;

namespace Lp;

/// <summary>
/// Creates seed phrases, and converts them to seeds. The last word of a phrase is a checksum of the others.
/// </summary>
public static class Seedphrase
{
    /// <summary>
    /// The number of words that <see cref="Create()"/> uses, including the checksum.
    /// </summary>
    public const int DefaultNumberOfWords = 24; // 11bits x (24-1) = 253 bits

    /// <summary>
    /// The minimum number of words of a valid seed phrase, including the checksum.
    /// </summary>
    public const int MinimumNumberOfWords = 16;

    private const string SeedphrasesPath = "Misc.Strings.Seedphrases";

    #region FieldAndProperty

    public static uint Mask => mask;

    /// <summary>
    /// The words of the dictionary. The position of a word is its value. The array is empty if the words could not be loaded.
    /// </summary>
    private static string[] words = [];
    private static uint divisor;
    private static uint mask;

    #endregion

    static Seedphrase()
    {
        var assembly = System.Reflection.Assembly.GetExecutingAssembly();
        try
        {
            using (var stream = assembly.GetManifestResourceStream(assembly.GetName().Name + "." + SeedphrasesPath))
            {
                if (stream != null)
                {
                    var wordsArray = TinyhandSerializer.Deserialize<string[]>(stream, TinyhandSerializerOptions.Lz4);
                    if (wordsArray is not null)
                    {
                        words = wordsArray;
                        divisor = (uint)words.Length;
                        mask = divisor - 1;
                    }
                }
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// Creates a random seed phrase.
    /// </summary>
    /// <returns>The seed phrase. The words are separated by a space.</returns>
    /// <exception cref="PanicException">The list of words could not be loaded.</exception>
    public static string Create()
    {
        if (divisor == 0)
        {
            throw new PanicException();
        }

        Span<ushort> index = stackalloc ushort[DefaultNumberOfWords - 1];
        for (var i = 0; i < index.Length; i++)
        {
            index[i] = (ushort)(RandomVault.Default.NextUInt32() & mask);
        }

        return Create(index);
    }

    /// <summary>
    /// Creates the seed phrase of the specified words, and adds the checksum.
    /// </summary>
    /// <param name="seedSpan">The indices of the words in the dictionary, without the checksum.</param>
    /// <returns>The seed phrase, which has one word more than <paramref name="seedSpan"/>.</returns>
    /// <exception cref="PanicException">The list of words could not be loaded.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index is not in the dictionary.</exception>
    public static string Create(ReadOnlySpan<ushort> seedSpan)
    {
        if (divisor == 0)
        {
            throw new PanicException();
        }

        var span = MemoryMarshal.AsBytes<ushort>(seedSpan);
        var checksum = (ushort)(XxHash3.Hash64(span) % divisor);

        var length = words[checksum].Length;
        foreach (var index in seedSpan)
        {
            if (index >= words.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(seedSpan));
            }

            length = checked(length + words[index].Length + 1);
        }

        return string.Create(length, new PhraseState(seedSpan, checksum), static (destination, state) =>
        {
            foreach (var index in state.Indices)
            {
                var word = words[index];
                word.AsSpan().CopyTo(destination);
                destination = destination.Slice(word.Length);
                destination[0] = ' ';
                destination = destination.Slice(1);
            }

            // Checksum
            words[state.Checksum].AsSpan().CopyTo(destination);
        });
    }

    /// <summary>
    /// Checks a seed phrase, and gets its 32-byte seed (SHA3-256).
    /// </summary>
    /// <param name="seedphrase">The seed phrase. The words are separated by one space.</param>
    /// <returns>The seed, or <see langword="null"/> if a word is unknown, the checksum is wrong, or there are fewer than <see cref="MinimumNumberOfWords"/> words.</returns>
    /// <exception cref="PanicException">The list of words could not be loaded.</exception>
    public static byte[]? TryGetSeed(string seedphrase)
    {
        if (words.Length == 0)
        {
            throw new PanicException();
        }

        var phrase = seedphrase.AsSpan();
        var wordCount = phrase.Count(' ') + 1;
        if (wordCount < MinimumNumberOfWords)
        {// Minimum length
            return null;
        }

        ushort[]? rentedIndices = null;
        Span<ushort> index = wordCount <= 128
            ? stackalloc ushort[wordCount]
            : (rentedIndices = ArrayPool<ushort>.Shared.Rent(wordCount)).AsSpan(0, wordCount);
        try
        {
            var lookup = WordIndex.Dictionary.GetAlternateLookup<ReadOnlySpan<char>>();
            var fastLookup = WordIndex.FastDictionary.GetAlternateLookup<ReadOnlySpan<char>>();
            var i = 0;
            foreach (var range in phrase.Split(' '))
            {
                var word = phrase[range];
                if (!fastLookup.TryGetValue(word, out var value) && !lookup.TryGetValue(word, out value))
                {
                    return null;
                }

                index[i++] = value;
            }

            var span = MemoryMarshal.AsBytes<ushort>(index.Slice(0, index.Length - 1));
            var checksum = (uint)(XxHash3.Hash64(span) % divisor);
            if (checksum != index[index.Length - 1])
            {
                return null;
            }

            return GetSeed(phrase);
        }
        finally
        {
            index.Clear();
            if (rentedIndices is not null)
            {
                ArrayPool<ushort>.Shared.Return(rentedIndices);
            }
        }
    }

    /// <summary>
    /// Gets the 32-byte seed (SHA3-256) of a seed phrase without checking it.<br/>
    /// The caller must know that the phrase is valid, because it has checked the phrase or because <see cref="Create(ReadOnlySpan{ushort})"/> has just returned it.
    /// </summary>
    /// <param name="phrase">The seed phrase.</param>
    /// <returns>The seed, which is the same as the one of <see cref="TryGetSeed(string)"/>.</returns>
    internal static byte[] GetSeed(ReadOnlySpan<char> phrase)
    {
        var byteCount = Encoding.UTF8.GetByteCount(phrase);
        byte[]? rentedUtf8 = null;
        Span<byte> utf8 = byteCount <= 1024
            ? stackalloc byte[byteCount]
            : (rentedUtf8 = ArrayPool<byte>.Shared.Rent(byteCount)).AsSpan(0, byteCount);
        try
        {
            Encoding.UTF8.GetBytes(phrase, utf8);
            return Sha3Helper.Get256ByteArray(utf8);
        }
        finally
        {
            utf8.Clear();
            if (rentedUtf8 is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedUtf8);
            }
        }
    }

    /// <summary>
    /// Maps the words to their indices. It is a separate class, because creating a phrase, and so a key from the master key at each start, does not need it.
    /// </summary>
    private static class WordIndex
    {
        static WordIndex()
        {
            Dictionary = new(StringComparer.InvariantCultureIgnoreCase);
            for (ushort i = 0; i < words.Length; i++)
            {
                Dictionary.TryAdd(words[i], i);
            }

            FastDictionary = Dictionary.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }

        public static Dictionary<string, ushort> Dictionary { get; }

        public static FrozenDictionary<string, ushort> FastDictionary { get; }
    }

    private readonly ref struct PhraseState(ReadOnlySpan<ushort> indices, ushort checksum)
    {
        public ReadOnlySpan<ushort> Indices { get; } = indices;

        public ushort Checksum { get; } = checksum;
    }

    /*
    /// <summary>
    /// Tries to alter the given seed phrase with additional data to produce a new 32-byte seed.
    /// </summary>
    /// <param name="seedphrase">The seed phrase.</param>
    /// <param name="additional">Additional data to alter the seed.</param>
    /// <param name="seed32">The resulting 32-byte seed.</param>
    /// <returns>True if the seed was successfully altered; otherwise, false.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="seed32"/> is not 32 bytes long.</exception>
    public static bool TryAlter(string seedphrase, ReadOnlySpan<byte> additional, Span<byte> seed32)
    {
        if (seed32.Length != 32)
        {
            throw new ArgumentException("seed32 must be 32 bytes long.", nameof(seed32));
        }

        var previousSeed = TryGetSeed(seedphrase);
        if (previousSeed == null)
        {
            seed32 = default;
            return false;
        }

        Span<byte> hash = stackalloc byte[Blake3.HashLength];
        using var hasher = Blake3Hasher.New();
        hasher.Update(additional);
        hasher.Update(previousSeed);
        hasher.Finalize(seed32);
        return true;
    }*/
}
