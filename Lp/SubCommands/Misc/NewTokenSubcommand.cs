// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Shows a certificate token that contains the default <see cref="ConnectionAgreement"/> and is signed with the key of an authority.
/// </summary>
[SimpleCommand("new-token")]
public class NewTokenSubcommand : ISimpleCommand<NewTokenOptions>
{
    public NewTokenSubcommand(IConsoleService consoleService, ILogger<NewTokenSubcommand> logger, AuthorityControl authorityControl)
    {
        this.consoleService = consoleService;
        this.logger = logger;
        this.authorityControl = authorityControl;
    }

    public async Task Execute(NewTokenOptions options, string[] args, CancellationToken cancellationToken)
    {
        // Authority key
        var authority = await this.authorityControl.GetAuthority(options.AuthorityName, null, cancellationToken);
        if (authority == null)
        {
            this.authorityControl.LogFailure(this.logger, options.AuthorityName);
            return;
        }

        var token = new CertificateToken<ConnectionAgreement>(new ConnectionAgreement());
        var seedKey = authority.GetSeedKey();
        seedKey.Sign(token);
        var st = token.ToString();
        this.consoleService.WriteLine(st);

        /*if (RequirementToken.TryParse(st, out var token2))
        {
            this.consoleService.WriteLine($"{token.Equals(token2)}: {token2.ToString()}");
        }*/
    }

    private readonly IConsoleService consoleService;
    private readonly ILogger logger;
    private readonly AuthorityControl authorityControl;
}

/// <summary>
/// The options of <see cref="NewTokenSubcommand"/>.
/// </summary>
public record NewTokenOptions
{
    [SimpleOption("Authority", Description = "Authority name", IsRequired = true)]
    public string AuthorityName { get; init; } = string.Empty;
}
