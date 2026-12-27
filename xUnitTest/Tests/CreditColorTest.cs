// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="CreditColor"/> and its fees: equal colors have equal hash codes.
/// </summary>
public class CreditColorTest
{
    [Fact]
    public void EqualColorsHaveEqualHashCodes()
    {// A record hashes its members, so the fees must hash their values like their Equals().
        var color1 = CreditColor.NewBoard() with { OwnerFee = new OwnerFee(), OrderFee = new OrderFee(), };
        var color2 = CreditColor.NewBoard() with { OwnerFee = new OwnerFee(), OrderFee = new OrderFee(), };

        Assert.Equal(color1, color2);
        Assert.Equal(color1.GetHashCode(), color2.GetHashCode());
        Assert.True(new OwnerFee().Equals((object)new OwnerFee()));
        Assert.True(new OrderFee().Equals((object)new OrderFee()));
    }

    [Fact]
    public void ColorsWithDifferentFeesAreDifferent()
    {
        var color = CreditColor.NewBoard() with { OwnerFee = new OwnerFee(), OrderFee = new OrderFee(), };
        Assert.NotEqual(color, color with { OwnerFee = null, });
        Assert.NotEqual(color, color with { OrderFee = null, });
        foreach (var x in new[] { nameof(OwnerFee.Type), nameof(OwnerFee.ConstantPerMonth), nameof(OwnerFee.RatioPerMonth), })
        {
            Assert.NotEqual(color, color with { OwnerFee = Create<OwnerFee>(x), });
        }

        foreach (var x in new[] { nameof(OrderFee.Type), nameof(OrderFee.ConstantPerOrder), nameof(OrderFee.RatioPerOrder), })
        {
            Assert.NotEqual(color, color with { OrderFee = Create<OrderFee>(x), });
        }
    }

    private static TFee Create<TFee>(string name)
        where TFee : class, new()
    {// The setters are private.
        var fee = new TFee();
        var property = typeof(TFee).GetProperty(name)!;
        property.SetValue(fee, property.PropertyType.IsEnum ? Enum.ToObject(property.PropertyType, 1) : Convert.ChangeType(1, property.PropertyType));
        return fee;
    }
}
