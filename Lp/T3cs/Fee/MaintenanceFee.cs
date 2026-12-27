// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// A recurring <see cref="TransferFee"/>, which is due after each interval of <see cref="IntervalMics"/> microseconds. No fee is charged yet.
/// </summary>
[TinyhandObject]
public partial record MaintenanceFee : TransferFee
{
    public MaintenanceFee()
    {
    }

    public MaintenanceFee(long intervalMics, Int128 minimumFee, Int128 fixedFee, double feeRatio)
        : base(minimumFee, fixedFee, feeRatio)
    {
        this.IntervalMics = intervalMics;
    }

    [Key(3)]
    public long IntervalMics { get; protected set; }
}
