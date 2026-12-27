// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The answer to a <see cref="RequestMergeProof"/>: the mergers of the credit sign the request together with <see cref="Point"/>.<br/>
/// So far, only tests and the command <c>test</c> create it; the service <see cref="IDomainRoot"/>, which returns it, is not implemented.
/// </summary>
[TinyhandObject]
// [ValueLinkObject(Integrality = true)]
public partial class MergedEvidence : Evidence
{
    #region GoshujinClass

    /// <summary>
    /// A placeholder for a collection of <see cref="MergedEvidence"/>. It has no members while the ValueLinkObject attribute of that class is disabled.
    /// </summary>
    [TinyhandObject(External = true)]
    public partial class GoshujinClass
    {
    }

    #endregion

    #region Integrality

    /*public class Integrality : Integrality<MergeableEvidence.GoshujinClass, MergeableEvidence>
    {
        public static readonly Integrality Default = new()
        {
            MaxItems = 1_000,
            RemoveIfItemNotFound = false,
        };

        public override bool Validate(MergeableEvidence.GoshujinClass goshujin, MergeableEvidence newItem, MergeableEvidence? oldItem)
        {
            if (oldItem is not null &&
                oldItem.Proof.SignedMics >= newItem.Proof.SignedMics)
            {
                return false;
            }

            if (!newItem.ValidateAndVerify(default))
            {
                return false;
            }

            return true;
        }

        public override int Trim(GoshujinClass goshujin, int integratedCount)
        {
            return base.Trim(goshujin, integratedCount);
        }
    }*/

    #endregion

    #region FieldAndProperty

    [Key(Evidence.ReservedKeyCount)]
    public RequestMergeProof Proof { get; protected set; }

    [Key(Evidence.ReservedKeyCount + 1)]
    public Point Point { get; protected set; }

    public override Proof BaseProof => this.Proof;

    // public long SignedMics => this.Proof.SignedMics;

    #endregion

    // [Link(Primary = true, Unique = true, Type = ChainType.Unordered, TargetMember = "SignedMics")]
    public MergedEvidence(RequestMergeProof proof, Point point)
    {
        this.Proof = proof;
        this.Point = point;
    }
}
