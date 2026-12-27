// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using Lp;
using Lp.Subcommands;
using Lp.Subcommands.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class SubcommandFailureTest : IClassFixture<LpFixture>
{// A command that fails must tell the user.
    private readonly LpFixture fixture;

    public SubcommandFailureTest(LpFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task AFailedExportIsReported()
    {
        var output = Path.Combine(this.fixture.DataDirectory, "ExportDirectory");
        Directory.CreateDirectory(output); // A directory cannot be written as a file.

        var command = ActivatorUtilities.CreateInstance<ExportSubcommandOptions>(this.fixture.ServiceProvider);
        await command.Execute(new() { Output = output, }, [], TestContext.Current.CancellationToken);
        var log = await this.fixture.ReadLog();
        Assert.Contains($"Could not save '{output}'", log);
        Assert.DoesNotContain($"Output: {output}", log);

        output += ".tinyhand";
        await command.Execute(new() { Output = output, }, [], TestContext.Current.CancellationToken);
        Assert.True(File.Exists(output));
        Assert.Contains($"Output: {output}", await this.fixture.ReadLog());
    }

    [Fact]
    public async Task ACanceledExportIsNotReportedAsAFailure()
    {
        var command = ActivatorUtilities.CreateInstance<ExportSubcommandOptions>(this.fixture.ServiceProvider);
        var output = Path.Combine(this.fixture.DataDirectory, "Canceled.tinyhand");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => command.Execute(new() { Output = output, }, [], new CancellationToken(true))); // Handled by the caller of the commands.
    }

    [Fact]
    public async Task AnInvalidEvolProofIsReported()
    {
        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<SignEvolProofSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { KeyCode = SeedKey.NewSignature().UnsafeToString(), Proof = "invalid", }, [], TestContext.Current.CancellationToken);
        Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidEvolProof), Assert.Single(ui.Lines));
    }
}
