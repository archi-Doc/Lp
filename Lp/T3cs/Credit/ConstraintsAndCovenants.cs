// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// The conditions of a credit: its source credit, and whether it excludes linkages. Nothing uses them yet.
/// </summary>
[TinyhandObject]
public sealed partial class ConstraintsAndCovenants
{
    public ConstraintsAndCovenants()
    {
    }

    [Key(0)]
    public Credit SourceCredit { get; private set; } = Credit.UnsafeConstructor();

    [Key(1)]
    public bool IsUnlinkable { get; private set; } = false;
}
