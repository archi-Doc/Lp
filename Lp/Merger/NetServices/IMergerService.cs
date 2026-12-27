// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The public service of a <see cref="Merger"/>. To create a credit, the connection must have been authenticated with the key that signs the proof.
/// </summary>
[NetService]
public partial interface IMergerService : INetServiceWithOwner
{
    Task<InformationResult?> GetInformation();

    // [TinyhandObject]
    // public partial record InformationResult([property: Key(0)] string Name);

    /// <summary>
    /// The information that a merger gives to every client.
    /// </summary>
    [TinyhandObject]
    public partial record InformationResult
    {
        public InformationResult()
        {
        }

        [Key(0)]
        [MaxLength(16)]
        public partial string MergerName { get; set; } = string.Empty;
    }

    Task<T3csResultAndValue<Credit>> CreateCredit(Merger.CreateCreditParams param);
}

[NetObject]
internal class MergerServiceAgent : MergerServiceAgentBase, IMergerService
{
    public MergerServiceAgent(Merger merger)
        : base(merger)
    {
    }
}

/// <summary>
/// Implements the methods of <see cref="IMergerService"/> without declaring the interface,<br/>
/// because only one [NetObject] (including its base classes) can implement a service interface.
/// </summary>
internal abstract class MergerServiceAgentBase
{
    private readonly Merger merger;
    private OwnerToken? ownerToken;
    private OwnerData? ownerData;

    protected MergerServiceAgentBase(Merger merger)
    {
        this.merger = merger;
    }

    public async Task<IMergerService.InformationResult?> GetInformation()
    {
        if (!this.merger.Initialized)
        {
            return default;
        }

        return this.merger.Configuration.ToInformationResult();
    }

    public Task<T3csResultAndValue<Credit>> CreateCredit(Merger.CreateCreditParams param)
    {
        if (param.Proof is null ||
            !TransmissionContext.Current.AuthenticationTokenEquals(param.Proof.PublicKey))
        {
            return Task.FromResult(new T3csResultAndValue<Credit>(T3csResult.NotAuthenticated));
        }

        /*if (!TransmissionContext.Current.TryGetAuthenticationToken(out var token))
        {
            return new(new T3CSResultAndValue<Credit>(T3CSResult.NotAuthenticated));
        }

        if (!token.PublicKey.Equals(param.Proof.PublicKey))
        {
            return new(new T3CSResultAndValue<Credit>(T3CSResult.InvalidProof));
        }*/

        return this.merger.CreateCredit(param);
    }

    public async Task<NetResult> Authenticate(OwnerToken token)
    {
        var serverConnection = TransmissionContext.Current.ServerConnection;
        if (!token.ValidateAndVerify(serverConnection))
        {
            return NetResult.NotAuthenticated;
        }

        if (token.Credit is null)
        {
            return NetResult.InvalidData;
        }

        var ownerData = await this.merger.FindOwnerData(token);
        if (ownerData is null)
        {
            return NetResult.NotFound;
        }

        this.ownerToken = token;
        this.ownerData = ownerData;

        return NetResult.Success;
    }
}
