// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;
using Netsphere.Stats;

namespace Lp.T3cs;

public class RelayMerger : Merger
{
    private const string NameSuffix = "_RM";

    public RelayMerger(UnitContext context, LogUnit logUnit, NetBase netBase, LpBase lpBase, NetStats netStats, DomainControl domainControl)
        : base(context, logUnit, netBase, lpBase, netStats, domainControl)
    {
        this.logger = logUnit.RootLogService.GetLogger<RelayMerger>();
    }

    #region FieldAndProperty

    private ICrystal<RelayStatus.GoshujinClass>? relayStatusCrystal;
    private RelayStatus.GoshujinClass? relayStatusData;

    [MemberNotNullWhen(true, nameof(relayStatusCrystal))]
    [MemberNotNullWhen(true, nameof(relayStatusData))]
    public override bool Initialized { get; protected set; }

    #endregion

    public override void Initialize(CrystalControl crystalControl, SeedKey seedKey)
    {
        this.InitializeCredits(crystalControl, seedKey, "RelayMerger", MergerConfiguration.RelayMergerFilename, NameSuffix);

        this.relayStatusCrystal = crystalControl.CreateCrystal<RelayStatus.GoshujinClass>(new()
        {
            SaveFormat = SaveFormat.Binary,
            NumberOfHistoryFiles = 0,
            FileConfiguration = new GlobalFileConfiguration("Relay/Status"),
        });

        this.relayStatusData = this.relayStatusCrystal.Data;

        this.Initialized = true;
    }

    public async Task<RelayStatus?> GetRelayStatus(Credit relayCredit)
    {
        if (!this.Initialized)
        {
            return default;
        }

        return this.relayStatusData.TryGet(relayCredit);
    }
}
