// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Data;

namespace xUnitTest;

/// <summary>
/// Creates units with other options or services than <see cref="Lp.LpFixture"/>. Build a unit only in the test classes of <see cref="Lp.LpFixtureCollection"/>.
/// </summary>
internal static class TestUnit
{
    /// <summary>
    /// Gets the path of a new temporary directory. It is not created here, and the test has to delete it.
    /// </summary>
    /// <returns>The path.</returns>
    public static string NewDataDirectory()
        => Path.Combine(Path.GetTempPath(), "LpTest", Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Creates a builder whose options are only the specified ones.<br/>
    /// Otherwise, the omitted options are read from the environment variables of the developer, which may contain real keys and the directory of real data.
    /// </summary>
    /// <param name="options">The options, including <see cref="LpOptions.DataDirectory"/>.</param>
    /// <returns>The builder.</returns>
    public static UnitBuilder<LpUnit.Product> CreateBuilder(LpOptions options)
        => new LpUnit.Builder().PreConfigure(context =>
        {// Runs after LpUnit.Builder has read the options.
            context.DataDirectory = options.DataDirectory;
            context.SetOptions(options);
        }).PostConfigure(context =>
        {// Runs after LpUnit.Builder has set the options. With the default of 3 seconds, a unit does not start if the computer is busy.
            context.SetOptions(context.GetOrCreateOptions<CrystalOptions>() with { FilerTimeout = TimeSpan.FromMinutes(1), });
        });

    /// <summary>
    /// Reads the logs that have been written to the files.
    /// </summary>
    /// <param name="dataDirectory">The data directory of the unit.</param>
    /// <returns>The text, or an empty string if nothing has been logged.</returns>
    public static string ReadLog(string dataDirectory)
    {
        var directory = Path.Combine(dataDirectory, "Logs");
        return Directory.Exists(directory) ? string.Concat(Directory.GetFiles(directory, "Log*.txt").Select(Read)) : string.Empty;

        static string Read(string path)
        {// The unit may be writing to the file.
            using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadToEnd();
        }
    }
}
