// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.Subcommands.KeyCommand;

/// <summary>
/// Creates an encryption key from a seed phrase, or from a new one if none is specified, and shows it. The key is not stored.
/// </summary>
[SimpleCommand("new-encryption-key")]
public class NewEncryptionKeySubcommand : ISimpleCommand<Subcommand.NewKeyOptions>
{
    public NewEncryptionKeySubcommand(ILogger<NewEncryptionKeySubcommand> logger, IUserInterfaceService userInterfaceService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
    }

    public async Task Execute(Subcommand.NewKeyOptions options, string[] args, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write("New encryption key");

        var seed = Subcommand.GetOrCreateSeed(this.userInterfaceService, options.Seedphrase);
        if (seed is null)
        {
            return;
        }

        var key = SeedKey.New(seed, KeyOrientation.Encryption);
        this.userInterfaceService.WriteLine(key.UnsafeToString());
        this.logger.GetWriter()?.Write(key.GetEncryptionPublicKey().ToString());
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
}
