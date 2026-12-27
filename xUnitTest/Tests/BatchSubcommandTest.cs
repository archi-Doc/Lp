// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.Subcommands;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the commands of <see cref="Batch"/>: each line of a batch is stored as a command, which is shown to the user but not logged.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class BatchSubcommandTest : IClassFixture<LpFixture>
{
    private readonly LpFixture fixture;
    private readonly VaultControl vaultControl;

    public BatchSubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
    }

    [Theory]
    [InlineData("new-batch", "\n", "")]
    [InlineData("new-batch", "\r\n", "")]
    [InlineData("new-batch", "\n", "  ")]
    [InlineData("change-batch", "\n", "")]
    [InlineData("change-batch", "\r\n", "")]
    [InlineData("change-batch", "\n", "  ")]
    public async Task EachLineOfABatchIsACommand(string subcommand, string newLine, string indent)
    {
        var name = Guid.NewGuid().ToString("N");
        var lines = new[] { "\"\"\"", "mics", " ", "list-vault -x \"a b\"", "\"\"\"", };
        await this.fixture.Subcommand($"{subcommand} -name {name} -command {string.Join(newLine + indent, lines)}");
        Assert.Equal(["mics", "list-vault -x \"a b\"",], this.GetCommands(name));
    }

    [Theory]
    [InlineData("new-batch")]
    [InlineData("change-batch")]
    public async Task ABatchOfOneLineKeepsItsQuotes(string subcommand)
    {
        var name = Guid.NewGuid().ToString("N");
        await this.fixture.Subcommand($"{subcommand} {name} \"new-vault a -kind string -plaintext \\\"x \\'y\\'\\\" C:\\Temp\"");
        Assert.Equal(["new-vault a -kind string -plaintext \"x 'y'\" C:\\Temp",], this.GetCommands(name));
    }

    [Fact]
    public async Task TheCommandsAreNotLogged()
    {// A command can contain a secret, and the log file is not encrypted.
        var name = Guid.NewGuid().ToString("N");
        var secret = SeedKey.NewSignature().UnsafeToString();
        await this.fixture.Subcommand($"new-batch {name} \"get-seed -code {secret}\"");
        Assert.DoesNotContain(secret, await this.fixture.ReadLog());
        await this.fixture.Subcommand($"change-batch {name} \"get-seed -code {secret}\"");
        Assert.DoesNotContain(secret, await this.fixture.ReadLog());
        await this.fixture.Subcommand($"show-batch {name}");
        Assert.DoesNotContain(secret, await this.fixture.ReadLog());
        Assert.Equal([$"get-seed -code {secret}",], this.GetCommands(name));
    }

    [Fact]
    public async Task TheCommandsAreShown()
    {
        var options = new Batch.Options() { Name = Guid.NewGuid().ToString("N"), Command = "mics\nlist-vault", };
        var ui = new ScriptedUserInterfaceService();
        var token = TestContext.Current.CancellationToken;
        await ActivatorUtilities.CreateInstance<Batch.NewBatch>(this.fixture.ServiceProvider, ui).Execute(options, [], token);
        await ActivatorUtilities.CreateInstance<Batch.ChangeBatch>(this.fixture.ServiceProvider, ui).Execute(options, [], token);
        await ActivatorUtilities.CreateInstance<Batch.ShowBatch>(this.fixture.ServiceProvider, ui).Execute(new() { Name = options.Name, }, [], token);
        Assert.Equal(["mics", "list-vault", "mics", "list-vault", "mics", "list-vault",], ui.Lines);
    }

    [Fact]
    public async Task TheLogShowsTheNameOfTheCommand()
    {
        var name = Guid.NewGuid().ToString("N");
        await this.fixture.Subcommand($"new-batch {name} mics");
        await this.fixture.Subcommand($"remove-batch {name}");

        var log = await this.fixture.ReadLog();
        Assert.Contains($"[INF NewBatch] {HashedString.Get(Hashed.CommandGroup.Created, name)}", log);
        Assert.Contains($"[INF RemoveBatch] {HashedString.Get(Hashed.CommandGroup.Removed, name)}", log);
    }

    [Fact]
    public async Task AnExistingNameIsAnError()
    {
        var name = Guid.NewGuid().ToString("N");
        await this.fixture.Subcommand($"new-batch {name} mics");
        await this.fixture.Subcommand($"new-batch {name} list-vault");
        Assert.Contains($"[ERR NewBatch] {HashedString.Get(Hashed.CommandGroup.AlreadyExists, name)}", await this.fixture.ReadLog());
        Assert.Equal(["mics",], this.GetCommands(name));
    }

    [Fact]
    public async Task AnUnknownNameIsReported()
    {
        var name = Guid.NewGuid().ToString("N");
        foreach (var (command, type) in new[] { ("show-batch", "ShowBatch"), ("execute-batch", "ExecuteBatch"), ("remove-batch", "RemoveBatch"), })
        {
            var log = await this.fixture.ReadLog(() => this.fixture.Subcommand($"{command} {name}"));
            Assert.EndsWith($"[WRN {type}] {HashedString.Get(Hashed.CommandGroup.NotFound, name)}", log);
        }
    }

    [Fact]
    public async Task OnlyBatchesAreListed()
    {
        this.vaultControl.Root.AddByteArray("text", [1]);
        this.vaultControl.Root.Add<string[]>(Batch.GetName("listed"), ["mics"]);
        var ui = new ScriptedUserInterfaceService();
        await ActivatorUtilities.CreateInstance<Batch.ListBatch>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken);
        var names = Assert.Single(ui.Lines).Split(' ');
        Assert.Contains("listed", names);
        Assert.DoesNotContain("text", names);
    }

    private string[] GetCommands(string name)
        => this.vaultControl.Root.TryGet<string[]>(Batch.GetName(name), out var commands, out _) ? commands : [];
}
