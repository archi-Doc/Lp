// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Lp.Services;
using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.Subcommands.VaultCommand;

/// <summary>
/// Adds a text or a key to the vault. An existing item is not replaced.<br/>
/// A key is read from its text form, or created from a seed phrase. If neither is specified, a new phrase is created and shown.
/// </summary>
[SimpleCommand("new-vault")]
public class NewVaultSubcommand : ISimpleCommand<NewVaultOptions>
{
    public NewVaultSubcommand(ILogger<NewVaultSubcommand> logger, IUserInterfaceService userInterfaceService, VaultControl vaultControl)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.vaultControl = vaultControl;
    }

    public async Task Execute(NewVaultOptions options, string[] args, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write($"New vault key");

        if (string.IsNullOrEmpty(options.Name))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.InvalidName, options.Name);
            return;
        }

        if (!Enum.IsDefined(options.Kind))
        {// The parser accepts any number.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidOption, nameof(options.Kind), options.Kind);
            return;
        }

        if (this.vaultControl.Root.Contains(options.Name))
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.AlreadyExists, options.Name);
            return;
        }

        if (!string.IsNullOrEmpty(options.SecretKey))
        {// From private key
            await this.ParseAndAddPrivateKey(options);
            return;
        }

        if (options.Kind == VaultKind.String)
        {
            var text = options.Plaintext;
            if (string.IsNullOrEmpty(text) && args.Length > 0)
            {
                text = args[0];
            }

            await this.AddByteArray(options.Name, Encoding.UTF8.GetBytes(text));
            return;
        }

        var seed = KeyCommand.Subcommand.GetOrCreateSeed(this.userInterfaceService, options.Seedphrase);
        if (seed is null)
        {
            return;
        }

        if (options.Kind == VaultKind.EncryptionKey)
        {
            var key = SeedKey.NewEncryption(seed);
            this.userInterfaceService.WriteLine(key.UnsafeToString());
            this.logger.GetWriter()?.Write(key.GetEncryptionPublicKey().ToString());
            await this.AddObject(options.Name, key);
        }
        else if (options.Kind == VaultKind.SignatureKey)
        {
            var key = SeedKey.NewSignature(seed);
            this.userInterfaceService.WriteLine(key.UnsafeToString());
            this.logger.GetWriter()?.Write(key.GetSignaturePublicKey().ToString());
            await this.AddObject(options.Name, key);
        }
    }

    private async Task ParseAndAddPrivateKey(NewVaultOptions options)
    {
        if ((options.Kind == VaultKind.EncryptionKey || options.Kind == VaultKind.SignatureKey) &&
            SeedKey.TryParse(options.SecretKey, out var seedKey))
        {
            this.userInterfaceService.WriteLine(seedKey.UnsafeToString());
            await this.AddObject(options.Name, seedKey);
        }
        else
        {
            this.userInterfaceService.WriteLine(Hashed.Error.InvalidPrivateKey);
        }
    }

    private async Task AddByteArray(string name, byte[] data)
    {
        if (this.vaultControl.Root.TryAddByteArray(name, data, out _))
        {
            await this.vaultControl.SaveAsync();
        }
        else
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.AlreadyExists, name);
        }
    }

    private async Task AddObject(string name, ITinyhandSerializable data)
    {
        if (this.vaultControl.Root.TryAddObject(name, data, out _))
        {
            await this.vaultControl.SaveAsync();
        }
        else
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Vault.AlreadyExists, name);
        }
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly VaultControl vaultControl;
}

public enum VaultKind
{
    String,
    EncryptionKey,
    SignatureKey,
}

/// <summary>
/// The options of <see cref="NewVaultSubcommand"/>.
/// </summary>
public record NewVaultOptions
{
    [SimpleOption("Name", Description = "Vault name", IsRequired = true)]
    public string Name { get; init; } = string.Empty;

    [SimpleOption("Kind", Description = "Kind [String, EncryptionKey, SignatureKey]")]
    public VaultKind Kind { get; init; } = VaultKind.SignatureKey;

    [SimpleOption("Plaintext", Description = "Plaintext")]
    public string Plaintext { get; init; } = string.Empty;

    [SimpleOption("Seed", Description = "Seedphrase from which the vault is created")]
    public string? Seedphrase { get; init; }

    [SimpleOption("SecretKey", Description = "Secret key from which the vault is created")]
    public string? SecretKey { get; init; }
}
