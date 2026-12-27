// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Lp;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.KeyCommand;
using Lp.Subcommands.VaultCommand;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the commands that create keys or a seedphrase (<see cref="NewSignatureKeySubcommand"/>, <see cref="NewEncryptionKeySubcommand"/>, <see cref="NewMasterKeySubcommand"/>, <see cref="NewSeedphraseSubcommand"/> and <see cref="NewVaultSubcommand"/>), and that <see cref="TemplateSubcommand"/> does not log its key.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class KeySubcommandTest : IClassFixture<LpFixture>
{
    private readonly string vaultName = Guid.NewGuid().ToString("N");
    private readonly LpFixture fixture;
    private readonly VaultControl vaultControl;

    public KeySubcommandTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.vaultControl = fixture.ServiceProvider.GetRequiredService<VaultControl>();
    }

    [Theory]
    [InlineData(KeyOrientation.Signature, false)]
    [InlineData(KeyOrientation.Encryption, false)]
    [InlineData(KeyOrientation.Signature, true)]
    [InlineData(KeyOrientation.Encryption, true)]
    public async Task ANewKeyIsDerivedFromItsSeedphrase(KeyOrientation orientation, bool isVault)
    {
        // Without a phrase, a new one is shown.
        var lines = await this.Execute(orientation, isVault, null);
        Assert.Equal(2, lines.Length);
        var prefix = "Seedphrase: ";
        Assert.StartsWith(prefix, lines[0]);
        this.VerifyKey(orientation, isVault, lines[0].Substring(prefix.Length), lines[1]);

        // The specified phrase is not repeated.
        this.vaultControl.Root.Remove(this.vaultName);
        var phrase = Seedphrase.Create();
        lines = await this.Execute(orientation, isVault, $" {phrase} ");
        this.VerifyKey(orientation, isVault, phrase, Assert.Single(lines));

        this.vaultControl.Root.Remove(this.vaultName);
        lines = await this.Execute(orientation, isVault, "invalid");
        Assert.Equal(HashedString.Get(Hashed.Seedphrase.Invalid, "invalid"), Assert.Single(lines));
        Assert.False(this.vaultControl.Root.Contains(this.vaultName));
    }

    [Fact]
    public async Task AMasterKeyRestoresItsKeys()
    {
        var log = await this.fixture.ReadLog(async () =>
        {
            var lines = await NewMasterKey(null);
            Assert.True(MasterKey.TryParseWhole(lines[0], out var masterKey));
            Assert.Equal(lines.Skip(1), await NewMasterKey($" {lines[0]} ")); // The specified key is not repeated.
            Assert.NotEqual(lines[0], (await NewMasterKey(null))[0]);

            var kinds = Enum.GetValues<MasterKey.Kind>();
            Assert.Equal(1 + (3 * kinds.Length), lines.Length);
            for (var i = 0; i < kinds.Length; i++)
            {// The name, the phrase and the secret key
                Assert.Equal($"{kinds[i]} key:", lines[1 + (3 * i)]);
                var seedKey = masterKey.CreateSeedKey(kinds[i]).SeedKey;
                Assert.Equal(seedKey.UnsafeToString(), lines[3 + (3 * i)]);
                Assert.Equal(seedKey, SeedKey.New(Seedphrase.TryGetSeed(lines[2 + (3 * i)])!, seedKey.KeyOrientation));
            }
        });
        Assert.EndsWith($"[INF {nameof(NewMasterKeySubcommand)}] New master key", log);
        Assert.Equal(3, log.Split('\n').Length); // No secret is logged.

        async Task<string[]> NewMasterKey(string? seed)
        {
            var ui = new ScriptedUserInterfaceService();
            await ActivatorUtilities.CreateInstance<NewMasterKeySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Seed = seed, }, [], TestContext.Current.CancellationToken);
            return ui.Lines.ToArray();
        }
    }

    [Fact]
    public async Task ANewSeedphraseIsValidAndNotLogged()
    {
        var ui = new ScriptedUserInterfaceService();
        await ActivatorUtilities.CreateInstance<NewSeedphraseSubcommand>(this.fixture.ServiceProvider, ui).Execute([], TestContext.Current.CancellationToken);
        var phrase = Assert.Single(ui.Lines);
        Assert.NotNull(Seedphrase.TryGetSeed(phrase));
        Assert.DoesNotContain(phrase, await this.fixture.ReadLog());
    }

    [Fact]
    public async Task TheTemplateDoesNotLogThePrivateKey()
    {// The code is copied to create new commands.
        var seedKey = SeedKey.NewSignature();
        var credit = Example.Credit.ConvertToString();
        await this.fixture.ServiceProvider.GetRequiredService<LpUnit>().Subcommand($"{TemplateSubcommand.Name} -credit {credit} -code {seedKey.UnsafeToString()}", TestContext.Current.CancellationToken);

        var log = await this.fixture.ReadLog();
        Assert.Contains(seedKey.GetSignaturePublicKey().ToString(), log);
        Assert.Contains(credit, log);
        Assert.DoesNotContain(seedKey.UnsafeToString(), log);
    }

    private async Task<string[]> Execute(KeyOrientation orientation, bool isVault, string? seedphrase)
    {
        var ui = new ScriptedUserInterfaceService();
        var token = TestContext.Current.CancellationToken;
        if (isVault)
        {
            var kind = orientation == KeyOrientation.Signature ? VaultKind.SignatureKey : VaultKind.EncryptionKey;
            await ActivatorUtilities.CreateInstance<NewVaultSubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Name = this.vaultName, Kind = kind, Seedphrase = seedphrase, }, [], token);
        }
        else if (orientation == KeyOrientation.Signature)
        {
            await ActivatorUtilities.CreateInstance<NewSignatureKeySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Seedphrase = seedphrase, }, [], token);
        }
        else
        {
            await ActivatorUtilities.CreateInstance<NewEncryptionKeySubcommand>(this.fixture.ServiceProvider, ui).Execute(new() { Seedphrase = seedphrase, }, [], token);
        }

        return ui.Lines.ToArray();
    }

    private void VerifyKey(KeyOrientation orientation, bool isVault, string phrase, string line)
    {
        var expected = SeedKey.New(Seedphrase.TryGetSeed(phrase)!, orientation).UnsafeToString();
        Assert.Equal(expected, line);
        if (isVault)
        {
            Assert.True(this.vaultControl.Root.TryGetObject<SeedKey>(this.vaultName, out var seedKey, out _));
            Assert.Equal(expected, seedKey.UnsafeToString());
        }
    }
}
