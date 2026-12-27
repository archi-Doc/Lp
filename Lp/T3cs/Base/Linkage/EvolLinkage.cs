// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The linkage for an evol, which converts a value in one credit into a value in another.<br/>
/// <see cref="Integrality"/> keeps one linkage for each linker in a collection; <c>Add()</c> does not check this.<br/>
/// Unfinished: <c>TryCreate()</c> accepts an <see cref="EvolProof"/>, but <see cref="Proof1"/>, <see cref="Proof2"/> and a collection need a <see cref="LinkProof"/>.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.Serializable, Integrality = true)]
public partial class EvolLinkage : Linkage
{
    public static bool TryCreate(ContractableEvidence evidence1, ContractableEvidence evidence2, [MaybeNullWhen(false)] out EvolLinkage linkage)
        => TryCreate(() => new EvolLinkage(), evidence1, evidence2, out linkage);

    #region Integrality

    /// <summary>
    /// Adds linkages, for example those received from another node, to a collection, if they pass the verification.<br/>
    /// A linkage replaces that of the same linker only if its link time is later.
    /// </summary>
    public class Integrality : Integrality<EvolLinkage.GoshujinClass, EvolLinkage>
    {
        public static readonly Integrality Default = new()
        {
            MaxItems = 1_000,
            RemoveIfItemNotFound = false,
        };

        public override bool Validate(EvolLinkage.GoshujinClass goshujin, EvolLinkage newItem, EvolLinkage? oldItem)
        {
            if (oldItem is not null &&
                oldItem.LinkedMics >= newItem.LinkedMics)
            {
                return false;
            }

            if (!newItem.ValidateAndVerify())
            {
                return false;
            }

            return true;
        }

        /*public override int Trim(GoshujinClass goshujin, int integratedCount)
        {
            return base.Trim(goshujin, integratedCount);
        }*/
    }

    #endregion

    protected EvolLinkage()
        : base()
    {
    }

    [Link(Name = "CreditLink", Type = ChainType.Unordered)]
    public Credit Credit1 => this.Proof1.Value.Credit;

    // [Link(UnsafeTargetChain = "CreditLinkChain")]
    public Credit Credit2 => this.Proof2.Value.Credit;

    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    public SignaturePublicKey LinkerPublicKey => this.Proof1.LinkerPublicKey;

    /// <summary>
    /// Gets the proof of the first contract. Use <see cref="Linkage.Proof1"/> of the base class if the proof can be hidden or of another type.
    /// </summary>
    /// <exception cref="InvalidCastException">The proof is hidden, or it is not a <see cref="LinkProof"/>.</exception>
    public new LinkProof Proof1 => (LinkProof)base.Proof1;

    /// <summary>
    /// Gets the proof of the second contract. Use <see cref="Linkage.Proof2"/> of the base class if the proof can be hidden or of another type.
    /// </summary>
    /// <exception cref="InvalidCastException">The proof is hidden, or it is not a <see cref="LinkProof"/>.</exception>
    public new LinkProof Proof2 => (LinkProof)base.Proof2;
}
