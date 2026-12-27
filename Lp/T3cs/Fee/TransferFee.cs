// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// A fee that consists of a fixed amount and a ratio of the points, but is not less than a minimum. No fee is charged yet.
/// </summary>
[TinyhandObject]
public partial record TransferFee
{
    public TransferFee()
    {
    }

    public TransferFee(Int128 minimumFee, Int128 fixedFee, double feeRatio)
    {
        this.MinimumFee = minimumFee;
        this.FixedFee = fixedFee;
        this.FeeRatio = feeRatio;
    }

    [Key(0)]
    public Int128 MinimumFee { get; protected set; }

    [Key(1)]
    public Int128 FixedFee { get; protected set; }

    [Key(2)]
    public double FeeRatio { get; protected set; }

    public Int128 CalculateFee(Int128 point)
    {
        var fee = this.FixedFee + (point.ToDouble() * this.FeeRatio).ToInt128();
        return fee < this.MinimumFee ? this.MinimumFee : fee;
    }
}
