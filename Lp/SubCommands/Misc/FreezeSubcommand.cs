// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Waits for the specified number of seconds. It serves to test how a running command is canceled.
/// </summary>
[SimpleCommand(Name)]
public class FreezeSubcommand : ISimpleCommand<FreezeSubcommand.Options>
{
    public const string Name = "freeze";

    /// <summary>
    /// The options of <see cref="FreezeSubcommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Duration", Description = "Duration")]
        public int Duration { get; init; } = 3;
    }

    private readonly IUserInterfaceService userInterfaceService;

    public FreezeSubcommand(IUserInterfaceService userInterfaceService)
    {
        this.userInterfaceService = userInterfaceService;
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        var duration = options.Duration;
        if (args.Length > 0 &&
            int.TryParse(args[0], out var x))
        {
            duration = x;
        }

        this.userInterfaceService.WriteLine($"Freeze for {duration} seconds");
        await Task.Delay(TimeSpan.FromSeconds(duration), cancellationToken);
        this.userInterfaceService.WriteLine($"Freeze completed");
    }
}
