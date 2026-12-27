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
/// Builds the unit and loads the persistent data in a new temporary directory, so the services that depend on it can be resolved.<br/>
/// The unit is neither prepared nor started: the network is inactive and the machines do not run.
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
        var builder = TestUnit.CreateBuilder(options with { DataDirectory = this.DataDirectory, })
            .Configure(context =>
            {
                // Subcommand

                // NetService

                // ServiceFilter

                // Unit

                // Looger resolver
                context.AddLogOutputResolver(context =>
                {
                });
            });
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

    public virtual async ValueTask DisposeAsync()
    {// Save the data before terminating the root, and write all logs before waiting for the independent groups.
        var root = this.Context.ExecutionRoot;
        await this.Context.SendTerminateAsync();
        await this.ServiceProvider.GetRequiredService<CrystalControl>().StoreAndRip();
        root.RequestTermination();
        await this.ServiceProvider.GetRequiredService<LogUnit>().FlushAndTerminateAsync();
        if (!await root.WaitForTerminationAsync(TerminationTimeout, TerminationOptions.IncludeIndependent))
        {
            throw new TimeoutException("The unit did not terminate.");
        }

        Directory.Delete(this.DataDirectory, true);
    }
}
