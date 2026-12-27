// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Lp.T3cs;

/// <summary>
/// The linkage that a linker returns for an evol (<see cref="ILinkerClient.Evol"/>). The link time identifies it in a collection.<br/>
/// Unfinished: the service is not implemented yet.
/// </summary>
[ValueLinkObject]
[TinyhandObject]
public partial class MergeableLinkage : Linkage
{
    public static bool TryCreate(ContractableEvidence evidence1, ContractableEvidence evidence2, [MaybeNullWhen(false)] out MergeableLinkage linkage)
        => TryCreate(() => new(), evidence1, evidence2, out linkage);

    [Link(Primary = true, Unique = true, Type = ChainType.Ordered, TargetMember = nameof(LinkedMics))]
    protected MergeableLinkage()
    {
    }
}
