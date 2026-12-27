// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// The storage point of a credit: the state of the credit is loaded on demand and saved separately. <see cref="Services.CreditService"/> creates it.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.ReadCommitted)]
public partial class CreditPoint : StoragePoint<CreditBase>
{
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    [Key(1)]
    public Credit Credit { get; private set; }

    public CreditPoint(Credit credit)
        : base()
    {
        this.Credit = credit;
    }

    /// <summary>
    /// The collection of the credits. The unit saves it as a crystal, and provides it by dependency injection.
    /// </summary>
    public partial class GoshujinClass
    {
    }
}

/// <summary>
/// The base class of the states that a <see cref="CreditPoint"/> can hold.<br/>
/// A derived class must be added to the union of this class. Otherwise, its data is lost without an error when it is saved.
/// </summary>
[TinyhandUnion(0, typeof(EquityCredit))]
public abstract partial record class CreditBase
{
}
