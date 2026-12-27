// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands.KeyCommand;

/// <summary>
/// Shows the keys and seed phrases that are derived from a master key, which is created and shown if none is specified. Nothing is stored.
/// </summary>
[SimpleCommand("new-master-key")]
public class NewMasterKeySubcommand : ISimpleCommand<NewMasterKeySubcommand.Options>
{
    /// <summary>
    /// The options of <see cref="NewMasterKeySubcommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Seed", Description = "Base64Url encoded seed byte array")]
        public string? Seed { get; init; }
    }

    public NewMasterKeySubcommand(ILogger<NewMasterKeySubcommand> logger, IUserInterfaceService userInterfaceService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write("New master key");

        MasterKey? masterKey = default;
        var st = options.Seed?.Trim();
        if (!string.IsNullOrEmpty(st))
        {
            if (!MasterKey.TryParseWhole(st, out masterKey))
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidSeed);
                return;
            }
        }

        if (masterKey is null)
        {
            masterKey = MasterKey.New();
            this.userInterfaceService.WriteLine(masterKey.ConvertToString());
        }

        // st = masterKey.ConvertToString();
        // MasterKey.TryParse(st, out var masterKey2, out var read);

        this.CreateSeedKey(masterKey, MasterKey.Kind.Node);
        this.CreateSeedKey(masterKey, MasterKey.Kind.Merger);
        this.CreateSeedKey(masterKey, MasterKey.Kind.RelayMerger);
        this.CreateSeedKey(masterKey, MasterKey.Kind.Linker);
    }

    private void CreateSeedKey(MasterKey masterKey, MasterKey.Kind kind)
    {
        (var seedphrase, var seedKey) = masterKey.CreateSeedKey(kind);
        this.userInterfaceService.WriteLine($"{kind} key:");
        this.userInterfaceService.WriteLine($"{seedphrase}");
        this.userInterfaceService.WriteLine(seedKey.UnsafeToString());
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
}
