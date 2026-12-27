// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Data that is held in memory and saved as a whole, in the file <see cref="Filename"/>. It contains only test data at present.
/// </summary>
[TinyhandObject]
public sealed partial class Mono
{
    public const string Filename = "Mono";

    public Mono()
    {
    }

    [MemberNameAsKey]
    public MonoData<int, string> TestData { get; private set; } = new(1_000);
}
