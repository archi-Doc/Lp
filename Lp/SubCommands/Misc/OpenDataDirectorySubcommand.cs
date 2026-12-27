// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Opens the data directory in the file manager of the operating system.
/// </summary>
[SimpleCommand("open-data-directory")]
public class OpenDataDirectorySubcommand : ISimpleCommand
{
    private readonly LpBase lpBase;

    public OpenDataDirectorySubcommand(LpBase lpBase)
    {
        this.lpBase = lpBase;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        Process.Start(new ProcessStartInfo(Path.GetFullPath(this.lpBase.DataDirectory)) { UseShellExecute = true, })?.Dispose(); // The path may contain '/', and Explorer exists only on Windows.
    }
}
