// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A placeholder for extension members of <c>Point</c>, the type of an amount. It has no members yet.
/// </summary>
public static class PointExtensions
{
    extension(Point point)
    {
    }
}

/// <summary>
/// The points of an owner in a credit (<c>Owner#Point@Identifier/Mergers</c>), from <see cref="LpConstants.MinPoint"/> to <see cref="LpConstants.MaxPoint"/>.<br/>
/// The constructor does not check its arguments; <see cref="TryCreate"/> and <see cref="Validate"/> do.
/// </summary>
[TinyhandObject]
public sealed partial class Value : IValidatable, IEquatable<Value>, IStringConvertible<Value>
{
    #region FieldAndProperty

    [Key(0)]
    public SignaturePublicKey Owner { get; private set; }

    [Key(1)]
    public Point Point { get; private set; }

    [Key(2)]
    public Credit Credit { get; private set; } = Credit.UnsafeConstructor();

    #endregion

    public static bool TryCreate(SignaturePublicKey owner, Point point, Credit credit, [MaybeNullWhen(false)] out Value value)
    {
        var v = Value.UnsafeConstructor();
        v.Owner = owner;
        v.Point = point;
        v.Credit = credit;

        if (v.Validate())
        {
            value = v;
            return true;
        }
        else
        {
            value = default;
            return false;
        }
    }

    #region IStringConvertible

    public static int MaxStringLength => 1 + SignaturePublicKey.MaxStringLength + LpConstants.MaxPointLength + Credit.MaxStringLength; // Owner#Point + Credit

    public static bool TryParse(ReadOnlySpan<char> source, [MaybeNullWhen(false)] out Value? result, out int charsRead, IConversionOptions? conversionOptions = default)
    {// Owner#Point@Originator/Mergers
        result = default;
        charsRead = 0;
        var span = source.TrimEnd();
        var initialLength = span.Length; // charsRead includes the leading white-space.
        span = span.TrimStart();

        var pointIndex = span.IndexOf(LpConstants.PointSymbol);
        if (pointIndex < 0)
        {
            return false;
        }

        var ownerSpan = span.Slice(0, pointIndex);
        if (!SignaturePublicKey.TryParse(ownerSpan, out var owner, out var ownerRead, conversionOptions) ||
            ownerRead != ownerSpan.Length)
        {// The owner must be the whole text before the point symbol (an alias is allowed as in Credit.TryParse()).
            return false;
        }

        span = span.Slice(pointIndex + 1);
        var creditIndex = span.IndexOf(LpConstants.CreditSymbol);
        if (creditIndex < 0)
        {
            return false;
        }

        var pointSpan = span.Slice(0, creditIndex);
        if (!Point.TryParse(pointSpan, out var point))
        {
            return false;
        }

        span = span.Slice(creditIndex);
        if (!Credit.TryParse(span, out var credit, out var read2, conversionOptions))
        {
            return false;
        }

        span = span.Slice(read2);

        if (!Value.TryCreate(owner, point, credit, out var value))
        {
            return false;
        }

        result = value;
        charsRead = initialLength - span.Length;
        return true;
    }

    public int GetStringLength() => -1;

    public bool TryFormat(Span<char> destination, out int charsWritten, IConversionOptions? conversionOptions = default)
    {
        charsWritten = 0;
        var span = destination;
        if (!this.Owner.TryFormat(span, out var ownerWritten, conversionOptions) || span.Length <= ownerWritten)
        {
            return false;
        }

        span = span.Slice(ownerWritten);
        span[0] = LpConstants.PointSymbol;
        span = span.Slice(1);
        if (!this.Point.TryFormat(span, out var pointWritten))
        {
            return false;
        }

        span = span.Slice(pointWritten);

        if (!this.Credit.TryFormat(span, out var creditWritten, conversionOptions))
        {
            return false;
        }

        charsWritten = ownerWritten + 1 + pointWritten + creditWritten;
        return true;
    }

    #endregion

    public Value(SignaturePublicKey owner, Point point, Credit credit)
    {
        this.Owner = owner;
        this.Point = point;
        this.Credit = credit;
    }

    public bool Validate()
    {
        if (!this.Owner.Validate())
        {
            return false;
        }
        else if (this.Point < LpConstants.MinPoint || this.Point > LpConstants.MaxPoint)
        {
            return false;
        }
        else if (!this.Credit.Validate())
        {
            return false;
        }

        return true;
    }

    public bool Equals(Value? other)
    {
        if (other == null)
        {
            return false;
        }
        else if (!this.Owner.Equals(other.Owner))
        {
            return false;
        }
        else if (this.Point != other.Point)
        {
            return false;
        }
        else if (!this.Credit.Equals(other.Credit))
        {
            return false;
        }

        return true;
    }

    public override bool Equals(object? obj)
        => this.Equals(obj as Value);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(this.Owner);
        hash.Add(this.Point);
        hash.Add(this.Credit);

        return hash.ToHashCode();
    }

    public override string ToString() => this.ConvertToString();

    public string ToString(IConversionOptions? conversionOptions) => this.ConvertToString(conversionOptions);
}
