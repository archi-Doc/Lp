// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp.Services;

/// <summary>
/// The initial settings of the Lp network, stored in the file <see cref="Filename"/>. They have an effect only on the node of the holder of the Lp key, where <see cref="LpDogmaMachine"/> processes them.
/// </summary>
[TinyhandObject(ImplicitMemberNameAsKey = true)]
public partial record class LpDogma
{
    public const string Filename = "LpDogma";

    /// <summary>
    /// Defines a conversion of points of the Lp credit (<paramref name="LpPoint"/>) to points of the credit defined by the originator and the merger (<paramref name="DestinationPoint"/>). The linker is to sign the linkage between the two credits.
    /// </summary>
    [TinyhandObject(ImplicitMemberNameAsKey = true)]
    public partial record class Evol(
        Point LpPoint,
        Point DestinationPoint,
        SignaturePublicKey Originator,
        SignaturePublicKey Merger,
        SignaturePublicKey Linker)
    {
        // public long UpdatedMics { get; set; }

        public bool Validate()
        {
            if (this.LpPoint < 0 || this.LpPoint > LpConstants.MaxPoint)
            {
                return false;
            }

            if (this.DestinationPoint < 0 || this.DestinationPoint > LpConstants.MaxPoint)
            {
                return false;
            }

            if (!this.Originator.IsValid || !this.Merger.IsValid || !this.Linker.IsValid)
            {
                return false;
            }

            return true;
        }
    }

    /*[TinyhandObject(ImplicitMemberNameAsKey = true)]
    public partial record class CreditLink(
        Value Value1,
        Value Value2,
        SignaturePublicKey LinkerPublicKey)
    {
        public long UpdatedMics { get; set; }
    }

    [TinyhandObject(ImplicitMemberNameAsKey = true)]
    public partial record class Credential(
        SignaturePublicKey PublicKey,
        NetNode NetNode,
        Point Point)
    {
        public long UpdatedMics { get; set; }
    }

    [TinyhandObject(ImplicitMemberNameAsKey = true)]
    public partial record class Link(
        SignaturePublicKey LinkerPublicKey,
        Credit Credit1,
        Credit Credit2,
        Point Point)
    {
        public long UpdatedMics { get; set; }
    }*/

    public Evol[] Evols { get; set; } = [];

    /*public CreditLink[] CreditNet { get; set; } = [];

    public Credential[] Mergers { get; set; } = [];

    public Credential[] Linkers { get; set; } = [];

    public Link[] Links { get; set; } = [];*/
}
