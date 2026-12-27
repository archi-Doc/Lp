// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// The command group <c>export</c>, which writes data of the program to files.
/// </summary>
[SimpleCommand("export", IsCommandGroup = true)]
public class ExportSubcommand : SimpleCommandGroup<ExportSubcommand>
{
    public static void Configure(IUnitConfigurationContext context)
    {
        var group = RegisterAndGetChildGroup(context);
        group.AddCommand(typeof(ExportSubcommandOptions));
    }

    public ExportSubcommand(UnitContext context)
        : base(context, null)
    {
    }
}
