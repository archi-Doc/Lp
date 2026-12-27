// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Arc.Collections;
using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The linkages between credits that this node knows, with at most one linkage for each linker. The methods are thread-safe.
/// </summary>
[TinyhandObject]
public sealed partial class CredentialLinks
{
    [Key(0)]
    private LinkLinkage.GoshujinClass goshujin = new();

    public CredentialLinks()
    {
    }

    /// <summary>
    /// Removes the linkages that are not valid, for example because a proof has expired.
    /// </summary>
    public void Validate()
    {
        using (this.goshujin.LockObject.EnterScope())
        {
            TemporaryList<LinkLinkage> toDelete = default;
            foreach (var evidence in this.goshujin)
            {
                if (!evidence.Validate())
                {
                    toDelete.Add(evidence);
                }
            }

            foreach (var evidence in toDelete)
            {
                this.goshujin.Remove(evidence);
            }
        }
    }

    public bool TryGet(SignaturePublicKey linkerPublicKey, [MaybeNullWhen(false)] out LinkLinkage linkage)
    {
        using (this.goshujin.LockObject.EnterScope())
        {
            linkage = this.goshujin.LinkerPublicKeyChain.FindFirst(linkerPublicKey);
            return linkage is not null;
        }
    }

    /// <summary>
    /// Validates and verifies the linkage, and adds it or replaces an older one of the same linker.
    /// </summary>
    /// <param name="linkage">The linkage to add.</param>
    /// <returns><see langword="true"/> if the linkage was added; <see langword="false"/> if it is not valid, not newer than the existing one, or the collection is full.</returns>
    public bool TryAdd(LinkLinkage linkage)
        => LinkLinkage.Integrality.Default.IntegrateObject(this.goshujin, linkage) == IntegralityResult.Success; // Takes the lock, which is not reentrant.

    public BytePool.RentedMemory Differentiate(ReadOnlyMemory<byte> memory)
        => LinkLinkage.Integrality.Default.Differentiate(this.goshujin, memory);

    public Task<IntegralityResultAndCount> Integrate(IntegralityBrokerDelegate broker)
        => LinkLinkage.Integrality.Default.Integrate(this.goshujin, broker);

    public LinkLinkage[] ToArray()
        => this.goshujin.GetArray();
}
