// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Reflection;
using Lp;
using Lp.Services;
using Lp.Subcommands.VaultCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using SimpleCommandLine;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

[Collection(LpFixtureCollection.Name)]
public class VaultSubcommandTest : IClassFixture<LpFixture>
{
    private readonly string name = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;
    private readonly VaultControl vaultControl;

    public VaultSubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
    }

    [Theory]
    [InlineData(VaultKind.SignatureKey, false)]
    [InlineData(VaultKind.SignatureKey, true)]
    [InlineData(VaultKind.String, false)]
    public async Task AnEmptyNameIsRejectedBeforeAKeyIsShown(VaultKind kind, bool hasSecretKey)
    {
        var names = this.vaultControl.Root.GetNames();
        var error = $"[ERR {nameof(NewVaultSubcommand)}] {HashedString.Get(Hashed.Vault.InvalidName, string.Empty)}";
        var count = Count(await this.fixture.ReadLog());

        var ui = new ScriptedUserInterfaceService();
        var command = ActivatorUtilities.CreateInstance<NewVaultSubcommand>(this.fixture.ServiceProvider, ui);
        await command.Execute(new() { Kind = kind, Plaintext = "text", SecretKey = hasSecretKey ? SeedKey.NewSignature().UnsafeToString() : null, }, [], TestContext.Current.CancellationToken);
        Assert.Empty(ui.Lines);
        Assert.Equal(names, this.vaultControl.Root.GetNames());
        Assert.Equal(count + 1, Count(await this.fixture.ReadLog()));

        int Count(string log)
            => log.Split(error).Length - 1;
    }

    [Fact]
    public void TheDescriptionOfTheKindNamesTheAcceptedValues()
    {
        var description = typeof(NewVaultOptions).GetProperty(nameof(NewVaultOptions.Kind))!.GetCustomAttribute<SimpleOptionAttribute>()!.Description!;
        var start = description.IndexOf('[') + 1;
        Assert.Equal(Enum.GetNames<VaultKind>(), description[start..description.IndexOf(']')].Split(", "));
    }

    [Fact]
    public async Task RemovingAnUnknownVaultIsAnError()
    {
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand($"remove-vault {this.name}", TestContext.Current.CancellationToken);
        Assert.Contains($"[ERR {nameof(RemoveVaultSubcommand)}] {HashedString.Get(Hashed.Vault.NotFound, this.name)}", await this.fixture.ReadLog());
    }
}
