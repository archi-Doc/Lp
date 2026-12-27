// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Unit;
using Lp;
using Lp.Data;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.T3cs;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Stats;
using SimpleCommandLine;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests various commands that fail, are canceled or ask for a confirmation: the reason of a failure is reported, and an unknown command is not replaced by an environment variable. <see cref="RemoteCommandFailureTest"/> tests the remote commands.
/// </summary>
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
        Assert.DoesNotContain(output, await this.fixture.ReadLog());
    }

    [Fact]
    public async Task AnExistingFileIsOverwrittenOnlyAfterAConfirmation()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(this.fixture.DataDirectory, "Existing.tinyhand");
        await File.WriteAllTextAsync(path, "text", token);
        var ui = new ScriptedUserInterfaceService(); // Cancels the prompt.
        var command = ActivatorUtilities.CreateInstance<ExportSubcommandOptions>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { Output = path, }, [], token);
        Assert.Single(ui.InputTokens);
        Assert.Equal("text", await File.ReadAllTextAsync(path, token));

        ui.AnswersYes = true;
        await command.Execute(new() { Output = path, }, [], token);
        Assert.NotNull(TinyhandSerializer.DeserializeFromUtf8<LpOptions>(await File.ReadAllBytesAsync(path, token)));
        Assert.NotEqual("text", await File.ReadAllTextAsync(path, token));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1_000, 100)]
    public async Task ABenchmarkIsLimitedAndCanBeCanceled(int repetition, int expected)
    {
        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<BenchmarkSubcommand>(this.fixture.ServiceProvider, ui);
        var options = new BenchmarkOptions() { Repetition = repetition, };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => command.Execute(options, [], new CancellationToken(true))); // Handled by the caller of the commands.
        Assert.Equal(expected, options.Repetition);
        Assert.Single(ui.Lines); // The key, but no result
    }

    [Theory]
    [InlineData("remove-domain -Name unknown", "Domain 'unknown' is not found")]
    [InlineData("get-node-information", "Could not parse: ")]
    [InlineData("show-vault nested", "Vault could not get 'nested'")]
    [InlineData("new-token locked", "Could not get authority 'locked'")]
    [InlineData("new-token unknown", "Authority 'unknown' is not found")]
    [InlineData("lp-create-credit -Source unknown", "[ERR LpCreateCreditSubcommand]")] // The source of the log is the command.
    [InlineData("new-master-key -seed AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "Seed is invalid")] // One character too many
    public async Task AFailedCommandIsLogged(string command, string expected)
    {
        this.fixture.ServiceProvider.GetRequiredService<VaultControl>().Root.AddVault("nested", out _);
        this.fixture.ServiceProvider.GetRequiredService<AuthorityControl>().NewAuthority("locked", "pass", new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10)));

        using var source = new CancellationTokenSource();
        source.Cancel(); // Ends the prompt for the password.
        Assert.DoesNotContain(expected, await this.fixture.ReadLog());
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand(command, source.Token);
        Assert.Contains(expected, await this.fixture.ReadLog());
    }

    [Theory]
    [InlineData("unknown-command")]
    [InlineData("")]
    public async Task AnUnknownCommandIsNotReplacedByAnEnvironmentVariable(string line)
    {
        Environment.SetEnvironmentVariable(SimpleParser.CommandEnvironmentVariableName, "inspect");
        try
        {
            await this.fixture.Subcommand(line);
            Assert.DoesNotContain(nameof(InspectSubcommand), await this.fixture.ReadLog());
        }
        finally
        {
            Environment.SetEnvironmentVariable(SimpleParser.CommandEnvironmentVariableName, null);
        }
    }

    [Fact]
    public async Task ANodeThatIsNotAddedIsReported()
    {
        var netStats = this.fixture.ServiceProvider.GetRequiredService<NetStats>();
        var command = ActivatorUtilities.CreateInstance<AddNetNodeSubcommand>(this.fixture.ServiceProvider); // It also runs the machine, but nothing connects to the nodes, because the network is inactive.
        var node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), IPAddress.Parse("2001:4860:4860::8888"), 50_000), Alternative.PublicKey).ToString();
        var ipv4Node = new NetNode(new NetAddress(IPAddress.Parse("8.8.8.8"), 50_000), Alternative.PublicKey).ToString();

        await command.Execute([ipv4Node, node], TestContext.Current.CancellationToken);
        Assert.Equal(1, netStats.NodeControl.CountActive);
        var log = await this.fixture.ReadLog();
        Assert.Contains(HashedString.Get(Hashed.Error.AddNode, ipv4Node), log);
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.AddNode, node), log);

        await command.Execute([node], TestContext.Current.CancellationToken); // Already known
        Assert.Equal(1, netStats.NodeControl.CountActive);
        Assert.Contains(HashedString.Get(Hashed.Error.AddNode, node), await this.fixture.ReadLog());
        this.fixture.ServiceProvider.GetRequiredService<BigMachine>().NodeControlMachine.GetOrCreate().Terminate();
    }

    [Fact]
    public async Task AnInvalidEvolProofIsReported()
    {
        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<SignEvolProofSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { KeyCode = SeedKey.NewSignature().UnsafeToString(), Proof = "invalid", }, [], TestContext.Current.CancellationToken);
        Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidEvolProof), Assert.Single(ui.Lines));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{SourceValue=null}")]
    [InlineData("{ValiditySeconds=60, SourceValue=null}")]
    public async Task AnIncompleteEvolProofIsReported(string text)
        => Assert.Equal(HashedString.Get(Hashed.Subcommands.InvalidEvolProof), Assert.Single(await this.SignEvolProof(SeedKey.NewSignature(), text)));

    [Fact]
    public async Task AnEvolProofIsSignedOnlyByItsOwnerAndWithAValidDestination()
    {
        var owner = SeedKey.NewSignature();
        var publicKey = owner.GetSignaturePublicKey();
        var credit = new Credit(default, [publicKey]);
        var source = new Value(publicKey, 1, credit);
        var error = HashedString.Get(Hashed.Subcommands.InvalidEvolProof);

        var proof = new EvolProof(default, source, new Value(publicKey, 2, credit), default);
        var text = StringHelper.SerializeToString(proof); // Not signed
        Assert.Equal(error, Assert.Single(await this.SignEvolProof(SeedKey.NewSignature(), text)));
        for (var i = 0; i < 2; i++)
        {// The command accepts its own output.
            text = (await this.SignEvolProof(owner, text)).Last();
            var signed = StringHelper.DeserializeFromString<EvolProof>(text);
            Assert.NotNull(signed);
            Assert.True(signed.ValidateAndVerify());
            Assert.True(signed.ContentEquals(proof));
        }

        proof = new EvolProof(default, source, new Value(publicKey, -1, credit), default);
        Assert.Equal(error, Assert.Single(await this.SignEvolProof(owner, StringHelper.SerializeToString(proof))));
        proof = new EvolProof(default, source, default!, default);
        Assert.Equal(error, Assert.Single(await this.SignEvolProof(owner, StringHelper.SerializeToString(proof))));
    }

    private async Task<IEnumerable<string>> SignEvolProof(SeedKey seedKey, string text)
    {
        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<SignEvolProofSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { KeyCode = seedKey.UnsafeToString(), Proof = text, }, [], TestContext.Current.CancellationToken);
        return ui.Lines;
    }
}
