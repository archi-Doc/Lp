// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// The descriptive data of a credit: its name and its settings.
/// </summary>
[TinyhandObject]
public sealed partial class CreditInformation
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CreditInformation"/> class. The arguments are not stored yet: both properties keep their default values.
    /// </summary>
    /// <param name="creditName">The name of the credit.</param>
    /// <param name="creditColor">The settings of the credit.</param>
    public CreditInformation(string creditName, CreditColor creditColor)
    {
    }

    // [Key(0)]
    // public Credit Credit { get; private set; } = Credit.Default;

    [Key(0)]
    public string CreditName { get; private set; } = string.Empty;

    [Key(1)]
    public CreditColor CreditColor { get; private set; } = new();
}
