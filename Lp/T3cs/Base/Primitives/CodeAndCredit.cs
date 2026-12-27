// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A credit, and the code of the key that is used for it (<c>Code@Credit</c>). Not used yet.<br/>
/// The code is a private key, or the name of an authority or vault entry, so the text can contain a secret.
/// </summary>
[TinyhandObject]
public sealed partial class CodeAndCredit : IValidatable, IEquatable<CodeAndCredit>, IStringConvertible<CodeAndCredit>
{
    public static readonly int MaxCodeLength = SeedKeyHelper.MaxPrivateKeyLengthInBase64;

    #region FieldAndProperty

    [Key(0)]
    public string Code { get; private set; } = string.Empty;

    [Key(1)]
    public Credit Credit { get; private set; } = Credit.UnsafeConstructor();

    #endregion

    #region IStringConvertible

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out CodeAndCredit result, out int charsRead, IConversionOptions? conversionOptions = default)
    {// Code@Credit
        var idx = source.IndexOf(LpConstants.CreditSymbol);
        if (idx < 0)
        {
            result = default;
            charsRead = 0;
            return false;
        }

        var codeSpan = source.Slice(0, idx);
        source = source.Slice(idx);
        if (Credit.TryParse(source, out var credit, out var r, conversionOptions))
        {
            result = new CodeAndCredit(codeSpan.ToString(), credit);
            charsRead = idx + r;
            return true;
        }
        else
        {
            result = default;
            charsRead = 0;
            return false;
        }
    }

    public static int MaxStringLength => MaxCodeLength + Credit.MaxStringLength;

    public int GetStringLength()
    {
        return this.Code.Length + this.Credit.GetStringLength();
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, IConversionOptions? conversionOptions = default)
    {
        var span = destination;
        charsWritten = 0;
        if (span.Length < this.Code.Length)
        {// Do not compare with GetStringLength(): it is a sufficient length, not the required one.
            return false;
        }

        this.Code.AsSpan().CopyTo(span);
        span = span.Slice(this.Code.Length);

        if (!this.Credit.TryFormat(span, out var w, conversionOptions))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = this.Code.Length + w;
        return true;
    }

    #endregion

    public CodeAndCredit(string code, Credit credit)
    {
        this.Code = code;
        this.Credit = credit;
    }

    public bool Validate()
    {
        return this.Code.Length <= MaxCodeLength &&
            this.Credit.Validate();
    }

    public bool Equals(CodeAndCredit? other)
    {
        if (other == null)
        {
            return false;
        }

        return this.Code == other.Code &&
            this.Credit.Equals(other.Credit);
    }

    public override bool Equals(object? obj)
        => this.Equals(obj as CodeAndCredit);

    public override int GetHashCode()
    {
        return this.Credit.GetHashCode();
    }

    public override string ToString() => this.ConvertToString();

    public string ToString(IConversionOptions? conversionOptions) => this.ConvertToString(conversionOptions);
}
