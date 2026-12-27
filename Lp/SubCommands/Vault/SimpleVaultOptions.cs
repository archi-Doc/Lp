// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands.VaultCommand;

/// <summary>
/// The options of <see cref="RemoveVaultSubcommand"/> and <see cref="ShowVaultSubcommand"/>.
/// </summary>
public record SimpleVaultOptions
{
    [SimpleOption("Name", Description = "Name", IsRequired = true)]
    public string Name { get; init; } = string.Empty;
}
