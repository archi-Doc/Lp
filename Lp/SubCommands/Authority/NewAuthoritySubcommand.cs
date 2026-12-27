// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands.AuthorityCommand;

/// <summary>
/// Creates an authority from a seed phrase, or from a random seed if none is specified, and stores it in the vault.<br/>
/// Without a passphrase, the authority is available to anyone who can open the vault.
/// </summary>
[SimpleCommand("new-authority")]
public class NewAuthoritySubcommand : ISimpleCommand<AuthoritySubcommandNewOptions>
{
    public NewAuthoritySubcommand(ILogger<NewAuthoritySubcommand> logger, IUserInterfaceService userInterfaceService, AuthorityControl authorityControl, VaultControl vaultControl)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.authorityControl = authorityControl;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(AuthoritySubcommandNewOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(options.Lifetime))
        {// The parser accepts any number.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidOption, nameof(options.Lifetime), options.Lifetime);
            return;
        }

        byte[]? seed = default;
        if (options.Seedphrase is not null)
        {
            seed = Seedphrase.TryGetSeed(options.Seedphrase.Trim());
            if (seed is null)
            {// Write to the console only; the logger also writes to the log file, and the phrase may be almost valid.
                this.userInterfaceService.WriteLine(Hashed.Seedphrase.Invalid, options.Seedphrase);
                return;
            }
        }

        var seconds = options.LifetimeInSeconds < 0 ? 0 : options.LifetimeInSeconds;
        var authority = new Authority(seed, options.Lifetime, Mics.FromSeconds(seconds));
        var result = this.authorityControl.NewAuthority(options.Name, options.Passphrase ?? string.Empty, authority);

        if (result)
        {// Success
            if (await this.vaultControl.TrySaveAsync())
            {
                this.logger.GetWriter()?.Write(Hashed.Authority.Created, options.Name);
            }
        }
        else
        {// Failed
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Authority.AlreadyExists, options.Name);
        }
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly AuthorityControl authorityControl;
    private readonly VaultControl vaultControl;
}

/// <summary>
/// The options of <see cref="NewAuthoritySubcommand"/>.
/// </summary>
public record AuthoritySubcommandNewOptions
{
    [SimpleOption("Name", Description = "Key name", IsRequired = true)]
    public string Name { get; init; } = string.Empty;

    [SimpleOption("Passphrase", Description = "Passphrase")]
    public string? Passphrase { get; init; }

    [SimpleOption("Seedphrase", Description = "Seedphrase")]
    public string? Seedphrase { get; init; }

    [SimpleOption("Lifetime", Description = "Lifetime")]
    public AuthorityLifecycle Lifetime { get; init; }

    [SimpleOption("Seconds", Description = "Lifetime in seconds")]
    public int LifetimeInSeconds { get; init; }

    public override string ToString() => $"{this.Name}";
}
