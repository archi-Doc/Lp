// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands.KeyCommand;

/// <summary>
/// Registers the commands that create keys, and contains what they share.
/// </summary>
public static class Subcommand
{
    public static void Configure(IUnitConfigurationContext context)
    {
        context.AddSubcommand(typeof(NewEncryptionKeySubcommand));
        context.AddSubcommand(typeof(NewMasterKeySubcommand));
        context.AddSubcommand(typeof(NewSignatureKeySubcommand));
    }

    /// <summary>
    /// The options of <see cref="NewEncryptionKeySubcommand"/> and <see cref="NewSignatureKeySubcommand"/>.
    /// </summary>
    public record NewKeyOptions
    {
        [SimpleOption("Seedphrase", Description = "Seedphrase")]
        public string? Seedphrase { get; init; }
    }

    /// <summary>
    /// Gets the seed of a new key from the specified seed phrase, or from a new one, which is shown to the user.
    /// </summary>
    /// <param name="userInterfaceService">The user interface to which a new phrase, or the error of an invalid phrase, is written.</param>
    /// <param name="seedphrase">The seed phrase; surrounding spaces are ignored. If it is <see langword="null"/> or blank, a new phrase is created.</param>
    /// <returns>The seed, or <see langword="null"/> if the specified phrase is invalid.</returns>
    internal static byte[]? GetOrCreateSeed(IUserInterfaceService userInterfaceService, string? seedphrase)
    {
        var phrase = seedphrase?.Trim();
        if (string.IsNullOrEmpty(phrase))
        {
            phrase = Seedphrase.Create();
            userInterfaceService.WriteLine($"Seedphrase: {phrase}");
        }

        var seed = Seedphrase.TryGetSeed(phrase);
        if (seed is null)
        {
            userInterfaceService.WriteLine(Hashed.Seedphrase.Invalid, phrase);
        }

        return seed;
    }
}
