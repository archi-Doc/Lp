// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.T3cs;

/// <summary>
/// Shows the credential state of the first merger of a credit, and checks whether the merger authenticates the owner.<br/>
/// Only a failure of the authentication is shown.
/// </summary>
[SimpleCommand("inspect-owner")]
public class InspectOwnerSubcommand : ISimpleCommand<InspectOwnerOptions>
{
    public InspectOwnerSubcommand(IUserInterfaceService userInterfaceService, LpService lpService)
    {
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;
    }

    public async Task Execute(InspectOwnerOptions options, string[] args, CancellationToken cancellationToken)
    {
        var r = await this.lpService.ParseAuthorityAndCredit(options.Source, cancellationToken);
        if (!r.IsSuccess)
        {
            this.userInterfaceService.WriteLine(HashedString.FromEnum(r.Code));
            return;
        }

        var credential = this.lpService.ResolveMerger(r.Credit);
        if (credential is null)
        {
            this.userInterfaceService.WriteLine(Hashed.LpService.CredentialNotFound);
            return;
        }

        this.userInterfaceService.WriteLine($"{this.GetType().Name}");
        this.userInterfaceService.WriteLine($"Credit:{r.Credit}");
        this.userInterfaceService.WriteLine($"{credential.Proof.State}");

        using (var connectionAndService = await this.lpService.ConnectAndAuthenticate<IMergerService>(credential, r.SeedKey, r.Credit, cancellationToken))
        {
            if (connectionAndService.IsFailure)
            {
                this.userInterfaceService.WriteLine(HashedString.FromEnum(connectionAndService.Result));
                return;
            }
        }
    }

    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;
}

/// <summary>
/// The options of <see cref="InspectOwnerSubcommand"/>.
/// </summary>
public record InspectOwnerOptions
{
    [SimpleOption("Source", Description = "Authority@Identifier/Mergers", IsRequired = true)]
    public string Source { get; init; } = string.Empty;
}
