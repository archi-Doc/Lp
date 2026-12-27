// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.AuthorityCommand;

/// <summary>
/// Changes the password of an authority. The user has to enter the current password first.
/// </summary>
[SimpleCommand("change-authority-password")]
public class ChangeAuthorityPasswordSubcommand : ISimpleCommand<AuthoritySubcommandNameOptions>
{
    public ChangeAuthorityPasswordSubcommand(ILogger<ChangeAuthorityPasswordSubcommand> logger, IUserInterfaceService userInterfaceService, AuthorityControl authorityControl, VaultControl vaultControl)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.authorityControl = authorityControl;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(AuthoritySubcommandNameOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!this.authorityControl.Exists(options.AuthorityName))
        {// Not found
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Authority.NotFound, options.AuthorityName);
            return;
        }

        this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Authority.ChangePassword);

        Authority? authority;
        InputResult result;
        while (true)
        {
            result = await this.userInterfaceService.ReadPassword(true, Hashed.Dialog.Password.EnterCurrent, cancellationToken);
            if (!result.IsSuccess)
            {
                return;
            }

            if (this.authorityControl.TryGetAuthority(options.AuthorityName, result.Text, out authority, out var vaultResult))
            {
                break;
            }
            else if (vaultResult != VaultResult.PasswordMismatch)
            {// No password can open it (e.g. the item is not an authority).
                this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Authority.NotAvailable, options.AuthorityName);
                return;
            }

            this.userInterfaceService.WriteLineWarning(Hashed.Dialog.Password.NotMatch);
        }

        result = await this.userInterfaceService.ReadPasswordAndConfirm(true, Hashed.Dialog.Password.EnterNew, Hashed.Dialog.Password.Confirm, cancellationToken);
        if (!result.IsSuccess)
        {
            return;
        }

        authority.Vault?.SetPassword(result.Text);
        if (await this.vaultControl.TrySaveAsync())
        {
            this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Dialog.Password.Changed);
        }
    }

    private readonly ILogger logger;
    private readonly AuthorityControl authorityControl;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly VaultControl vaultControl;
}
