// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.Data;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public sealed class ProductRunTest : IDisposable
{// Runs the whole startup and shutdown of the application.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly LpOptions options = new() { DataDirectory = TestUnit.NewDataDirectory(), VaultPass = "test", };

    public void Dispose()
        => Directory.Delete(this.options.DataDirectory, true);

    [Fact]
    public async Task AnExceptionDuringTheStartupIsLogged()
    {
        await this.Run(context => AddUnit<PrepareFailureUnit>(context));

        var log = this.ReadLog();
        Assert.Contains(nameof(PrepareFailureUnit), log); // The stack trace
        Assert.Contains("The reason of the failure", log);
        Assert.Contains("Aborted", log);
    }

    [Fact]
    public async Task AFailureOfTheLpUnitItselfIsLogged()
    {
        await this.Run(context => context.Services.AddSingleton<LpUnit>(x => throw new InvalidOperationException("The reason of the failure")));
        Assert.Contains("The reason of the failure", this.ReadLog());
    }

    [Fact]
    public async Task ACanceledStartupIsNotReportedAsAnError()
    {
        this.options.VaultPass = string.Empty;
        await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => new ScriptedUserInterfaceService())); // Terminates the password prompt.
        Assert.Empty(this.ReadLog());
    }

    private static void AddUnit<TUnit>(IUnitConfigurationContext context)
        where TUnit : UnitBase
    {
        context.AddSingleton<TUnit>();
        context.RegisterInstanceCreation<TUnit>();
    }

    private async Task Run(Action<IUnitConfigurationContext> configure)
    {
        var product = TestUnit.CreateBuilder(this.options).Configure(configure).Build();
        await product.Run(this.options).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.True(await product.Context.ExecutionRoot.WaitForTerminationAsync(Timeout, TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
    }

    private string ReadLog()
        => TestUnit.ReadLog(this.options.DataDirectory);

    private class PrepareFailureUnit : UnitBase, IUnitPreparable
    {
        public PrepareFailureUnit(UnitContext context)
            : base(context)
        {
        }

        async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The reason of the failure");
    }
}
