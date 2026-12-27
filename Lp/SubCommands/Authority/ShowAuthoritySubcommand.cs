// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands.AuthorityCommand;

/// <summary>
/// Shows the public key and the lifetime of an authority. The user is asked for the password if it is required.
/// </summary>
[SimpleCommand("show-authority")]
public class ShowAuthoritySubcommand : ISimpleCommand<AuthoritySubcommandNameOptions>
{
    private readonly IUserInterfaceService userInterfaceService;
    private readonly ILogger logger;
    private readonly AuthorityControl authorityControl;

    public ShowAuthoritySubcommand(IUserInterfaceService userInterfaceService, ILogger<ShowAuthoritySubcommand> logger, AuthorityControl authorityControl)
    {
        this.userInterfaceService = userInterfaceService;
        this.logger = logger;
        this.authorityControl = authorityControl;
    }

    public async Task Execute(AuthoritySubcommandNameOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!this.authorityControl.Exists(options.AuthorityName))
        {// Not found
            this.userInterfaceService.WriteLine(Hashed.Authority.NotFound, options.AuthorityName);
            return;
        }

        var authority = await this.authorityControl.GetAuthority(options.AuthorityName, null, cancellationToken);
        if (authority is not null)
        {
            this.userInterfaceService.WriteLine($"{authority.ToString()}");
            // this.userInterfaceService.WriteLine($"{authority.GetSeedKey().GetSignaturePublicKey().ToString()}");
        }
        else
        {
            this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.Authority.NotAvailable, options.AuthorityName);
        }
    }
}
