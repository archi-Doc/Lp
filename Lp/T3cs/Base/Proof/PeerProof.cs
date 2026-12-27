// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Announces the signer as a peer of a domain. It is valid for one day at most. So far, only tests and benchmarks create it.<br/>
/// Any key can sign it, and it does not name the domain, so it does not prove membership.
/// </summary>
[TinyhandObject]
[ValueLinkObject(Isolation = IsolationLevel.Serializable)]
public partial class PeerProof : ProofWithPublicKey
{
    private const int MaxRandom = 100;

    /// <summary>
    /// The announced peers of a domain.<br/>
    /// The collection accepts several proofs for the same key, so remove the old proof before you add a new one.
    /// </summary>
    [TinyhandObject(External = true)]
    public partial class GoshujinClass
    {
        /// <summary>
        /// Gets one of the first 100 proofs at random. The caller must hold the lock (<c>LockObject</c>).
        /// </summary>
        /// <returns>The proof, or <c>null</c> if the collection is empty.</returns>
        public PeerProof? GetRandomInternal()
        {// LockObject
            var node = this.LinkedListChain.First;
            if (node is null)
            {
                return null;
            }

            var count = RandomVault.Default.NextInt32(Math.Min(this.LinkedListChain.Count, MaxRandom));
            while (count-- > 0)
            {
                node = node!.LinkedListLink.Next;
            }

            return node;
        }
    }

    [Link(Primary = true, Type = ChainType.LinkedList, Name = "LinkedList")]
    [Link(Unique = true, Type = ChainType.Unordered, TargetMember = nameof(PublicKey))]
    public PeerProof(SignaturePublicKey publicKey)
        : base(publicKey)
    {
    }

    public SignaturePublicKey PeerPublicKey => this.PublicKey;

    public override int MaxValiditySeconds => Seconds.FromDays(1);
}
