// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Logging;
using Lp.T3cs;
using Netsphere.Crypto;
using Netsphere.Stats;

#pragma warning disable SA1401

namespace Lp;

/// <summary>
/// The base of <see cref="Merger"/> and <see cref="Linker"/>: the key, the name and the state of a role.<br/>
/// <see cref="UpdateState"/> marks the role as active only while the address of the node is known and other nodes can connect to it directly.
/// </summary>
public abstract partial class MergerBase : UnitBase
{
    #region FieldAndProperty

    public abstract bool Initialized { get; protected set; }

    public abstract string GetName();

    public abstract CredentialState GetState();

    public SignaturePublicKey PublicKey { get; protected set; }

    protected ILogger logger;
    protected ModestLogger modestLogger;
    protected NetBase netBase;
    protected LpBase lpBase;
    protected NetStats netStats;
    protected DomainControl domainControl;
    protected SeedKey seedKey = SeedKey.Invalid;
    protected long lastRegisteredMics;

    #endregion

    public MergerBase(UnitContext context, LogUnit logUnit, NetBase netBase, LpBase lpBase, NetStats netStats, DomainControl domainControl)
        : base(context)
    {
        this.logger = logUnit.RootLogService.GetLogger(this.GetType());
        this.modestLogger = new(this.logger);
        this.modestLogger.SetSuppressionTime(TimeSpan.FromSeconds(5));
        this.netBase = netBase;
        this.lpBase = lpBase;
        this.netStats = netStats;
        this.domainControl = domainControl;
    }

    public async Task UpdateState()
    {
        if (!this.Initialized)
        {
            return;
        }

        // Check net node
        var state = this.GetState();
        state.NetNode = this.netStats.OwnNetNode;
        state.Name = this.GetName();
        if (state.NetNode is null)
        {
            state.IsActive = false;
            this.modestLogger.NonConsecutive(Hashed.Error.NoFixedNode, LogLevel.Error)?.Write(Hashed.Error.NoFixedNode);
            return;
        }

        // Check node type
        if (this.netStats.OwnNodeType != NodeType.Direct)
        {
            state.IsActive = false;
            this.modestLogger.NonConsecutive(Hashed.Error.NoDirectConnection, LogLevel.Error)?.Write(Hashed.Error.NoDirectConnection);
            return;
        }

        // Active
        this.modestLogger.ResetNonConsecutive(); // Log the errors above again if they recur.
        if (!state.IsActive)
        {
            state.IsActive = true;
            this.logger.GetWriter(LogLevel.Information)?.Write("Activated");
        }

        /*if (state.IsActive && state.NetNode.Address.IsValidIpv4AndIpv6)
        {
            if (!MicsRange.FromPastToFastCorrected(Mics.FromDays(1)).IsWithin(this.lastRegisteredMics))
            {
                this.lastRegisteredMics = Mics.FastCorrected;

                var nodeProof = new NodeProof(this.PublicKey, state.NetNode);
                this.seedKey.TrySign(nodeProof, NodeProof.DefaultValiditySeconds);
                var result = await this.domainControl.RegisterNodeToDomain(nodeProof).ConfigureAwait(false);

                this.logger.GetWriter(LogLevel.Information)?.Write(Hashed.Merger.Registration, result);
                if (result == NetResult.Success)
                {
                    // this.logger.GetWriter(LogLevel.Information)?.Write(this.State.NetNode.ToString());
                }
            }
        }*/
    }

    /// <summary>
    /// Creates the name of a role that has no configured name. A long node name is shortened, so that the name keeps the suffix that distinguishes the roles.
    /// </summary>
    /// <param name="nodeName">The name of the node.</param>
    /// <param name="nameSuffix">The suffix of the role.</param>
    /// <returns>The name, which is not longer than <see cref="Alias.MaxAliasLength"/>.</returns>
    internal static string CreateDefaultName(string nodeName, string nameSuffix)
        => string.Concat(nodeName.AsSpan(0, Math.Min(nodeName.Length, Alias.MaxAliasLength - nameSuffix.Length)), nameSuffix);
}
