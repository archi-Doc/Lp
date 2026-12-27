// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands.VaultCommand;

/// <summary>
/// Removes an item from the vault after a confirmation.
/// </summary>
[SimpleCommand("remove-vault")]
public class RemoveVaultSubcommand : ISimpleCommand<SimpleVaultOptions>
{
    public RemoveVaultSubcommand(ILogger<RemoveVaultSubcommand> logger, IUserInterfaceService userInterfaceService, VaultControl vaultControl)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(SimpleVaultOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!this.vaultControl.Root.Contains(options.Name))
        {// Not found
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.NotFound, options.Name);
            return;
        }
        else
        {
            if (await this.userInterfaceService.ReadYesNo(true, Hashed.Vault.RemoveConfirm, options.Name, cancellationToken).ConfigureAwait(false)
                != InputResultKind.Success)
            {
                return;
            }
        }

        if (this.vaultControl.Root.Remove(options.Name))
        {
            if (await this.vaultControl.TrySaveAsync().ConfigureAwait(false))
            {
                this.userInterfaceService.WriteLine(HashedString.Get(Hashed.Vault.Removed, options.Name));
            }
        }
        else
        {
            this.userInterfaceService.WriteLine(HashedString.Get(Hashed.Vault.NotFound, options.Name));
        }
    }

    private readonly ILogger logger;
    private readonly VaultControl vaultControl;
    private readonly IUserInterfaceService userInterfaceService;
}
