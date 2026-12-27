// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using Lp;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="IUserInterfaceServiceExtention"/>: the methods of each level write every argument, and a password must be confirmed.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public class UserInterfaceExtensionTest : IClassFixture<LpFixture>
{// The fixture loads the texts.
    [Theory]
    [InlineData(LogLevel.Debug)]
    [InlineData(LogLevel.Information)]
    [InlineData(LogLevel.Warning)]
    [InlineData(LogLevel.Error)]
    [InlineData(LogLevel.Fatal)]
    public void TheMethodsOfALevelWriteEveryArgument(LogLevel level)
    {
        ulong[] hashes = [Hashed.Error.NoPrivateKey, Hashed.Error.Load, Hashed.Error.InvalidOption]; // Without an argument, with one and with two
        var ui = new ScriptedUserInterfaceService();
        foreach (var x in typeof(IUserInterfaceServiceExtention).GetMethods().Where(x => x.Name == $"WriteLine{level}"))
        {
            var parameters = x.GetParameters();
            object[] arguments = [ui, parameters[1].ParameterType == typeof(string) ? "text" : hashes[parameters.Length - 2], "a", "b"];
            x.Invoke(null, arguments[..parameters.Length]);
        }

        Assert.Equal(new[] { "text", HashedString.Get(hashes[0]), HashedString.Get(hashes[1], "a"), HashedString.Get(hashes[2], "a", "b"), }.Order(), ui.Lines.Order());
        Assert.Equal(Enumerable.Repeat(level, 4), ui.Levels);
        Assert.Equal(4, ui.Lines.Distinct().Count());
    }

    [Fact]
    public async Task AnEmptyPasswordMustBeConfirmed()
    {
        var ui = new ScriptedUserInterfaceService(string.Empty) { AnswersYes = true, };
        var result = await ui.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Text);
        Assert.Equal([HashedString.Get(Hashed.Dialog.Password.EmptyWarning)], ui.Lines);
        Assert.Equal(1, ui.PasswordRequests);

        ui = new ScriptedUserInterfaceService(string.Empty);
        result = await ui.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm, TestContext.Current.CancellationToken);
        Assert.True(result.IsTerminated); // The question has not been answered.
    }

    [Fact]
    public async Task AMatchingConfirmationReturnsThePassword()
    {
        var ui = new ScriptedUserInterfaceService("pass", "pass");
        var result = await ui.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Equal("pass", result.Text);
        Assert.Equal(2, ui.PasswordRequests);
    }

    [Fact]
    public async Task AMismatchStartsOverFromTheFirstPassword()
    {// The first (masked) input may be the mistyped one, so asking only for the confirmation again could never succeed.
        var ui = new ScriptedUserInterfaceService("typo", "pass", "pass", "pass");
        var result = await ui.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Equal("pass", result.Text);
        Assert.Equal(4, ui.PasswordRequests);
    }

    [Fact]
    public async Task TerminationWhileConfirmingIsReturned()
    {
        var ui = new ScriptedUserInterfaceService("pass");
        var result = await ui.ReadPasswordAndConfirm(false, Hashed.Vault.EnterPassword, Hashed.Dialog.Password.Confirm, TestContext.Current.CancellationToken);
        Assert.True(result.IsTerminated);
    }
}
