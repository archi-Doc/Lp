// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The storage point of an owner in an <see cref="EquityCredit"/>: the <see cref="OwnerData"/> is loaded on demand and saved separately.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.ReadCommitted)]
public partial class OwnerDataPoint : StoragePoint<OwnerData>
{
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    [Key(1)]
    public SignaturePublicKey OwnerPublicKey { get; private set; }

    public OwnerDataPoint()
    {
    }
}

/// <summary>
/// The state of one owner in a credit: its points, its evidence and its linkages.<br/>
/// In a collection, a record never changes: <c>TryLock()</c> creates a copy, and <c>Commit()</c> replaces the record.<br/>
/// The copies share <see cref="Evidences"/> and <see cref="Linkages"/>, which have no lock of their own.
/// </summary>
[TinyhandObject(Structural = true)]
[ValueLinkObject(Isolation = IsolationLevel.RepeatableRead, Restricted = true)]
public sealed partial record OwnerData // : ITinyhandCustomJournal
{
    [Key(0)]
    [Link(Unique = true, Primary = true, Type = ChainType.Unordered)]
    public SignaturePublicKey PublicKey { get; private set; }

    [Key(1)]
    public MergeableEvidence.GoshujinClass Evidences { get; private set; } = new();

    [Key(2)]
    public AccountableLinkage.GoshujinClass Linkages { get; private set; } = new();

    [Key(3)]
    public Point Point { get; private set; }

    public OwnerData()
    {
    }

    public void Initialize(SignaturePublicKey ownerPublicKey)
    {
        this.PublicKey = ownerPublicKey;
    }

    /*
    void ITinyhandCustomJournal.WriteCustomLocator(ref TinyhandWriter writer)
    {
    }

    bool ITinyhandCustomJournal.ReadCustomRecord(ref TinyhandReader reader)
    {
        return false;
    }*/
}
