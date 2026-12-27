// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

[TinyhandObject]
public partial record class MessageIdentity : Identity
{
    public const int MaxNameLength = 64;
    public const int MaxTitleLength = 64;
    public const int MaxContentLength = 256;

    [Key(Identity.ReservedKeyCount + 0)]
    [MaxLength(MaxNameLength)]
    public required partial string Name { get; init; } = string.Empty;

    [Key(Identity.ReservedKeyCount + 1)]
    [MaxLength(MaxTitleLength)]
    public required partial string Title { get; init; } = string.Empty;

    [Key(Identity.ReservedKeyCount + 2)]
    [MaxLength(MaxContentLength)]
    public required partial string Content { get; init; } = string.Empty;

    public MessageIdentity(Identifier sourceIdentifier, SignaturePublicKey originator)
        : base(sourceIdentifier, originator)
    {
    }

    public override bool Validate()
        => base.Validate() &&
        this.Name is { Length: <= MaxNameLength } &&
        this.Title is { Length: <= MaxTitleLength } &&
        this.Content is { Length: <= MaxContentLength }; // Deserialization does not apply the limits, and leaves a missing text null.
}
