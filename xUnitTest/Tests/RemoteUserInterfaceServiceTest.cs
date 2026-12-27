// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Threading.Channels;
using Arc.Unit;
using Lp;
using Lp.NetServices;
using Lp.Services;
using Netsphere;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="RemoteUserInterfaceService"/> without a network: the output is sent in order, a prompt waits for it unless it is canceled, and waiting lines of the same color are sent together.
/// </summary>
public class RemoteUserInterfaceServiceTest
{
    private readonly ManualReceiver receiver = new();
    private readonly RemoteUserInterfaceService service;

    public RemoteUserInterfaceServiceTest()
    {
        this.service = new(this.receiver);
    }

    [Fact]
    public void AConnectionKeepsItsFirstConsole()
    {
        var context = new UserInterfaceServiceContext();
        Assert.Null(context.Receiver);
        context.InitializeRemote(this.receiver);
        context.InitializeRemote(new ManualReceiver());
        Assert.Same(this.receiver, context.Receiver);
    }

    [Fact]
    public async Task TheOutputIsSentInOrder()
    {// The remote console handles every call separately, so a call must not start before the previous one has been answered.
        this.service.WriteLine("a");
        this.service.Write("b");
        this.service.WriteLine(LogLevel.Error, "c");
        this.service.WriteLine("d".AsSpan());
        this.service.Write("e".AsSpan());
        var prompt = this.service.ReadLine(true, "f", TestContext.Current.CancellationToken);

        var expected = new[] { "0 a", "b", "1 c", "2 d", "e", "f", };
        for (var i = 0; i < expected.Length; i++)
        {
            var (text, completion) = await this.receiver.Next();
            Assert.Equal(expected[i], text);
            Assert.Equal(i + 1, this.receiver.CallCount);
            completion.SetResult();
        }

        Assert.Equal(ManualReceiver.Answer, (await prompt).Text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EveryPromptWaitsForTheOutput(int kind)
    {// The output explains the question.
        this.service.WriteLine("a");
        var prompt = this.Prompt(kind, TestContext.Current.CancellationToken);

        var (_, output) = await this.receiver.Next();
        Assert.Equal(1, this.receiver.CallCount);
        output.SetResult();
        (await this.receiver.Next()).Completion.SetResult();
        await prompt;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task ACanceledPromptDoesNotWaitForTheOutput(int kind)
    {
        this.service.WriteLine("a"); // Never answered
        await this.receiver.Next();
        var prompt = this.Prompt(kind, new(true));
        (await this.receiver.Next()).Completion.SetResult();
        await prompt;
    }

    [Fact]
    public async Task FlushWaitsForTheOutput()
    {
        Assert.True(this.service.Flush().IsCompleted);
        this.service.WriteLine("a");
        this.service.WriteLine("b");
        var flush = this.service.Flush();
        (await this.receiver.Next()).Completion.SetResult();
        var (text, completion) = await this.receiver.Next();
        Assert.Equal("1 b", text);
        Assert.False(flush.IsCompleted);
        completion.SetResult();
        await flush;
    }

    [Fact]
    public async Task WaitingLinesOfTheSameColorAreSentTogether()
    {// A transmission for each line would take a round trip for each line.
        this.service.WriteLine("a");
        this.service.WriteLine("b");
        this.service.WriteLine("c\nd");
        this.service.WriteLine("e".AsSpan());
        this.service.WriteLine("f", ConsoleColor.Red);
        this.service.WriteLine("g", ConsoleColor.Red);
        this.service.WriteLine(LogLevel.Error, "h");
        this.service.WriteLine(LogLevel.Error, "i");
        this.service.WriteLine(LogLevel.Warning, "j");
        this.service.WriteLine("k");
        var flush = this.service.Flush();

        await this.Expect("0 a", "1 b\nc\nd\ne", "2 f\ng", "3 h\ni", "4 j", "5 k");
        await flush;
    }

    [Fact]
    public async Task TextWithoutANewLineAndBlankLinesAreSentSeparately()
    {// The remote console writes the prefix once for each text, and none for a blank line.
        this.service.WriteLine("a");
        this.service.Write("b");
        this.service.Write("c");
        this.service.WriteLine("d");
        this.service.WriteLine();
        this.service.WriteLine("e");
        this.service.WriteLine(string.Empty);
        this.service.WriteLine("f");

        await this.Expect("0 a", "b", "c", "1 d", "2 ", "3 e", "4 ", "5 f");
    }

    [Fact]
    public async Task TheLengthOfATransmissionIsLimited()
    {// A block that is too large would be refused, and all lines would be lost.
        const int Lines = 100;
        var line = new string('x', 1_000);
        this.service.WriteLine("a");
        for (var i = 0; i < Lines; i++)
        {
            this.service.WriteLine(line);
        }

        this.service.WriteLine(new string('y', 1_000_000)); // One long line is sent as it is.
        await this.Expect("0 a");

        var count = 0;
        while (count < Lines)
        {
            var (text, completion) = await this.receiver.Next();
            Assert.InRange(text!.Length, 1_000, 20_000);
            count += text.Count(x => x == '\n') + 1;
            completion.SetResult();
        }

        Assert.Equal(Lines, count);
        Assert.InRange(this.receiver.CallCount, 2, 20);
        var (lastText, lastCompletion) = await this.receiver.Next();
        Assert.EndsWith(new string('y', 1_000_000), lastText);
        lastCompletion.SetResult();
        await this.service.Flush();
    }

    private async Task Expect(params string[] expected)
    {
        foreach (var x in expected)
        {
            var (text, completion) = await this.receiver.Next();
            Assert.Equal(x, text);
            completion.SetResult();
        }
    }

    private Task Prompt(int kind, CancellationToken cancellationToken) => kind switch
    {
        0 => this.service.ReadLineAsync(cancellationToken),
        1 => this.service.ReadLine(true, "b", cancellationToken),
        2 => this.service.ReadPassword(true, "b", cancellationToken),
        _ => this.service.ReadYesNo(true, "b", cancellationToken),
    };

    private sealed class ManualReceiver : IRemoteUserInterfaceReceiver
    {// Answers a call when the test completes it.
        public const string Answer = "answer";

        private readonly Channel<(string? Text, TaskCompletionSource Completion)> calls = Channel.CreateUnbounded<(string?, TaskCompletionSource)>();
        private int callCount;

        public int CallCount => Volatile.Read(ref this.callCount);

        public IUserInterfaceService UserInterfaceService { get; set; } = default!;

        public string OutputPrefix { get; set; } = string.Empty;

        public string InputPrefix { get; set; } = string.Empty;

        public int Id { get; set; }

        public Task Write(string? message, ConsoleColor color) => this.Call(message);

        public Task WriteLine(int lineNumber, string? message, ConsoleColor color) => this.Call($"{lineNumber} {message}");

        public Task WriteLine(int lineNumber, LogLevel logLevel, string? message) => this.Call($"{lineNumber} {message}");

        public Task<NetResultAndValue<RemoteInputResult>> ReadLine(CancellationToken cancellationToken) => this.CallAndAnswer(default);

        public Task<NetResultAndValue<RemoteInputResult>> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken) => this.CallAndAnswer(description);

        public Task<NetResultAndValue<RemoteInputResult>> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken) => this.CallAndAnswer(description);

        public Task<NetResultAndValue<RemoteInputResult>> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken) => this.CallAndAnswer(description);

        public Task ReturnInputControl(int id) => Task.CompletedTask;

        public async Task<(string? Text, TaskCompletionSource Completion)> Next()
            => await this.calls.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(20));

        private Task Call(string? text)
        {
            Interlocked.Increment(ref this.callCount);
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            this.calls.Writer.TryWrite((text, completion));
            return completion.Task;
        }

        private async Task<NetResultAndValue<RemoteInputResult>> CallAndAnswer(string? text)
        {
            await this.Call(text);
            return new(new RemoteInputResult(new InputResult(Answer)));
        }
    }
}
