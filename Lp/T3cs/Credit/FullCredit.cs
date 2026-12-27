// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

#pragma warning disable SA1401

/// <summary>
/// The state of a credit, with the data of all its owners in one storage point.<br/>
/// It can be read by several threads, because a record in a collection never changes: <c>TryLock()</c> creates a copy, and <c>Commit()</c> replaces the record.
/// </summary>
[TinyhandObject(Structural = true)]
[ValueLinkObject(Isolation = IsolationLevel.RepeatableRead)]
public partial record FullCredit
{
    #region FieldAndProperty

    /// <summary>
    /// Gets the credit associated with this full credit.<br/>
    /// Thread-safety: Immutable.
    /// </summary>
    [Link(Primary = true, Unique = true, Type = ChainType.Unordered)]
    [Key(0)]
    public Credit Credit { get; private set; }

    /// <summary>
    /// Gets the credit information for this full credit.<br/>
    /// Thread-safety: Immutable instance.
    /// </summary>
    [Key(1)]
    public CreditInformation CreditInformation { get; private set; } = CreditInformation.UnsafeConstructor();

    /// <summary>
    /// Gets the storage point that contains the data of all owners.<br/>
    /// Thread-safety: the instance does not change, and its methods can be called by several threads.
    /// </summary>
    [Key(2)]
    public StoragePoint<OwnerData.GoshujinClass> Owners { get; private set; } = new();

    #endregion

    public FullCredit(Credit credit)
    {
        this.Credit = credit;
    }

    /// <summary>
    /// Checks whether the source owner has a linkage whose first proof has the same content as the specified proof.
    /// </summary>
    /// <param name="proof">The proof to find.</param>
    /// <returns><see langword="true"/> if there is such a linkage; <see langword="false"/> if there is none, or if the owner has no data.</returns>
    public async ValueTask<bool> ContainsAsync(EvolProof proof)
    {
        var ownerData = await this.GetOwnerData(proof.SourceValue.Owner).ConfigureAwait(false);
        if (ownerData is null)
        {
            return false;
        }

        // ownerData.Linkages.SourceKeyChain.TryGetValue(proof.SourceValue.Owner, out var linkage)
        foreach (var x in ownerData.Linkages.SourceKeyChain.Enumerate(proof.SourceValue.Owner))
        {
            if (x.Proof1 is EvolProof proof2 &&
                proof.ContentEquals(proof2))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the <see cref="OwnerData"/> for the specified owner public key.
    /// </summary>
    /// <param name="ownerPublicKey">The public key of the owner.</param>
    /// <returns>The <see cref="OwnerData"/> if found; otherwise, <c>null</c>.</returns>
    private async ValueTask<OwnerData?> GetOwnerData(SignaturePublicKey ownerPublicKey)
    {
        var ownerData = await this.Owners.TryGet().ConfigureAwait(false);
        if (ownerData is null)
        {
            return default;
        }

        return ownerData.TryGet(ownerPublicKey);
    }
}
