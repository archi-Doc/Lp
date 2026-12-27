// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Netsphere.Crypto;

namespace Lp.Services;

/// <summary>
/// Creates, removes and gets the instances of <see cref="Authority"/> in the vault. If a password is necessary, the user is asked for it.
/// </summary>
public class AuthorityControl
{
    public const string VaultPrefix = "Authority\\";

    #region FieldAndProperty

    private readonly IUserInterfaceService userInterfaceService;
    private readonly VaultControl vaultControl;

    #endregion

    public AuthorityControl(IUserInterfaceService userInterfaceService, VaultControl vaultControl)
    {
        this.userInterfaceService = userInterfaceService;
        this.vaultControl = vaultControl;
    }

    public async Task<SeedKey?> GetLpSeedKey(ILogger? logger, CancellationToken cancellationToken = default)
    {
        var authority = await this.GetLpAuthority(logger, cancellationToken).ConfigureAwait(false);
        return authority?.GetSeedKey();
    }

    public async Task<Authority?> GetLpAuthority(ILogger? logger, CancellationToken cancellationToken = default)
    {
        var name = LpConstants.DomainKeyAlias;

        var authority = await this.GetAuthority(name, null, cancellationToken).ConfigureAwait(false);
        if (authority is null)
        {
            this.LogFailure(logger, name);
            return default;
        }

        var publicKey = authority.GetSignaturePublicKey();
        if (!publicKey.Equals(LpConstants.LpPublicKey))
        {
            logger?.GetWriter(LogLevel.Error)?.Write(Hashed.Authority.KeyMismatch);
            return default;
        }

        return authority;
    }

    public async Task<SeedKey?> GetSeedKey(string name, CancellationToken cancellationToken = default)
    {
        var authority = await this.GetAuthority(name, null, cancellationToken).ConfigureAwait(false);
        return authority?.GetSeedKey();
    }

    /// <summary>
    /// Logs that <see cref="GetAuthority(string, string?, CancellationToken)"/> returned <c>null</c>: the authority does not exist, or its password was not entered.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The name of the authority.</param>
    public void LogFailure(ILogger? logger, string name)
        => logger?.GetWriter(LogLevel.Error)?.Write(this.Exists(name) ? Hashed.Authority.NotAvailable : Hashed.Authority.NotFound, name);

    /// <summary>
    /// Gets an authority by name, and asks the user for its password if necessary.
    /// </summary>
    /// <param name="name">The name of the authority.</param>
    /// <param name="password">
    /// If it is not <see langword="null"/>, the authority is returned only if the password is correct, and the user is never asked.<br/>
    /// If it is <see langword="null"/>, an authority that has already been decrypted and has not expired is returned directly. For an encrypted authority, an empty password is tried first.<br/>
    /// If that fails, or if the authority has expired, the user is asked until the password is correct or the input is canceled.
    /// </param>
    /// <param name="cancellationToken">The token to end the prompt. In that case, the method returns <see langword="null"/>.</param>
    /// <returns>The authority, or <see langword="null"/> if it does not exist or its password was not entered.</returns>
    public async Task<Authority?> GetAuthority(string name, string? password = null, CancellationToken cancellationToken = default)
    {
        var vaultName = GetVaultName(name);
        Vault? vault;
        Authority? authority = default;
        if (password is not null)
        {// Password is specified.
            return this.TryGetAuthority(name, password, out authority, out _) ? authority : default;
        }
        else
        {// Not specified.
            if (this.vaultControl.Root.TryGetVault(vaultName, null, out vault, out var result))
            {
                authority = Authority.GetFromVault(vault);
                if (authority is null)
                {// The vault does not hold an authority.
                    return default;
                }
                else if (authority.IsExpired)
                {// Ask for the password again in order to renew the expiration.
                    vault = null;
                    result = VaultResult.PasswordRequired;
                }
            }

            while (vault is null)
            {
                if (result != VaultResult.PasswordMismatch && result != VaultResult.PasswordRequired)
                {
                    return default;
                }

                var inputResult = await this.userInterfaceService.ReadPassword(true, Hashed.Authority.EnterPassword, name, cancellationToken).ConfigureAwait(false);
                if (!inputResult.IsSuccess)
                {// Canceled
                    return default;
                }

                password = inputResult.Text;
                this.vaultControl.Root.TryGetVault(vaultName, password, out vault, out result);
            }
        }

        authority ??= Authority.GetFromVault(vault);
        if (password is not null)
        {
            authority?.ResetExpirationMics();
        }

        return authority;
    }

    public string[] GetNames()
    {
        var names = this.vaultControl.Root.GetNames(VaultPrefix);
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = names[i].Substring(VaultPrefix.Length);
        }

        return names;
    }

    public bool Exists(string name)
        => this.vaultControl.Root.Contains(GetVaultName(name));

    public bool NewAuthority(string name, string password, Authority authority)
    {
        var vaultName = GetVaultName(name);
        if (!this.vaultControl.Root.TryAddVault(vaultName, out var vault, out _))
        {
            return false;
        }

        authority.Vault = vault;
        vault.SetPassword(password);
        vault.AddObject(Authority.Name, authority);
        return true;
    }

    public bool RemoveAuthority(string name)
    {
        var vaultName = GetVaultName(name);
        if (this.vaultControl.Root.Remove(vaultName))
        {
            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>
    /// Tries to get an <see cref="Authority"/> with the specified password, without asking the user.
    /// </summary>
    /// <param name="name">The name of the authority to retrieve.</param>
    /// <param name="password">The password of the authority.</param>
    /// <param name="authority">The retrieved authority if successful.</param>
    /// <param name="result">The result of the operation. Another password can succeed only if it is <see cref="VaultResult.PasswordMismatch"/>.</param>
    /// <returns><see langword="true"/> if the authority is found and the password matches; otherwise, <see langword="false"/>.</returns>
    internal bool TryGetAuthority(string name, string password, [MaybeNullWhen(false)] out Authority authority, out VaultResult result)
    {
        if (!this.vaultControl.Root.TryGetVault(GetVaultName(name), password, out var vault, out result))
        {
            authority = default;
            return false;
        }

        authority = Authority.GetFromVault(vault);
        if (authority is null)
        {// The vault does not hold an authority.
            result = VaultResult.NotFound;
            return false;
        }

        authority.ResetExpirationMics();
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetVaultName(string name) => VaultPrefix + name;
}
