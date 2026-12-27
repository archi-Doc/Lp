// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Arc.Collections;
using Lp.Logging;
using Lp.T3cs;
using Netsphere.Crypto;
using Netsphere.Stats;

#pragma warning disable SA1401

namespace Lp;

/// <summary>
/// The role of a node that manages credits and their owners.<br/>
/// It is inactive unless <see cref="Data.LpOptions.MergerCode"/> specifies its key. Until <see cref="Initialize"/> is called, <see cref="Initialized"/> is false and the methods return no data or a failure.
/// </summary>
public partial class Merger : MergerBase, IUnitPreparable, IUnitExecutable
{
    #region FieldAndProperty

    [MemberNotNullWhen(true, nameof(Configuration))]
    [MemberNotNullWhen(true, nameof(creditDataCrystal))]
    [MemberNotNullWhen(true, nameof(creditData))]
    [MemberNotNullWhen(true, nameof(equityCreditCrystal))]
    [MemberNotNullWhen(true, nameof(equityCreditPoints))]
    public override bool Initialized { get; protected set; }

    public MergerConfiguration? Configuration { get; protected set; }

    public MergerState State { get; protected set; } = new();

    public override string GetName() => this.Configuration?.Name ?? string.Empty;

    public override CredentialState GetState() => this.State;

    protected ICrystal<FullCredit.GoshujinClass>? creditDataCrystal;
    protected ICrystal<EquityCreditPoint.GoshujinClass>? equityCreditCrystal;
    protected FullCredit.GoshujinClass? creditData;
    protected EquityCreditPoint.GoshujinClass? equityCreditPoints;

    #endregion

    private const string NameSuffix = "_M";

    public Merger(UnitContext context, LogUnit logUnit, NetBase netBase, LpBase lpBase, NetStats netStats, DomainControl domainControl)
        : base(context, logUnit, netBase, lpBase, netStats, domainControl)
    {
    }

    public virtual void Initialize(CrystalControl crystalControl, SeedKey seedKey)
    {
        this.InitializeCredits(crystalControl, seedKey, "Merger", MergerConfiguration.MergerFilename, NameSuffix);

        /*crystalControl.CreateCrystal<CreditPoint.GoshujinClass>(new()
        {
            SaveFormat = SaveFormat.Binary,
            NumberOfHistoryFiles = 3,
            FileConfiguration = new GlobalFileConfiguration("Credits"),
            StorageConfiguration = new SimpleStorageConfiguration(new GlobalDirectoryConfiguration("Storage")),
        });*/

        this.Initialized = true;
    }

    async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
        if (!this.Initialized)
        {
            return;
        }

        // this.logger.GetWriter()?.Write(this.Information.ToString());

        if (this.Configuration.MergerType == MergerConfiguration.Type.Single)
        {// Single credit
            this.Configuration.SingleCredit ??= Credit.Default;
        }
        else
        {// Multi credit
        }

        this.logger.GetWriter()?.Write($"{this.Configuration.Name}: {this.PublicKey.ToString()}, Credits: {this.creditDataCrystal.Data.Count}+{this.equityCreditCrystal.Data.Count}/{this.Configuration.MaxCredits}");
    }

    async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
    }

    async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
    }

    async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
    {
        if (this.Initialized)
        {
            this.logger.GetWriter()?.Write("Terminated");
        }
    }

    /// <summary>
    /// The argument of <see cref="IMergerService.CreateCredit"/>. The proof must be signed with the key that authenticated the connection.
    /// </summary>
    [TinyhandObject]
    public partial record CreateCreditParams(
        [property: Key(0)] CreateCreditProof Proof);

    public ValueTask<EquityCredit?> GetEquityCredit(Credit credit)
    {
        if (!this.Initialized)
        {
            return default;
        }

        // var point = this.equityCreditPoints.GetObject(credit);
        return this.equityCreditPoints.TryGet(credit);
    }

    public EquityCreditPoint? GetEquityCreditPoint(Credit credit)
    {
        if (!this.Initialized)
        {
            return default;
        }

        return this.equityCreditPoints.GetObject(credit);
    }

    public async Task<(FullCredit? FullCredit, bool Created)> GetOrCreateCredit(CreditIdentity creditIdentity)
    {
        if (!this.Initialized)
        {
            return default;
        }

        var credit = creditIdentity.ToCredit();
        if (credit is null)
        {
            return default;
        }

        var fullCredit = this.creditData.TryGet(credit);
        if (fullCredit is not null)
        {
            return new(fullCredit, false);
        }

        using (var w = this.creditData.TryLock(credit, AcquisitionMode.CreateOnly))
        {
            if (w is not null)
            {// Newly created
                return new(w.Commit(), true);
            }
        }

        // Created by another thread while this method was running.
        fullCredit = this.creditData.TryGet(credit);
        return fullCredit is null ? default : new(fullCredit, false);
    }

    public async Task<T3csResult> CreateCredit(CreditIdentity creditIdentity)
    {
        if (!this.Initialized)
        {
            return T3csResult.UnknownError;
        }

        var credit = creditIdentity.ToCredit();
        if (credit is null)
        {
            return T3csResult.InvalidData;
        }

        if (credit.Mergers.Length != 1 ||
            !credit.Mergers[0].Equals(this.PublicKey))
        {
            return T3csResult.NotSupported;
        }

        using (var dataScope = await this.equityCreditPoints.TryLock(credit, AcquisitionMode.CreateOnly, ValueLinkSettings.LockTimeout, default, x =>
        {// TryGet() returns the data without the lock, so it must be complete when it is created.
            var obj = new EquityCredit();
            obj.Initialize(credit, creditIdentity);
            return obj;
        }).ConfigureAwait(false))
        {
            if (dataScope.IsCreated)
            {
                return T3csResult.Success;
            }
            else if (dataScope.Result == DataScopeResult.AlreadyExists)
            {
                return T3csResult.AlreadyExists;
            }
            else
            {// Timeout, Shutdown, etc.
                return T3csResult.UnknownError;
            }
        }
    }

    public async Task<T3csResultAndValue<Credit>> CreateCredit(CreateCreditParams param)
    {
        if (!this.Initialized)
        {
            return new(T3csResult.NoData);
        }
        else if (!param.Proof.ValidateAndVerify())
        {
            return new(T3csResult.InvalidData);
        }

        // Get LpData
        // var identifier = param.Proof.PublicKey.ToIdentifier();

        FullCredit? creditData;
        using (var w = this.creditData.TryLock(Credit.Default, AcquisitionMode.GetOrCreate))
        {
            if (w is null)
            {
                return new(T3csResult.NoData);
            }

            creditData = w.Commit();
        }

        if (creditData is null)
        {
            return new(T3csResult.NoData);
        }

        var mergerPublicKey = SeedKey.New(KeyOrientation.Signature).GetSignaturePublicKey();
        var creditIdentity = new CreditIdentity(default, param.Proof.PublicKey, [mergerPublicKey]);
        if (!Credit.TryCreate(creditIdentity, out var credit))
        {
            return new(T3csResult.UnknownError);
        }

        var borrowers = await creditData.Owners.TryGet();
        if (borrowers is null)
        {
            return new(T3csResult.NoData);
        }

        using (var w2 = borrowers.TryLock(param.Proof.PublicKey, AcquisitionMode.CreateOnly))
        {
            if (w2 is null)
            {
                return new(T3csResult.AlreadyExists, credit);
            }

            w2.Commit();
            return new(credit);
        }
    }

    public SeedKey SeedKey => this.seedKey;

    public FullCredit? GetCredit(Credit credit)
    {
        if (!this.Initialized)
        {
            return default;
        }

        return this.creditData.TryGet(credit);
    }

    public async ValueTask<OwnerData?> FindOwnerData(OwnerToken token)
    {
        if (!this.Initialized || token.Credit is null)
        {
            return null;
        }

        if (this.creditData.TryGet(token.Credit) is not { } creditData)
        {
            return null;
        }

        var owners = await creditData.Owners.TryGet().ConfigureAwait(false);
        if (owners is null)
        {
            return null;
        }

        return owners.TryGet(token.PublicKey);
    }

    /// <summary>
    /// Loads the configuration and the credits, and sets the name and the key. <see cref="Merger"/> and <see cref="T3cs.RelayMerger"/> differ only in the files and the name.
    /// </summary>
    /// <param name="crystalControl">Creates the crystals.</param>
    /// <param name="seedKey">The key of the merger.</param>
    /// <param name="directory">The directory of the credits and their storage.</param>
    /// <param name="configurationFilename">The name of the configuration file.</param>
    /// <param name="nameSuffix">Added to the node name if the configuration has no name.</param>
    [MemberNotNull(nameof(Configuration), nameof(creditDataCrystal), nameof(creditData), nameof(equityCreditCrystal), nameof(equityCreditPoints))]
    private protected void InitializeCredits(CrystalControl crystalControl, SeedKey seedKey, string directory, string configurationFilename, string nameSuffix)
    {
        var mergerStorage = new SimpleStorageConfiguration(new GlobalDirectoryConfiguration($"{directory}/Storage"));

        this.Configuration = crystalControl.CreateCrystal<MergerConfiguration>(new()
        {
            NumberOfHistoryFiles = 0, // 3
            FileConfiguration = new GlobalFileConfiguration(configurationFilename),
            RequiredForLoading = true,
        }).Data;

        this.creditDataCrystal = crystalControl.CreateCrystal<FullCredit.GoshujinClass>(new()
        {
            SaveFormat = SaveFormat.Binary,
            NumberOfHistoryFiles = 3,
            FileConfiguration = new GlobalFileConfiguration($"{directory}/Credits"),
            StorageConfiguration = mergerStorage,
        });

        this.equityCreditCrystal = crystalControl.CreateCrystal<EquityCreditPoint.GoshujinClass>(new()
        {
            SaveFormat = SaveFormat.Binary,
            NumberOfHistoryFiles = 3,
            FileConfiguration = new GlobalFileConfiguration($"{directory}/EquityCredits"),
            StorageConfiguration = mergerStorage,
        });

        if (string.IsNullOrEmpty(this.Configuration.Name))
        {
            this.Configuration.Name = CreateDefaultName(this.netBase.NetOptions.NodeName, nameSuffix);
        }

        this.creditData = this.creditDataCrystal.Data;
        this.equityCreditPoints = this.equityCreditCrystal.Data;
        this.seedKey = seedKey;
        this.PublicKey = this.seedKey.GetSignaturePublicKey();
    }
}
