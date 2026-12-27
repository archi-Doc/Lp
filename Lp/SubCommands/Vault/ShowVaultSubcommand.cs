// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Text;
using System.Text.Unicode;
using Lp.Services;
using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.Subcommands.VaultCommand;

/// <summary>
/// Shows a text or a key of the vault, including the private key. Other items, such as authorities, are not shown.
/// </summary>
[SimpleCommand("show-vault")]
public class ShowVaultSubcommand : ISimpleCommand<SimpleVaultOptions>
{
    public ShowVaultSubcommand(IConsoleService consoleService, ILogger<ShowVaultSubcommand> logger, VaultControl vaultControl)
    {
        this.consoleService = consoleService;
        this.logger = logger;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(SimpleVaultOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!this.vaultControl.Root.Contains(options.Name))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.NoVault, options.Name);
            return;
        }

        if (this.vaultControl.Root.TryGetByteArray(options.Name, out var byteArray, out _))
        {// Byte array
            if (Utf8.IsValid(byteArray))
            {
                var st = Encoding.UTF8.GetString(byteArray);
                this.consoleService.WriteLine($"Vault '{options.Name}': {st}");
            }
            else
            {// Not a text (e.g. a batch)
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.NoData, options.Name);
            }
        }
        else
        {
            if (this.vaultControl.Root.TryGetObject<SeedKey>(options.Name, out var key, out _))
            {
                this.consoleService.WriteLine($"Vault '{options.Name}': {key.UnsafeToString()}");
            }
            else
            {// Another type (e.g. a nested vault), or it could not be deserialized.
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.NoData, options.Name);
            }
        }
    }

    private readonly IConsoleService consoleService;
    private readonly ILogger logger;
    private readonly VaultControl vaultControl;
}
