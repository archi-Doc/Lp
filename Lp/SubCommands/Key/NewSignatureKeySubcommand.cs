// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.Subcommands.KeyCommand;

/// <summary>
/// Creates a signature key from a seed phrase, or from a new one if none is specified, and shows it. The key is not stored.
/// </summary>
[SimpleCommand("new-signature-key")]
public class NewSignatureKeySubcommand : ISimpleCommand<Subcommand.NewKeyOptions>
{
    public NewSignatureKeySubcommand(ILogger<NewSignatureKeySubcommand> logger, IUserInterfaceService userInterfaceService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
    }

    public async Task Execute(Subcommand.NewKeyOptions options, string[] args, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write("New signature key");

        var seed = Subcommand.GetOrCreateSeed(this.userInterfaceService, options.Seedphrase);
        if (seed is null)
        {
            return;
        }

        var key = SeedKey.New(seed, KeyOrientation.Signature);
        this.userInterfaceService.WriteLine(key.UnsafeToString());
        this.logger.GetWriter()?.Write(key.GetSignaturePublicKey().ToString());
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
}
