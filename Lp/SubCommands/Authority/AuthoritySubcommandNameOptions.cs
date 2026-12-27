// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands.AuthorityCommand;

/// <summary>
/// The options of <see cref="ChangeAuthorityPasswordSubcommand"/>, <see cref="RemoveAuthoritySubcommand"/> and <see cref="ShowAuthoritySubcommand"/>.
/// </summary>
public record AuthoritySubcommandNameOptions
{
    [SimpleOption("Name", Description = "Authority name", IsRequired = true)]
    public string AuthorityName { get; init; } = string.Empty;
}
