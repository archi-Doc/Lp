// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The evidence for a <see cref="MergeableProof"/>, that is, for a transaction inside one credit.<br/>
/// The signing time of the proof identifies it in a collection. Not used yet, because <see cref="MergeableProof"/> has no derived class.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Integrality = true)]
public partial class MergeableEvidence : Evidence
{
    #region GoshujinClass

    /// <summary>
    /// A collection of <see cref="MergeableEvidence"/>, for example that of an owner (<see cref="OwnerData"/>).<br/>
    /// <see cref="Integrality"/> rejects evidence with a <see cref="MergeableEvidence.SignedMics"/> that the collection already contains; <c>Add()</c> does not.
    /// </summary>
    [TinyhandObject(External = true)]
    public partial class GoshujinClass
    {
    }

    #endregion

    #region Integrality

    /// <summary>
    /// Adds evidence, for example that received from another node, to a collection, if it passes the verification.<br/>
    /// Existing evidence is never replaced: the signing time identifies it, and a replacement would need a later one.
    /// </summary>
    public class Integrality : Integrality<MergeableEvidence.GoshujinClass, MergeableEvidence>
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

        /*public override int Trim(GoshujinClass goshujin, int integratedCount)
        {
            return base.Trim(goshujin, integratedCount);
        }*/
    }

    #endregion

    #region FieldAndProperty

    [Key(Evidence.ReservedKeyCount)]
    public MergeableProof Proof { get; protected set; }

    public override Proof BaseProof => this.Proof;

    public long SignedMics => this.Proof?.SignedMics ?? 0; // The key is read before a received evidence is validated.

    #endregion

    [Link(Primary = true, Unique = true, Type = ChainType.Unordered, TargetMember = "SignedMics")]
    public MergeableEvidence(MergeableProof proof)
    {
        this.Proof = proof;
    }
}
