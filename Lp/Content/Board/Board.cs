// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using ValueLink;

namespace Lp.Content;

/// <summary>
/// Stores a <see cref="Board"/> in the persistent storage, and loads it when it is used.
/// </summary>
[TinyhandObject]
[ValueLinkObject]
public partial class BoardPoint : StoragePoint<Board>
{
    [Key(1)]
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    public Identifier identifier { get; private set; }

    public BoardPoint()
    {
    }
}

/// <summary>
/// A message board: a description and the messages posted to it.<br/>
/// Nothing creates a board yet, and <see cref="MaxMessages"/> is not enforced.
/// </summary>
[TinyhandObject]
[ValueLinkObject]
public partial record Board
{
    public const int MaxMessages = 1_000;

    public Board()
    {
    }

    [Key(0)]
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    public Identifier identifier { get; private set; }

    [Key(1)]
    public Message Description { get; private set; } = default!;

    [Key(2, Exclude = true)]
    public Message.GoshujinClass Messages { get; private set; } = default!;
}
