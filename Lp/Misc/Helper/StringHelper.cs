// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Buffers;
using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp;

/// <summary>
/// Converts objects to text on one line and back, and prepares text for the console.
/// </summary>
public static class StringHelper
{
    private static readonly TinyhandSerializerOptions DeserializeOptions = TinyhandSerializerOptions.ConvertToStrictString with
    {// By default, a value that cannot be parsed is replaced by the default value.
        Security = TinyhandSerializerOptions.ConvertToStrictString.Security.WithValidateStringValues(true),
    };

    /// <summary>
    /// Adds a prefix to each line of a message, and removes the carriage returns.
    /// </summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="message">The message.</param>
    /// <returns>The text, in an array rented from <see cref="ArrayPool{T}.Shared"/> that the caller returns, and its length. For an empty message, an empty array that is not rented, and 0.</returns>
    public static (char[] Rent, int Length) AppendPrefix(ReadOnlySpan<char> prefix, ReadOnlySpan<char> message)
    {
        if (message.IsEmpty)
        {
            return ([], 0);
        }

        var source = message;
        var prefixCount = 1 + source.Count('\n');
        var maxLength = checked(message.Length + (prefix.Length * prefixCount));
        var rent = ArrayPool<char>.Shared.Rent(maxLength);
        var destination = rent.AsSpan();

        prefix.CopyTo(destination);
        destination = destination.Slice(prefix.Length);
        foreach (var x in source)
        {
            if (x == '\r')
            {
            }
            else
            {
                destination[0] = x;
                destination = destination.Slice(1);
                if (x == '\n')
                {
                    prefix.CopyTo(destination);
                    destination = destination.Slice(prefix.Length);
                }
            }
        }

        return (rent, rent.Length - destination.Length);
    }

    public static string SerializeToString<T>(T value)
    {
        return TinyhandSerializer.SerializeToString<T>(value, TinyhandSerializerOptions.ConvertToStrictString);
    }

    /// <summary>
    /// Reads an object from the text that <see cref="SerializeToString{T}(T)"/> writes.<br/>
    /// An object that contains a credit without mergers or an empty node cannot be read back, because these values have no valid text form.
    /// </summary>
    /// <typeparam name="T">The type of the object.</typeparam>
    /// <param name="utf16">The text.</param>
    /// <returns>The object, or the default value if the text, or a value in it such as a key or an identifier, is invalid.</returns>
    public static T? DeserializeFromString<T>(string utf16)
    {
        try
        {
            return TinyhandSerializer.DeserializeFromString<T>(utf16, DeserializeOptions);
        }
        catch
        {
            return default;
        }
    }

    public static string UnwrapQuote(this string input)
    {
        if (input.Length >= 2 && input[0] == '\'' && input[^1] == '\'')
        {
            return input.Substring(1, input.Length - 2);
        }

        return input;
    }

    /// <summary>
    /// Converts mergers to the text that follows the identifier of a credit.
    /// </summary>
    /// <param name="mergers">The mergers.</param>
    /// <param name="conversionOptions">The options that can replace public keys with aliases.</param>
    /// <returns>The text, or an empty string if there are more than <see cref="LpConstants.MaxMergers"/> mergers or the conversion fails.</returns>
    public static string ToMergerString(this SignaturePublicKey[] mergers, IConversionOptions? conversionOptions)
    {
        if (mergers.Length > LpConstants.MaxMergers)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[Credit.MaxStringLength];
        Credit.TryFormatMergers(mergers, buffer, out var written, conversionOptions);
        return buffer.Slice(0, written).ToString(); // Empty if the conversion failed.
    }

    /// <summary>
    /// Removes all control characters, and the white space at the start and the end.
    /// </summary>
    /// <param name="input">The text.</param>
    /// <returns>The cleaned text, or the same instance if there is nothing to remove.</returns>
    public static string CleanupInput(this string input)
    {
        if (input.Length <= 256)
        {
            Span<char> buffer = stackalloc char[input.Length];
            var written = 0;
            foreach (var c in input)
            {
                if (!char.IsControl(c))
                {
                    buffer[written++] = c;
                }
            }

            var first = 0;
            while (first < written && char.IsWhiteSpace(buffer[first]))
            {
                first++;
            }

            var last = written - 1;
            while (first < last && char.IsWhiteSpace(buffer[last]))
            {
                last--;
            }

            return first == 0 && last == input.Length - 1 ? input : buffer.Slice(first, last - first + 1).ToString();
        }

        // Leading white-space
        var start = 0;
        while (start < input.Length && (char.IsWhiteSpace(input[start]) || char.IsControl(input[start])))
        {
            start++;
        }

        // Trailing white-space
        var end = input.Length;
        while (start < end && (char.IsWhiteSpace(input[end - 1]) || char.IsControl(input[end - 1])))
        {
            end--;
        }

        // Remove control characters.
        var length = end - start;
        for (var i = start; i < end; i++)
        {
            if (char.IsControl(input[i]))
            {
                length--;
            }
        }

        if (length == input.Length)
        {// Returns the original string.
            return input;
        }

        if (length == end - start)
        {
            return input.Substring(start, length);
        }

        return string.Create(length, (Input: input, Start: start, End: end), static (destination, state) =>
        {// Cleaned string.
            var written = 0;
            for (var i = state.Start; i < state.End; i++)
            {
                var c = state.Input[i];
                if (!char.IsControl(c))
                {
                    destination[written++] = c;
                }
            }
        });
    }
}
