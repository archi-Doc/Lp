// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Contains the commands that manage batches, and what they share.<br/>
/// A batch is a named list of command lines. It is stored in the vault, because it can contain secrets.
/// </summary>
public partial class Batch
{
    public const string Prefix = "Batch\\";

    /// <summary>
    /// The options of <see cref="ExecuteBatch"/>, <see cref="ShowBatch"/> and <see cref="RemoveBatch"/>.
    /// </summary>
    public record ExecuteOptions
    {
        [SimpleOption("Name", Description = "Batch name", IsRequired = true)]
        public string Name { get; init; } = string.Empty;
    }

    /// <summary>
    /// The options of <see cref="NewBatch"/> and <see cref="ChangeBatch"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Name", Description = "Batch name", IsRequired = true)]
        public string Name { get; init; } = string.Empty;

        [SimpleOption("Command", Description = "Command content. To specify multiple commands, use the multiline delimiter \"\"\".", IsRequired = true, ArgumentProcessing = ArgumentProcessing.AsIs)]
        public string Command { get; init; } = string.Empty;
    }

    public static string GetName(string name) => Prefix + name;

    public static void Configure(IUnitConfigurationContext context)
    {
        context.AddSubcommand(typeof(ListBatch));
        context.AddSubcommand(typeof(NewBatch));
        context.AddSubcommand(typeof(ChangeBatch));
        context.AddSubcommand(typeof(ExecuteBatch));
        context.AddSubcommand(typeof(ShowBatch));
        context.AddSubcommand(typeof(RemoveBatch));
    }

    public static void ShowCommands(string[] commands, ILogger logger)
    {
        foreach (var x in commands)
        {
            logger.GetWriter()?.Write(x);
        }
    }

    /// <summary>
    /// Shows the commands to the user only: they can contain secrets, and a logger also writes to the log file.
    /// </summary>
    /// <param name="commands">The commands.</param>
    /// <param name="userInterfaceService">The user interface.</param>
    internal static void ShowCommands(string[] commands, IUserInterfaceService userInterfaceService)
    {
        foreach (var x in commands)
        {
            userInterfaceService.WriteLine(x);
        }
    }

    /// <summary>
    /// Splits the option <see cref="Options.Command"/> into commands, one for each line that is not blank.
    /// </summary>
    /// <param name="text">The text as it was entered (<see cref="ArgumentProcessing.AsIs"/>, since the parser would otherwise join the lines). Escaped quotes are unescaped here.</param>
    /// <returns>The commands.</returns>
    internal static string[] SplitCommands(string text)
        => text.Replace("\\\"", "\"").Replace("\\'", "'").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
