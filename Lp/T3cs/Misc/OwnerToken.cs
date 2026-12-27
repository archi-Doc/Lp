// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Arc.Crypto;
using Lp;
using Netsphere.Crypto;
using Netsphere.Misc;
using Tinyhand.IO;

#pragma warning disable SA1202 // Elements should be ordered by access

namespace Lp.T3cs;

/// <summary>
/// Authenticates the owner of a credit to a merger.<br/>
/// The signature includes the salt of the connection. The receiver must check both with <see cref="NetHelper.ValidateAndVerify{T}(T, Connection)"/>; <see cref="Validate"/> does not verify the signature.
/// </summary>
[TinyhandObject]
public sealed partial class OwnerToken : ISignAndVerify, IEquatable<OwnerToken>, IStringConvertible<OwnerToken>
{
    private const char Identifier = 'O';

    static OwnerToken()
    {
        var token = OwnerToken.UnsafeConstructor();
        token.PublicKey = MaxHelper.SignaturePublicKey;
        token.Signature = MaxHelper.Signature;
        token.SignedMics = MaxHelper.Int64;
        token.Salt = MaxHelper.UInt64;
        token.Credit = Credit.Max;
        MaxStringLength = TokenHelper.CalculateMaxStringLength(token);
    }

    public static OwnerToken CreateAndSign(SeedKey seedKey, Connection connection, Credit? credit)
    {
        var token = new OwnerToken();
        token.Credit = credit;
        NetHelper.Sign(seedKey, token, connection);
        return token;
    }

    private OwnerToken()
    {
    }

    public static int MaxStringLength { get; }

    #region FieldAndProperty

    [Key(0)]
    public SignaturePublicKey PublicKey { get; set; }

    [Key(1, Level = TinyhandWriter.DefaultSignatureLevel + 1)]
    public byte[] Signature { get; set; } = Array.Empty<byte>();

    [Key(2)]
    public long SignedMics { get; set; }

    [Key(3)]
    public ulong Salt { get; set; }

    [Key(4)]
    public Credit? Credit { get; private set; }

    #endregion

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out OwnerToken result, out int charsRead, IConversionOptions? conversionOptions = default)
        => TokenHelper.TryParse(Identifier, source, out result, out charsRead, conversionOptions);

    public bool Validate()
    {
        if (this.SignedMics == 0)
        {
            return false;
        }

        return true;
    }

    public bool Equals(OwnerToken? other)
    {
        if (other == null)
        {
            return false;
        }

        return this.PublicKey.Equals(other.PublicKey) &&
            this.Signature.AsSpan().SequenceEqual(other.Signature) &&
            this.SignedMics == other.SignedMics &&
            this.Salt == other.Salt &&
            EqualityComparer<Credit?>.Default.Equals(this.Credit, other.Credit);
    }

    public override bool Equals(object? obj)
        => this.Equals(obj as OwnerToken);

    public override int GetHashCode()
        => HashCode.Combine(this.PublicKey, this.SignedMics, this.Salt);

    public override string ToString()
        => TokenHelper.ToBase64(this, Identifier);

    public int GetStringLength()
        => -1;

    public bool TryFormat(Span<char> destination, out int charsWritten, IConversionOptions? conversionOptions = default)
        => TokenHelper.TryFormat(this, Identifier, destination, out charsWritten, conversionOptions);
}
