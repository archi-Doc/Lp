// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.Services;
using Lp.Subcommands;
using Lp.Subcommands.AuthorityCommand;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests that a prompt gets the cancellation token of its command, and that a canceled prompt is not reported as a missing key.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class InputCancellationTest : IClassFixture<LpFixture>, IDisposable
{// Ctrl+Q cancels the token of the command. The prompt remains if the token does not reach it.
    private readonly IServiceProvider serviceProvider;
    private readonly ScriptedUserInterfaceService ui = new();
    private readonly AuthorityControl authorityControl;
    private readonly CancellationTokenSource source = new();
    private readonly string name = Guid.NewGuid().ToString("N");

    public InputCancellationTest(LpFixture fixture)
    {
        this.serviceProvider = fixture.ServiceProvider;
        this.authorityControl = new(this.ui, this.serviceProvider.GetRequiredService<VaultControl>());
        this.authorityControl.NewAuthority(this.name, "pass", new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10))); // Expired from the start, so the password is required.
    }

    public void Dispose()
        => this.source.Dispose();

    [Fact]
    public async Task TheExtensionMethodsPassTheToken()
    {
        var token = this.source.Token;
        await this.ui.ReadYesNo(true, Hashed.Dialog.ConfirmExit, token);
        await this.ui.ReadYesNo(true, Hashed.Dialog.ConfirmOverwrite, "a", token);
        await this.ui.ReadYesNo(true, Hashed.Dialog.ConfirmOverwrite, "a", "b", token);
        await this.ui.RequestString(true, Hashed.Dialog.Password.Enter, token);
        await this.ui.RequestString(true, Hashed.Dialog.Password.Enter, "a", token);
        await this.ui.RequestString(true, Hashed.Dialog.Password.Enter, "a", "b", token);
        await this.ui.ReadPassword(true, Hashed.Dialog.Password.Enter, token);
        await this.ui.ReadPassword(true, Hashed.Dialog.Password.Enter, "a", token);
        await this.ui.ReadPassword(true, Hashed.Dialog.Password.Enter, "a", "b", token);
        this.AssertTokens(9);
    }

    [Fact]
    public async Task EveryPromptForANewPasswordPassesTheToken()
    {
        foreach (var password in new[] { "pass", string.Empty, })
        {// The confirmation of the password, and the confirmation of an empty password
            var scripted = new ScriptedUserInterfaceService(password);
            await scripted.ReadPasswordAndConfirm(true, Hashed.Dialog.Password.EnterNew, Hashed.Dialog.Password.Confirm, this.source.Token);
            Assert.Equal([this.source.Token, this.source.Token], scripted.InputTokens);
        }
    }

    [Fact]
    public async Task ThePromptForAnAuthorityPassesTheToken()
    {
        Assert.Null(await this.authorityControl.GetAuthority(this.name, null, this.source.Token));
        Assert.Null(await this.authorityControl.GetSeedKey(this.name, this.source.Token));

        var service = ActivatorUtilities.CreateInstance<LpService>(this.serviceProvider, this.authorityControl);
        Assert.Null(await service.GetSeedKeyFromCode(this.name, this.source.Token));
        Assert.False((await service.ParseAuthorityAndCredit(this.name + LpConstants.LpCredit, this.source.Token)).IsSuccess);
        this.AssertTokens(4);
    }

    [Fact]
    public async Task ACanceledPromptIsNotReportedAsAMissingKey()
    {
        this.source.Cancel();
        var service = ActivatorUtilities.CreateInstance<LpService>(this.serviceProvider, this.authorityControl, this.ui);
        Assert.Null(await service.GetSeedKeyFromCode(this.name, this.source.Token));
        Assert.Equal(HashedString.Get(Hashed.Authority.NotAvailable, this.name), Assert.Single(this.ui.Lines));
        Assert.Equal(LpService.ParseResultCode.AuthorityNotAvailable, (await service.ParseAuthorityAndCredit(this.name + LpConstants.LpCredit, this.source.Token)).Code);
    }

    [Fact]
    public async Task ACommandPassesItsToken()
    {
        var command = ActivatorUtilities.CreateInstance<ShowAuthoritySubcommand>(this.serviceProvider, this.ui, this.authorityControl);
        await command.Execute(new() { AuthorityName = this.name, }, [], this.source.Token);
        this.AssertTokens(1);
    }

    private void AssertTokens(int count)
    {
        Assert.Equal(count, this.ui.InputTokens.Count);
        Assert.All(this.ui.InputTokens, x => Assert.Equal(this.source.Token, x));
    }
}
