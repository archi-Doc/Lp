// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

#pragma warning disable SA1401

/// <summary>
/// The storage point of a credit that a <see cref="Merger"/> manages: the <see cref="EquityCredit"/> is loaded on demand and saved separately.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.ReadCommitted)]
public partial class EquityCreditPoint : StoragePoint<EquityCredit>
{
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    [Key(1)]
    public Credit Credit { get; private set; }

    public EquityCreditPoint(Credit credit)
        : base()
    {
        this.Credit = credit;
    }
}

/// <summary>
/// The state of a credit: its identity, its information, and its owners. Each owner is loaded on demand and saved separately.<br/>
/// It is read without a lock, so it must be thread-safe, and <see cref="Initialize"/> must be called before other threads can get it.
/// </summary>
[TinyhandObject(Structural = true)]
public partial record EquityCredit : CreditBase
{
    #region FieldAndProperty

    /// <summary>
    /// Gets the credit associated with this equity credit.<br/>
    /// Thread-safety: Immutable.
    /// </summary>
    [Key(0)]
    public Credit Credit { get; private set; } = Credit.UnsafeConstructor();

    /// <summary>
    /// Gets the credit identity.<br/>
    /// Thread-safety: Immutable.
    /// </summary>
    [Key(1)]
    public CreditIdentity CreditIdentity { get; private set; } = CreditIdentity.UnsafeConstructor();

    /// <summary>
    /// Gets the credit information.<br/>
    /// Thread-safety: Immutable instance.
    /// </summary>
    [Key(2)]
    public CreditInformation CreditInformation { get; private set; } = CreditInformation.UnsafeConstructor();

    [Key(3)]
    private OwnerDataPoint.GoshujinClass owners = new();

    #endregion

    public EquityCredit()
    {
    }

    public void Initialize(Credit credit, CreditIdentity creditIdentity)
    {
        this.Credit = credit;
        this.CreditIdentity = creditIdentity;
    }

    public ValueTask<OwnerData?> GetOwnerData(SignaturePublicKey ownerPublicKey)
    {
        return this.owners.TryGet(ownerPublicKey);
    }

    public OwnerDataPoint? GetOwnerDataPoint(SignaturePublicKey ownerPublicKey)
    {
        var point = this.owners.GetObject(ownerPublicKey);
        return point;
    }
}
