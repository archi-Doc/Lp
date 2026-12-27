// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Unit;
using CrystalData;
using Lp.Data;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using SimplePrompt;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests the prompts and the colors of <see cref="ConsoleUserInterfaceService"/> on a console without a terminal.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class ConsoleUserInterfaceServiceTest : IClassFixture<LpFixture>, IAsyncDisposable
{
    private const int Timeout = 20_000; // A prompt that is not answered would wait forever.

    private readonly LpFixture fixture;
    private readonly TestConsole console = new();
    private readonly ConsoleUserInterfaceService service;

    public ConsoleUserInterfaceServiceTest(LpFixture fixture)
    {
        this.fixture = fixture;
        this.service = new(this.console.Console);
    }

    public ValueTask DisposeAsync()
        => this.console.DisposeAsync();

    [Theory(Timeout = Timeout)]
    [InlineData("Yes", InputResultKind.Success)]
    [InlineData(" y", InputResultKind.Success)]
    [InlineData("N", InputResultKind.No)]
    [InlineData("no", InputResultKind.No)]
    public async Task AQuestionIsRepeatedUntilItIsAnswered(string answer, InputResultKind expected)
    {
        this.console.EnterLine("x", answer);
        Assert.Equal(expected, await this.service.ReadYesNo(false, "Continue?", TestContext.Current.CancellationToken));
        Assert.Contains("Continue? [Y/n] ", this.console.Output);
    }

    [Theory(Timeout = Timeout)]
    [InlineData("YesNo")]
    [InlineData("Password")]
    [InlineData("Line")]
    public async Task EscapeCancelsAPromptOnlyIfThisIsAllowed(string prompt)
    {
        var task = Read(true, TestContext.Current.CancellationToken);
        this.console.Press(ConsoleKey.Escape);
        Assert.Equal(InputResultKind.Canceled, await task);

        task = Read(false, TestContext.Current.CancellationToken);
        this.console.Press(ConsoleKey.Escape);
        this.console.Type("y");
        this.console.Press(ConsoleKey.Enter);
        Assert.Equal(InputResultKind.Success, await task);

        using var source = new CancellationTokenSource();
        task = Read(false, source.Token);
        Assert.False(task.IsCompleted);
        await source.CancelAsync();
        Assert.Equal(InputResultKind.Canceled, await task);

        async Task<InputResultKind> Read(bool cancelOnEscape, CancellationToken cancellationToken) => prompt switch
        {
            "YesNo" => await this.service.ReadYesNo(cancelOnEscape, prompt, cancellationToken),
            "Password" => (await this.service.ReadPassword(cancelOnEscape, prompt, cancellationToken)).Kind,
            _ => (await this.service.ReadLine(cancelOnEscape, prompt, cancellationToken)).Kind,
        };
    }

    [Fact(Timeout = Timeout)]
    public async Task APasswordIsNotShown()
    {
        const string Password = "p@ss-5f1c";
        this.console.EnterLine(Password, string.Empty);
        Assert.Equal(Password, (await this.service.ReadPassword(false, "Password: ", TestContext.Current.CancellationToken)).Text);
        Assert.Contains("Password: " + new string('*', Password.Length), this.console.Output);
        Assert.DoesNotContain(Password, this.console.Output);

        var result = await this.service.ReadPassword(false, "Password: ", TestContext.Current.CancellationToken); // The caller asks whether an empty password is intended.
        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Text);
    }

    [Fact(Timeout = Timeout)]
    public async Task ALineCanBeContinued()
    {
        var task = this.service.ReadLine(false, "Text: ", TestContext.Current.CancellationToken);
        this.console.Type("\"\"\"a");
        this.console.Press(ConsoleKey.Enter);
        this.console.Type("b\"\"\"");
        this.console.Press(ConsoleKey.Enter);
        Assert.Equal("\"\"\"a\nb\"\"\"", (await task).Text); // The parser of the command removes the delimiters.

        this.service.EnqueueLine("queued"); // For example by a command that enters another one
        Assert.Equal("queued", (await this.service.ReadLineAsync(TestContext.Current.CancellationToken)).Text);
    }

    [Fact]
    public void ALevelIsWrittenInTheColorOfTheSettings()
    {
        this.service.EnableColor = true;
        Check(new());

        var crystalControl = this.fixture.ServiceProvider.GetRequiredService<CrystalControl>();
        var colors = new LpSettings.ColorClass() { Debug = ConsoleColor.Blue, Information = ConsoleColor.Green, Warning = ConsoleColor.Cyan, Error = ConsoleColor.Magenta, Fatal = ConsoleColor.DarkRed, };
        crystalControl.GetCrystal<LpSettings>().Data.Color = colors;
        this.service.Load(crystalControl);
        Check(colors);

        void Check(LpSettings.ColorClass colors)
        {
            foreach (var (level, color) in new[] { (LogLevel.Debug, colors.Debug), (LogLevel.Information, colors.Information), (LogLevel.Warning, colors.Warning), (LogLevel.Error, colors.Error), (LogLevel.Fatal, colors.Fatal), })
            {
                var length = this.console.RawOutput.Length;
                this.service.WriteLine(level, "text");
                Assert.Contains(ConsoleHelper.GetForegroundColorEscapeCode(color) + "text", this.console.RawOutput[length..]);
            }
        }
    }

    [Theory]
    [InlineData("y", true)]
    [InlineData(" y", true)]
    [InlineData("YES", true)]
    [InlineData("n", true)]
    [InlineData("No", true)]
    [InlineData("", false)]
    [InlineData("x", false)]
    [InlineData("ye", false)]
    [InlineData("not", false)]
    public void TheConsoleAcceptsOnlyYesOrNo(string text, bool accepted)
    {// ReadYesNo relies on this.
        Assert.NotNull(ReadLineOptions.YesNo.SubmitHook);
        Assert.Equal(accepted ? text : null, ReadLineOptions.YesNo.SubmitHook(text));
    }
}
