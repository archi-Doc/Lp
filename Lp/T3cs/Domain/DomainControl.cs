// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using Arc.Collections;
using Lp.Net;
using Lp.Services;
using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// Manages the domains of this node: adds, lists and removes them, and restores the saved ones at the start.<br/>
/// Each domain is identified by the hash of its certificate, and operated by a <see cref="Domain.DomainMachine"/>.
/// </summary>
[TinyhandObject(UseServiceProvider = true)]
public partial class DomainControl
{
    public const string Filename = "DomainControl";

    #region FieldAndProperty

    private readonly ILogger logger;
    private readonly ILogService logService;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;
    private readonly LpBase lpBase;
    private readonly CreditService creditService;
    private readonly NetUnit netUnit;
    private readonly BigMachine bigMachine;

    [Key(0)]
    private readonly ConcurrentDictionary<ulong, DomainData> domainHashToData = new();

    public DomainData[] DomainDataArray => this.domainHashToData.Values.ToArray(); // Not cached: a cached array could be replaced by a stale one while a domain is being added.

    #endregion

    public DomainControl(ILogService logService, CreditService creditService, ILogger<DomainControl> logger, IUserInterfaceService userInterfaceService, LpService lpService, LpBase lpBase, NetUnit netUnit, BigMachine bigMachine)
    {
        this.logService = logService;
        this.creditService = creditService;
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;
        this.lpBase = lpBase;
        this.netUnit = netUnit;
        this.bigMachine = bigMachine;
    }

    public void ListDomain()
    {
        foreach (var x in this.DomainDataArray)
        {
            this.userInterfaceService.WriteLine(x.ToString());
        }
    }

    public async Task Prepare(UnitContext unitContext)
    {
        // Commandline
        var domain = this.lpBase.Options.Domain;
        if (!string.IsNullOrEmpty(domain))
        {
            var result = await this.AddDomain(domain).ConfigureAwait(false);
            if (result != T3csResult.Success &&
                result != T3csResult.NoData)
            {// Without the seed key (e.g. a new data directory), only the domain is skipped, as with the stored domains below.
                throw new PanicException();
            }
        }

        // CrystalData
        List<ulong>? toDelete = default;
        foreach (var x in this.domainHashToData)
        {
            var domainAssignment = x.Value.DomainAssignment;
            if (!domainAssignment.Validate(ValidationOption.IgnoreExpiration))
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Domain.Invalid, domainAssignment.Name);
                toDelete ??= new();
                toDelete.Add(x.Key);
                continue;
            }

            SeedKey? seedKey = default;
            if (!string.IsNullOrEmpty(domainAssignment.Code))
            {
                seedKey = await this.lpService.GetSeedKeyForStartup(domainAssignment.Code).ConfigureAwait(false);
                if (seedKey is null)
                {
                    this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Domain.FailedToRetrieveSeedKey, domainAssignment.Name);
                    continue;
                }
            }

            this.AddDomainInternal(domainAssignment, seedKey);
            this.logger.GetWriter()?.Write(Hashed.Domain.Added, domainAssignment.Name);
        }

        if (toDelete is not null)
        {
            foreach (var x in toDelete)
            {
                this.TryRemoveDomain(x);
            }
        }

        this.netUnit.Services.EnableNetService<IDomainService>();
    }

    public Task<T3csResult> AddDomain(string text, bool verbose = true, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Task.FromResult(T3csResult.InvalidData);
        }

        var domainAssignment = StringHelper.DeserializeFromString<DomainAssignment>(text);
        if (domainAssignment is null)
        {
            if (verbose)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Domain.ParseError); // Not the text: its code can be a private key, and the logger also writes to the log file.
                this.userInterfaceService.WriteLine(StringHelper.SerializeToString(Example.DomainAssignment));
            }

            return Task.FromResult(T3csResult.InvalidData);
        }

        return this.AddDomain(domainAssignment, verbose, cancellationToken);
    }

    /// <summary>
    /// Adds a domain, or updates the domain with the same certificate, and creates its machine.
    /// </summary>
    /// <param name="domainAssignment">The domain. Its certificate is not verified. Without a code, the domain is added without its seed key.</param>
    /// <param name="verbose"><see langword="true"/> to log an error if the seed key is not found.</param>
    /// <param name="cancellationToken">The token to end the password prompt.</param>
    /// <returns><see cref="T3csResult.Success"/>, <see cref="T3csResult.NoData"/> if there is no key for the code, or <see cref="T3csResult.NotAuthenticated"/> if the password was not entered.</returns>
    public async Task<T3csResult> AddDomain(DomainAssignment domainAssignment, bool verbose = true, CancellationToken cancellationToken = default)
    {
        SeedKey? seedKey = default;
        if (!string.IsNullOrEmpty(domainAssignment.Code))
        {
            seedKey = await this.lpService.GetSeedKeyFromCode(domainAssignment.Code, cancellationToken).ConfigureAwait(false);
            if (seedKey is null)
            {
                if (verbose)
                {
                    this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Domain.FailedToRetrieveSeedKey, domainAssignment.Name);
                }

                return this.lpService.AuthorityControl.Exists(domainAssignment.Code) ? T3csResult.NotAuthenticated : T3csResult.NoData; // NotAuthenticated: the password was not entered.
            }
        }

        this.AddDomainInternal(domainAssignment, seedKey);
        return T3csResult.Success;
    }

    internal DomainData? GetDomainData(ulong domainHash)
    {
        if (this.domainHashToData.TryGetValue(domainHash, out var domainServiceClass))
        {
            return domainServiceClass;
        }

        return null;
    }

    internal DomainData AddDomainInternal(DomainAssignment domainAssignment, SeedKey? domainSeedKey)
    {
        var domainHash = domainAssignment.GetDomainHash();
        var serviceClass = this.domainHashToData.AddOrUpdate(
            domainHash,
            hash =>
            {
                var domainData = new DomainData(this.creditService, this.logService.GetLogger<DomainData>(), domainAssignment, domainSeedKey);
                return domainData;
            },
            (hash, original) =>
            {
                original.Initialize(this.creditService, this.logService.GetLogger<DomainData>(), domainAssignment, domainSeedKey);
                return original;
            });

        this.bigMachine.DomainMachine.GetOrCreate(domainHash); // After the data has been stored: a machine that finds no data terminates.
        return serviceClass;
    }

    internal bool TryRemoveDomain(string domainName)
    {
        var result = false;
        foreach (var x in this.DomainDataArray)
        {
            if (string.Equals(x.DomainAssignment.Name, domainName, StringComparison.InvariantCultureIgnoreCase))
            {
                if (this.TryRemoveDomain(x.DomainAssignment.GetDomainHash()))
                {
                    this.logger.GetWriter(LogLevel.Information)?.Write(Hashed.Domain.Removed, domainName);
                    result = true;
                }
            }
        }

        if (!result)
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Domain.NotFound, domainName);
        }

        return result;
    }

    internal bool TryRemoveDomain(ulong domainHash)
    {
        if (this.bigMachine.DomainMachine.TryGet(domainHash, out var machine))
        {
            machine.Terminate();
        }

        if (!this.domainHashToData.TryRemove(domainHash, out _))
        {
            return false;
        }

        return true;
    }
}
