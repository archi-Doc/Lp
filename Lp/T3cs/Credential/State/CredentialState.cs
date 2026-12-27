// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Lp.Services;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The state that a merger or a linker publishes in its <see cref="CredentialProof"/>: the address of its node, and its name.<br/>
/// <see cref="MergerBase.UpdateState"/> updates the state of each merger and linker of this node.
/// </summary>
[TinyhandUnion(0, typeof(MergerState))]
[TinyhandUnion(1, typeof(LinkerState))]
[TinyhandObject(ReservedKeyCount = CredentialState.ReservedKeyCount)]
public abstract partial class CredentialState
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public const int ReservedKeyCount = 2;

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialState"/> class.
    /// </summary>
    public CredentialState()
    {
    }

    #region FieldAndProperty

    [Key(0)]
    public NetNode? NetNode { get; set; }

    [Key(1)]
    public string Name { get; set; } = string.Empty;

    [IgnoreMember]
    public bool IsActive { get; set; }

    [MemberNotNullWhen(true, nameof(NetNode))]
    public bool IsValid =>
        this.NetNode is not null &&
        this.NetNode.Address.IsValidIpv4AndIpv6 &&
        this.NetNode.Validate() &&
        Alias.IsValid(this.Name);

    #endregion

    public override string ToString() => this.ToString(default);

    public string ToString(IConversionOptions? conversionOptions)
        => $"CredentialState: {this.Name} {this.NetNode}";
}
