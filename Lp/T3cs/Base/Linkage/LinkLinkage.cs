// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// A linkage that connects two credits through a linker, with a <see cref="LinkProof"/> for each credit.<br/>
/// <see cref="Integrality"/> keeps one linkage for each linker in a collection, for example in <see cref="CredentialLinks"/>; <c>Add()</c> does not check this.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.Serializable, Integrality = true)]
public partial class LinkLinkage : Linkage
{
    public static bool TryCreate(ContractableEvidence evidence1, ContractableEvidence evidence2, [MaybeNullWhen(false)] out LinkLinkage linkage)
        => TryCreate(() => new LinkLinkage(), evidence1, evidence2, out linkage);

    #region Integrality

    /// <summary>
    /// Adds linkages, for example those received from another node, to a collection, if they pass the verification.<br/>
    /// A linkage replaces that of the same linker only if its link time is later.
    /// </summary>
    public class Integrality : Integrality<LinkLinkage.GoshujinClass, LinkLinkage>
    {
        public static readonly Integrality Default = new()
        {
            MaxItems = 1_000,
            RemoveIfItemNotFound = false,
        };

        public override bool Validate(LinkLinkage.GoshujinClass goshujin, LinkLinkage newItem, LinkLinkage? oldItem)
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

    protected LinkLinkage()
        : base()
    {
    }

    [Link(Name = "CreditLink", Type = ChainType.Unordered)]
    public Credit Credit1 => base.Proof1.TryGetCredit(out var credit) ? credit : Credit.Default; // Credit.Default if the proof is hidden.

    // [Link(UnsafeTargetChain = "CreditLinkChain")]
    public Credit Credit2 => base.Proof2.TryGetCredit(out var credit) ? credit : Credit.Default;

    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    public SignaturePublicKey LinkerPublicKey => this.TryGetLinkerPublicKey(out var linkerPublicKey) ? linkerPublicKey : default;

    /// <summary>
    /// Gets the proof of the first contract. Use <see cref="Linkage.Proof1"/> of the base class if the proof can be hidden.
    /// </summary>
    /// <exception cref="InvalidCastException">The proof is hidden, or it is not a <see cref="LinkProof"/>.</exception>
    public new LinkProof Proof1 => (LinkProof)base.Proof1;

    /// <summary>
    /// Gets the proof of the second contract. Use <see cref="Linkage.Proof2"/> of the base class if the proof can be hidden.
    /// </summary>
    /// <exception cref="InvalidCastException">The proof is hidden, or it is not a <see cref="LinkProof"/>.</exception>
    public new LinkProof Proof2 => (LinkProof)base.Proof2;
}

/*[TinyhandObject]
public partial class LinkEvidence : Evidence
{
    [Key(Evidence.ReservedKeyCount)]
    public LinkProof LinkProof { get; private set; }

    public override Proof BaseProof => this.LinkProof;

    public LinkEvidence(LinkProof linkProof)
    {
        this.LinkProof = linkProof;
    }
}*/
