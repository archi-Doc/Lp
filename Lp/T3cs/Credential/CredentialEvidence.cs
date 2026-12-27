// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

[TinyhandObject]
[ValueLinkObject(Integrality = true, Isolation = IsolationLevel.Serializable)]
public partial class CredentialEvidence : Evidence
{
    #region GoshujinClass

    [TinyhandObject(External = true)]
    public partial class GoshujinClass
    {
        [IgnoreMember]
        public bool SyncAlias { get; set; }
    }

    #endregion

    #region Integrality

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
