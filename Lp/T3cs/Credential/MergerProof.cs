// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// Proves that a merger is valid, or that it is no longer valid. Nothing creates or checks it yet.<br/>
/// It is signed with the Lp key, which can enable and disable the merger, or with the key of the merger, which can only disable it (purge).
/// </summary>
[TinyhandObject]
[ValueLinkObject(Integrality = true, Isolation = IsolationLevel.Serializable)]
public sealed partial class MergerProof : Proof
{
    #region Integrality

    /// <summary>
    /// Defines how nodes synchronize merger proofs. Not used yet.<br/>
    /// A received one is accepted only if it is verified, and if it was signed later than the local one for the same merger (<see cref="MergerKey"/>), whichever key signed it.<br/>
    /// Local ones that the other node does not have are kept.
    /// </summary>
    public class Integrality : Integrality<GoshujinClass, MergerProof>
    {
        public static readonly Integrality Default = new()
        {
            MaxItems = 1_000,
            RemoveIfItemNotFound = false,
        };

        public override bool Validate(GoshujinClass goshujin, MergerProof newItem, MergerProof? oldItem)
        {
            if (oldItem is not null &&
                oldItem.SignedMics >= newItem.SignedMics)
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

    #region FieldAndProperty

    [Key(ReservedKeyCount + 0)]
    public SignaturePublicKey MergerKey { get; private set; }

    [Key(ReservedKeyCount + 1)]
    public bool UseLpKey { get; private set; }

    [Key(ReservedKeyCount + 2)]
    public bool Validity { get; private set; }

    public override SignaturePublicKey GetSignatureKey()
        => this.UseLpKey ? LpConstants.LpPublicKey : this.MergerKey;

    public override int MaxValiditySeconds => 3600 * 24 * 1;

    #endregion

    [Link(Primary = true, Unique = true, Type = ChainType.Unordered, TargetMember = nameof(MergerKey))]
    public MergerProof(SignaturePublicKey mergerKey)
    {// Purge
        this.MergerKey = mergerKey;
        this.UseLpKey = false;
        this.Validity = false;
    }

    public MergerProof(SignaturePublicKey mergerKey, bool validity)
    {
        this.MergerKey = mergerKey;
        this.UseLpKey = true;
        this.Validity = validity;
    }

    public override bool PrepareForSigning(ref SignaturePublicKey publicKey, int validitySeconds)
    {
        if (this.UseLpKey)
        {
            if (!LpConstants.LpPublicKey.Equals(ref publicKey))
            {
                return false;
            }
        }
        else
        {
            if (!this.MergerKey.Equals(ref publicKey))
            {
                return false;
            }
        }

        return base.PrepareForSigning(ref publicKey, validitySeconds);
    }

    public override bool Validate(ValidationOption validationOptions)
    {
        if (!base.Validate(validationOptions))
        {
            return false;
        }

        if (!this.MergerKey.Validate())
        {
            return false;
        }

        if (!this.UseLpKey && this.Validity)
        {// Non Lp key & valid
            return false;
        }

        return true;
    }
}
