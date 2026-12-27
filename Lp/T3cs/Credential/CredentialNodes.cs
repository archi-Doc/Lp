// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Arc.Collections;
using Netsphere.Crypto;
using ValueLink.Integrality;

namespace Lp.T3cs;

/// <summary>
/// The mergers and linkers that this node knows, by their public key. The methods are thread-safe.<br/>
/// A key is authorized while its credential is in this collection. Expired credentials are removed only when the data is loaded.<br/>
/// The name of a credential is registered as the <see cref="Alias"/> of its key, unless one of them is already in use.
/// </summary>
[TinyhandObject]
public sealed partial class CredentialNodes
{
    [Key(0)]
    private CredentialEvidence.GoshujinClass goshujin = new();

    public CredentialNodes()
    {
        this.goshujin.SyncAlias = true;
    }

    public bool CheckAuthorization(Credit credit)
    {
        if (credit.MergerCount == 0)
        {// An empty credit is never authorized.
            return false;
        }

        using (this.goshujin.LockObject.EnterScope())
        {
            foreach (var x in credit.Mergers)
            {
                if (!this.CheckAuthorizationInternal(x))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public bool CheckAuthorization(SignaturePublicKey publicKey)
    {
        using (this.goshujin.LockObject.EnterScope())
        {
            if (!this.CheckAuthorizationInternal(publicKey))
            {
                return false;
            }
        }

        return true;
    }

    public bool TryGet(SignaturePublicKey key, [MaybeNullWhen(false)] out CredentialEvidence credentialEvidence)
    {
        using (this.goshujin.LockObject.EnterScope())
        {
            credentialEvidence = this.goshujin.CredentialKeyChain.FindFirst(key);
            return credentialEvidence is not null;
        }
    }

    /// <summary>
    /// Validates and verifies the evidence, and adds it or replaces an older one with the same key.
    /// </summary>
    /// <param name="evidence">The evidence to add.</param>
    /// <returns><see langword="true"/> if the evidence was added; <see langword="false"/> if it is not valid, not newer than the existing one, or the collection is full.</returns>
    public bool TryAdd(CredentialEvidence evidence)
        => CredentialEvidence.Integrality.Default.IntegrateObject(this.goshujin, evidence) == IntegralityResult.Success; // Takes the lock, which is not reentrant.

    public BytePool.RentedMemory Differentiate(ReadOnlyMemory<byte> memory)
        => CredentialEvidence.Integrality.Default.Differentiate(this.goshujin, memory);

    public Task<IntegralityResultAndCount> Integrate(IntegralityBrokerDelegate broker)
        => CredentialEvidence.Integrality.Default.Integrate(this.goshujin, broker);

    public CredentialEvidence[] ToArray()
        => this.goshujin.GetArray();

    internal void Validate()
    {
        using (this.goshujin.LockObject.EnterScope())
        {
            TemporaryList<CredentialEvidence> toDelete = default;
            foreach (var evidence in this.goshujin)
            {
                if (!evidence.Validate(default))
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

    private bool CheckAuthorizationInternal(SignaturePublicKey publicKey)
    {
        if (!publicKey.Validate())
        {
            return false;
        }

        var credentialEvidence = this.goshujin.CredentialKeyChain.FindFirst(publicKey);
        if (credentialEvidence is null)
        {
            return false;
        }

        return true; // return credentialEvidence.IsAuthorized;
    }
}
