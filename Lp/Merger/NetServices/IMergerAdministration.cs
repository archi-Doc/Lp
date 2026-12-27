// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Lets the holder of the remote key administrate a merger, as the command <c>merger-admin</c> does.<br/>
/// Call <see cref="Authenticate"/> first, with the key of <see cref="Data.LpOptions.RemotePublicKey"/>. Otherwise, the other methods return <see cref="T3csResult.NotAuthenticated"/> or an invalid key.
/// </summary>
[NetService]
public partial interface IMergerAdministration : INetService
{
    Task<NetResultAndValue<ConnectionAgreement?>> Authenticate(AuthenticationToken token);

    Task<T3csResult> CreateCredit(CreditIdentity creditIdentity);

    Task<SignaturePublicKey> GetMergerKey();

    /// <summary>
    /// Not implemented yet. The method ignores the domain.
    /// </summary>
    /// <param name="domainAssignment">The domain to be assigned to the merger.</param>
    /// <returns><see cref="T3csResult.NotSupported"/>, or <see cref="T3csResult.NotAuthenticated"/> without an authentication.</returns>
    Task<T3csResult> AssignDomain(DomainAssignment domainAssignment);
}

/// <summary>
/// Implements <see cref="IMergerAdministration"/>. Each connection has its own instance, so an authentication applies only to its connection.
/// </summary>
[NetObject]
public class MergerAdministrationAgent : IMergerAdministration
{
    public LpBase LpBase { get; }

    public Merger Merger { get; }

    public bool IsAuthenticated { get; private set; }

    public MergerAdministrationAgent(LpBase lpBase, Merger merger)
    {
        this.LpBase = lpBase;
        this.Merger = merger;
    }

    async Task<NetResultAndValue<ConnectionAgreement?>> IMergerAdministration.Authenticate(AuthenticationToken token)
    {
        var serverConnection = TransmissionContext.Current.ServerConnection;
        if (!token.ValidateAndVerify(serverConnection) ||
            !token.PublicKey.Equals(this.LpBase.RemotePublicKey))
        {
            return new(NetResult.NotAuthenticated);
        }

        this.IsAuthenticated = true;

        return new((ConnectionAgreement?)default);
    }

    Task<T3csResult> IMergerAdministration.CreateCredit(CreditIdentity creditIdentity)
    {
        if (!this.IsAuthenticated)
        {
            return Task.FromResult(T3csResult.NotAuthenticated);
        }

        return this.Merger.CreateCredit(creditIdentity);
    }

    async Task<SignaturePublicKey> IMergerAdministration.GetMergerKey()
    {
        if (!this.IsAuthenticated)
        {
            return default;
        }

        return this.Merger.PublicKey;
    }

    Task<T3csResult> IMergerAdministration.AssignDomain(DomainAssignment domainAssignment)
    {
        if (!this.IsAuthenticated)
        {
            return Task.FromResult(T3csResult.NotAuthenticated);
        }

        return Task.FromResult(T3csResult.NotSupported);
    }
}
