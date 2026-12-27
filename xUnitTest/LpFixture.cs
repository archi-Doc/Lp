// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using CrystalData;
using Lp;
using Lp.Data;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace xUnitTest.Lp;

/// <summary>
/// The collection of the test classes that build a unit. They run one after another, because a unit sets process-wide states such as <c>TinyhandSerializer.ServiceProvider</c>.<br/>
/// The fixture itself is a class fixture (<c>IClassFixture&lt;LpFixture&gt;</c>), so the classes do not share the vault and the persistent data.
/// </summary>
[CollectionDefinition(Name)]
public class LpFixtureCollection
{
    public const string Name = "LpFixture";
}

/// <summary>
/// Builds the unit and loads the persistent data in a new temporary directory, so the services that depend on it can be resolved. The directory is deleted at the end.<br/>
/// The unit is neither prepared nor started: the network is inactive and the machines do not run, but a test can run a machine with <c>RunAsync()</c>.<br/>
/// Use <see cref="LpNetworkFixture"/> for network services, a derived fixture for other options, and <see cref="TestUnit"/> for other services, or to run the startup and shutdown.
/// </summary>
public class LpFixture : IAsyncLifetime
{
    private static readonly TimeSpan TerminationTimeout = TimeSpan.FromSeconds(10);

    #region FieldAndProperty

    public string DataDirectory { get; } = TestUnit.NewDataDirectory();

    public UnitContext Context { get; }

    public IServiceProvider ServiceProvider => this.Context.ServiceProvider;

    #endregion

    public LpFixture()
        : this(new())
    {
    }

    protected LpFixture(LpOptions options)
    {
        var builder = TestUnit.CreateBuilder(options with { DataDirectory = this.DataDirectory, });
        // .ConfigureBuilder(new LpConsole.Example.ExampleUnit.Builder()); // Alternative

        this.Context = builder.Build().Context;
    }

    public virtual async ValueTask InitializeAsync()
    {
        var result = await this.ServiceProvider.GetRequiredService<CrystalControl>().PrepareAndLoad(useQuery: false); // Never wait for the console input.
        if (result != CrystalResult.Success)
        {
            throw new InvalidOperationException($"The persistent data could not be loaded: {result}");
        }
    }

    public async Task<string> ReadLog()
    {
        await this.ServiceProvider.GetRequiredService<LogUnit>().FlushAsync();
        return TestUnit.ReadLog(this.DataDirectory);
    }

    /// <summary>
    /// Runs an action, and gets only the logs that have been added.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>The logs without the last line break.</returns>
    public async Task<string> ReadLog(Func<Task> action)
    {
        var length = (await this.ReadLog()).Length;
        await action();
        return (await this.ReadLog())[length..].TrimEnd();
    }

    /// <summary>
    /// Executes a command line as the console does.
    /// </summary>
    /// <param name="subcommand">The command line.</param>
    /// <returns>A task that represents the command.</returns>
    public Task Subcommand(string subcommand)
        => this.ServiceProvider.GetRequiredService<LpUnit>().Subcommand(subcommand, TestContext.Current.CancellationToken);

    public virtual async ValueTask DisposeAsync()
    {// Save the data before terminating the root, and write all logs before waiting for the independent groups.
        var root = this.Context.ExecutionRoot;
        try
        {
            await Terminate(root, TerminationTimeout, async () =>
            {
                await this.Context.SendTerminateAsync();
                await this.ServiceProvider.GetRequiredService<CrystalControl>().StoreAndRip();
                root.RequestTermination();
                await this.ServiceProvider.GetRequiredService<LogUnit>().FlushAndTerminateAsync();
            });
        }
        finally
        {
            Directory.Delete(this.DataDirectory, true);
        }
    }

    /// <summary>
    /// Ends a unit, and waits for all of its tasks. If <paramref name="shutdown"/> fails, all tasks are requested to terminate before the exception is thrown.
    /// </summary>
    /// <param name="root">The root of the unit.</param>
    /// <param name="timeout">The time to wait for the tasks.</param>
    /// <param name="shutdown">The normal shutdown, which must end all tasks.</param>
    /// <returns>A task that represents the operation.</returns>
    /// <exception cref="TimeoutException">A task is still running.</exception>
    protected static async Task Terminate(ExecutionRoot root, TimeSpan timeout, Func<Task> shutdown)
    {
        try
        {
            await shutdown();
        }
        catch
        {
            root.RequestTermination(TerminationOptions.IncludeIndependent);
            await root.WaitForTerminationAsync(timeout, TerminationOptions.IncludeIndependent);
            throw;
        }

        if (!await root.WaitForTerminationAsync(timeout, TerminationOptions.IncludeIndependent))
        {
            throw new TimeoutException("The unit did not terminate.");
        }
    }
}
