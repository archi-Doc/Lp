// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Lp.Services;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;

namespace Lp.Services;

/// <summary>
/// Gets the keys that a user specifies as text, and connects to the merger of a credit as its owner.<br/>
/// It asks the user of the current scope, who can be remote, for passwords, and writes its messages to that user.
/// </summary>
public class LpService
{
    public enum ParseResultCode
    {
        Success,
        InvalidFormat,
        InvalidSeedKey,
        InvalidCredit,
        InvalidAuthority,
        AuthorityNotAvailable,
    }

    /// <summary>
    /// The result of <see cref="ParseAuthorityAndCredit"/>. The point is 0 if the text does not contain one.
    /// </summary>
    public readonly record struct ParseResult(ParseResultCode Code, SeedKey? SeedKey, Point Point, Credit? Credit)
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ParseResult"/> struct with the specified result code.
        /// </summary>
        /// <param name="code">The result code indicating the outcome of the parsing operation.</param>
        public ParseResult(ParseResultCode code)
            : this(code, null, default, null)
        {
        }

        /// <summary>
        /// Gets a value indicating whether the parsing was successful.
        /// </summary>
        /// <remarks>
        /// Returns <c>true</c> if <see cref="Code"/> is <see cref="ParseResultCode.Success"/>, and both <see cref="SeedKey"/> and <see cref="Credit"/> are not <c>null</c>.
        /// </remarks>
        [MemberNotNullWhen(true, nameof(SeedKey), nameof(Credit))]
        public bool IsSuccess => this.Code == ParseResultCode.Success && this.SeedKey is not null && this.Credit is not null;

        /// <summary>
        /// Gets a value indicating whether the parsing failed.
        /// </summary>
        /// <remarks>
        /// Returns <c>true</c> if <see cref="Code"/> is not <see cref="ParseResultCode.Success"/>, or either <see cref="SeedKey"/> or <see cref="Credit"/> is <c>null</c>.
        /// </remarks>
        [MemberNotNullWhen(false, nameof(SeedKey), nameof(Credit))]
        public bool IsFailure => this.Code != ParseResultCode.Success || this.SeedKey is null || this.Credit is null;
    }

    #region FieldAndProperty

    public VaultControl VaultControl { get; init; }

    public AuthorityControl AuthorityControl { get; init; }

    public NetTerminal NetTerminal { get; init; }

    public Credentials Credentials { get; init; }

    private readonly IServiceProvider serviceProvider;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly IConversionOptions conversionOptions;

    #endregion

    public LpService(IServiceProvider serviceProvider, IUserInterfaceService userInterfaceService, NetTerminal netTerminal, AuthorityControl authorityControl, VaultControl vaultControl, Credentials credentials)
    {
        this.serviceProvider = serviceProvider;
        this.userInterfaceService = userInterfaceService;
        this.NetTerminal = netTerminal;
        this.AuthorityControl = authorityControl;
        this.VaultControl = vaultControl;
        this.Credentials = credentials;

        this.conversionOptions = Alias.Instance;
    }

    public Task<ConnectionAndService<TService>> ConnectAndAuthenticate<TService>(Credit credit, SeedKey seedKey, CancellationToken cancellationToken)
        where TService : INetServiceWithOwner
    {
        var credential = this.ResolveMerger(credit);
        if (credential is null)
        {
            return Task.FromResult<ConnectionAndService<TService>>(new(NetResult.NotFound));
        }

        return this.ConnectAndAuthenticate<TService>(credential, seedKey, credit, cancellationToken);
    }

    public async Task<ConnectionAndService<TService>> ConnectAndAuthenticate<TService>(CredentialEvidence credentialEvidence, SeedKey seedKey, Credit? credit, CancellationToken cancellationToken)
        where TService : INetServiceWithOwner
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new(NetResult.Canceled);
        }

        if (credentialEvidence.Proof.State.NetNode is not { } netNode)
        {
            return new(NetResult.NoNetwork);
        }

        var connection = await this.NetTerminal.Connect(netNode).ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {// Canceled while connecting. Do not send a token of the owner.
            connection?.Dispose();
            return new(NetResult.Canceled);
        }

        if (connection is null)
        {
            this.userInterfaceService.WriteLine(Hashed.Error.Connect, netNode.ToString());
            return new(NetResult.Timeout);
        }

        var transferred = false;
        try
        {
            var service = connection.GetService<TService>();
            // var authenticationToken = AuthenticationToken.CreateAndSign(seedKey, connection);
            var ownerToken = OwnerToken.CreateAndSign(seedKey, connection, credit);
            var r = await service.Authenticate(ownerToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while authenticating
                return new(NetResult.Canceled);
            }

            if (r != NetResult.Success)
            {
                return new(r);
            }

            transferred = true;
            return new(connection, service);
        }
        finally
        {
            if (!transferred)
            {
                connection.Dispose();
            }
        }
    }

    public CredentialEvidence? ResolveMerger(Credit credit)
    {
        if (credit.MergerCount == 0)
        {
            return null;
        }

        this.Credentials.Nodes.TryGet(credit.Mergers[0], out var credentialEvidence);
        return credentialEvidence;
    }

    /// <summary>
    /// Parses the key and the credit of an owner, written as <c>Authority@Credit</c> or <c>PrivateKey@Credit</c>, with an optional point before the credit (<c>Authority#Point@Credit</c>).<br/>
    /// The key of an authority is the one that it derives for the credit. The password of the authority is requested if necessary.
    /// </summary>
    /// <param name="source">The text.</param>
    /// <param name="cancellationToken">The token to end the password prompt.</param>
    /// <returns>The key, the point and the credit, or the reason of the failure.</returns>
    public async Task<ParseResult> ParseAuthorityAndCredit(string source, CancellationToken cancellationToken = default)
    {
        SeedKey? seedKey = default;
        Authority? authority = default;
        Point point = default;

        var memory = source.AsMemory();
        if (memory.Length > 3 && memory.Span.StartsWith(SeedKeyHelper.PrivateKeyBracket))
        {// SeedKey@Identifier/Mergers
            if (!SeedKey.TryParse(memory.Span, out seedKey, out var read, this.conversionOptions))
            {
                return new(ParseResultCode.InvalidSeedKey);
            }

            memory = memory.Slice(read);
        }
        else if (memory.Length > 0 && memory.Span[0] != SeedKeyHelper.PublicKeyOpenBracket)
        {// Authority@Ideitifier/Mergers
            var index = memory.Span.IndexOfAny(LpConstants.PointSymbol, LpConstants.CreditSymbol);
            if (index < 0)
            {
                return new(ParseResultCode.InvalidFormat);
            }

            var authorityName = memory.Slice(0, index).ToString();
            authority = await this.AuthorityControl.GetAuthority(authorityName, null, cancellationToken).ConfigureAwait(false);
            if (authority is null)
            {// An authority that exists is not available if its password was not entered.
                return new(this.AuthorityControl.Exists(authorityName) ? ParseResultCode.AuthorityNotAvailable : ParseResultCode.InvalidAuthority);
            }

            memory = memory.Slice(index);
        }
        else
        {
            return new(ParseResultCode.InvalidFormat);
        }

        if (!TryParsePoint())
        {
            return new(ParseResultCode.InvalidFormat);
        }

        if (!Credit.TryParse(memory.Span, out var credit, out _, this.conversionOptions))
        {
            return new(ParseResultCode.InvalidCredit);
        }

        seedKey ??= authority?.GetSeedKey(credit);
        return new(ParseResultCode.Success, seedKey, point, credit);

        bool TryParsePoint()
        {
            if (memory.IsEmpty || memory.Span[0] != LpConstants.PointSymbol)
            {
                return true;
            }

            var creditIndex = memory.Span.IndexOf(LpConstants.CreditSymbol);
            if (creditIndex < 0 ||
                !Point.TryParse(memory.Span.Slice(1, creditIndex - 1), out point) ||
                point < LpConstants.MinPoint || point > LpConstants.MaxPoint)
            {
                return false;
            }

            memory = memory.Slice(creditIndex);
            return true;
        }
    }

    /// <summary>
    /// Gets the seed key of a code during the startup. The startup ends if the user cancels the input of the password.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The seed key, or <see langword="null"/> if there is no key for the code.</returns>
    /// <exception cref="PanicException">The code names an authority, but its password was not entered.</exception>
    public async Task<SeedKey?> GetSeedKeyForStartup(string code)
    {
        var seedKey = await this.GetSeedKeyFromCode(code).ConfigureAwait(false);
        if (seedKey is null && this.AuthorityControl.Exists(code))
        {
            throw new PanicException();
        }

        return seedKey;
    }

    /// <summary>
    /// Gets the key of a code. The code is <c>Merger</c>, <c>RelayMerger</c> or <c>Linker</c> for the key of this role if the node has it, the name of an authority, the name of a key in the vault, or a private key, in this order.<br/>
    /// The password of an authority is requested if necessary. The key is that of the authority itself, not of a credit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The token to end the password prompt.</param>
    /// <returns>The key, or <see langword="null"/> if there is none. The user has then been informed.</returns>
    public async Task<SeedKey?> GetSeedKeyFromCode(string code, CancellationToken cancellationToken = default)
    {
        SeedKey? seedKey;

        if (code.Equals("Merger", StringComparison.OrdinalIgnoreCase))
        {
            if (this.serviceProvider.GetService<Merger>() is { } merger &&
                merger.SeedKey.IsValid)
            {
                return merger.SeedKey;
            }
        }
        else if (code.Equals("RelayMerger", StringComparison.OrdinalIgnoreCase))
        {
            if (this.serviceProvider.GetService<RelayMerger>() is { } relayMerger &&
                relayMerger.SeedKey.IsValid)
            {
                return relayMerger.SeedKey;
            }
        }
        else if (code.Equals("Linker", StringComparison.OrdinalIgnoreCase))
        {
            if (this.serviceProvider.GetService<Linker>() is { } linker &&
                linker.SeedKey.IsValid)
            {
                return linker.SeedKey;
            }
        }

        // Authority
        if (await this.AuthorityControl.GetAuthority(code, null, cancellationToken).ConfigureAwait(false) is { } authority)
        {// Success
            return authority.GetSeedKey();
        }
        else if (this.AuthorityControl.Exists(code))
        {// The code names an authority, but its password was not entered. Do not use another key with the same name.
            this.userInterfaceService.WriteLine(LogLevel.Error, Hashed.Authority.NotAvailable, code);
            return default;
        }

        // Vault
        if (this.VaultControl.Root.TryGetObject<SeedKey>(code, out seedKey, out _))
        {// Success
            return seedKey;
        }

        // Raw string
        if (SeedKey.TryParse(code, out seedKey))
        {
            return seedKey;
        }

        this.userInterfaceService.WriteLine(LogLevel.Error, Hashed.Error.NoPrivateKey);
        return default;
    }
}
