// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands.AuthorityCommand;

/// <summary>
/// Removes an authority from the vault after a confirmation. Only an authority that was created from a seed phrase can be created again.
/// </summary>
[SimpleCommand("remove-authority")]
public class RemoveAuthoritySubcommand : ISimpleCommand<AuthoritySubcommandNameOptions>
{
    private readonly AuthorityControl authorityControl;
    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly VaultControl vaultControl;

    public RemoveAuthoritySubcommand(ILogger<RemoveAuthoritySubcommand> logger, AuthorityControl authorityControl, IUserInterfaceService userInterfaceService, VaultControl vaultControl)
    {
        this.authorityControl = authorityControl;
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(AuthoritySubcommandNameOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!this.authorityControl.Exists(options.AuthorityName))
        {// Not found
            this.userInterfaceService.WriteLine(Hashed.Authority.NotFound, options.AuthorityName);
            return;
        }
        else
        {
            if (await this.userInterfaceService.ReadYesNo(true, Hashed.Authority.RemoveConfirm, options.AuthorityName, cancellationToken) != InputResultKind.Success)
            {
                return;
            }
        }

        var result = this.authorityControl.RemoveAuthority(options.AuthorityName);

        if (result)
        {// Success
            if (await this.vaultControl.TrySaveAsync())
            {
                this.logger.GetWriter()?.Write(Hashed.Authority.Removed, options.AuthorityName);
            }
        }
        else
        {// Failed
            this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Authority.NotFound, options.AuthorityName);
        }
    }
}
