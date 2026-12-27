// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The evidence of a <see cref="CredentialProof"/>, which nodes exchange to learn which mergers and linkers exist.<br/>
/// It cannot be signed or verified yet, because the proof names no credit whose mergers would sign the evidence.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Integrality = true, Isolation = IsolationLevel.Serializable)]
public partial class CredentialEvidence : Evidence
{
    #region GoshujinClass

    /// <summary>
    /// A collection of credentials. If <see cref="SyncAlias"/> is set, adding a credential registers its name as the <see cref="Alias"/> of its key, and removing it removes this alias. An existing alias is not changed.<br/>
    /// <see cref="SyncAlias"/> is not saved. Set it before credentials are added: the names of those that are already in the collection are not registered later, and aliases are only removed while it is set.
    /// </summary>
    [TinyhandObject(External = true)]
    public partial class GoshujinClass
    {
        [IgnoreMember]
        public bool SyncAlias { get; set; }
    }

    #endregion

    #region Integrality

    /// <summary>
    /// Defines how nodes synchronize credentials: a received one is accepted only if it is verified, and if its proof was signed later than that of the local one with the same key.<br/>
    /// Local ones that the other node does not have are kept.
    /// </summary>
    public class Integrality : Integrality<CredentialEvidence.GoshujinClass, CredentialEvidence>
    {
        public static readonly Integrality Default = new()
        {
            MaxItems = 1_000,
            RemoveIfItemNotFound = false,
        };

        public override bool Validate(CredentialEvidence.GoshujinClass goshujin, CredentialEvidence newItem, CredentialEvidence? oldItem)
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
    public CredentialProof Proof { get; protected set; }

    public override Proof BaseProof => this.Proof;

    public SignaturePublicKey CredentialKey => this.Proof?.GetSignatureKey() ?? default; // The key is read before a received evidence is validated.

    // public bool IsAuthorized => this.Proof.Value.Point > 0;

    #endregion

    [Link(Primary = true, Unique = true, Type = ChainType.Unordered, TargetMember = "CredentialKey")]
    public CredentialEvidence(CredentialProof credentialProof)
    {
        this.Proof = credentialProof;
    }

    protected void CredentialKeyLinkAdded()
    {
        if (this.Goshujin?.SyncAlias == true)
        {
            Alias.Instance.TryAdd(this.Proof.State.Name, this.CredentialKey);
        }
    }

    protected void CredentialKeyLinkRemoved()
    {
        if (this.Goshujin?.SyncAlias == true &&
            Alias.Instance.TryGetAliasFromPublicKey(this.CredentialKey, out var alias) &&
            alias == this.Proof.State.Name)
        {// TryAdd() does not replace an existing alias, so remove only the alias added by this evidence.
            Alias.Instance.Remove(this.CredentialKey);
        }
    }
}
