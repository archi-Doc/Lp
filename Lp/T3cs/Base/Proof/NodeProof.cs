// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Announces the address of a node, to register it in a domain. So far, only commented-out code uses it.<br/>
/// Any key can sign it, so it does not prove that the key belongs to the node.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.Serializable)]
public partial class NodeProof : ProofWithPublicKey
{
    public static readonly long DefaultValidMics = Mics.FromDays(10);

    public static readonly int DefaultValiditySeconds = Seconds.FromDays(10);

    [Link(Primary = true, Type = ChainType.Unordered, TargetMember = nameof(PublicKey))]
    public NodeProof(SignaturePublicKey publicKey, NetNode netNode)
        : base(publicKey)
    {
        this.NetNode = netNode;
    }

    [Link(Type = ChainType.Ordered)]
    public long PriorityMics => this.IsAuthorized ? this.SignedMics : this.SignedMics >> 1;

    [Key(ProofWithPublicKey.ReservedKeyCount)]
    public NetNode NetNode { get; private set; }

    [Key(ProofWithPublicKey.ReservedKeyCount + 1)]
    public bool IsAuthorized { get; set; }

    public override bool Validate(ValidationOption validationOptions)
    {
        if (!base.Validate(validationOptions))
        {
            return false;
        }

        return this.NetNode is not null && this.NetNode.Validate();
    }
}
