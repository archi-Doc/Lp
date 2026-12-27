// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using SimplePrompt;

namespace xUnitTest;

/// <summary>
/// A console that is independent of the terminal and of <see cref="SimpleConsole.Instance"/>, whose input ends for good with the first unit of the process.<br/>
/// The input comes from <see cref="EnterLine"/>, <see cref="Type"/> and <see cref="Press"/>, and the output is collected.
/// </summary>
internal sealed partial class TestConsole : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(5);

    private readonly SynchronizedWriter writer = new();
    private readonly CancellationTokenSource source = new();
    private readonly Task worker;

    public TestConsole()
    {
        this.Console = Create(this.writer);
        SetWindowSizeReader(this.Console, static () => (1_000, 100)); // Wide enough to keep each line in one piece.
        SetCursorPositionReader(this.Console, static _ => null);
        this.Console.EnableColor = false;
        this.worker = Task.Run(async () =>
        {
            while (!this.source.IsCancellationRequested)
            {
                Process(this.Console);
                await Task.Delay(Interval);
            }
        });
    }

    public SimpleConsole Console { get; }

    /// <summary>
    /// Gets the output, including the prompts and the input, without the escape sequences.
    /// </summary>
    public string Output => EscapeSequence().Replace(this.RawOutput, string.Empty);

    /// <summary>
    /// Gets the output with the escape sequences, such as the colors.
    /// </summary>
    public string RawOutput => this.writer.Text;

    /// <summary>
    /// Enters lines. Each one answers the next prompt.
    /// </summary>
    /// <param name="lines">The lines.</param>
    public void EnterLine(params string[] lines)
    {
        foreach (var x in lines)
        {
            this.Console.EnqueueLine(x);
        }
    }

    /// <summary>
    /// Presses a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="control">Whether the control key is pressed.</param>
    public void Press(ConsoleKey key, bool control = false)
        => this.Console.EnqueueKey(new(default, key, false, false, control));

    /// <summary>
    /// Types characters. They stay in the line until <see cref="Press"/> submits them.
    /// </summary>
    /// <param name="text">The characters.</param>
    public void Type(string text)
    {
        foreach (var x in text)
        {
            this.Console.EnqueueKey(new(x, default, false, false, false));
        }
    }

    public async ValueTask DisposeAsync()
    {
        await this.source.CancelAsync();
        await this.worker;
        this.source.Dispose();
    }

    [GeneratedRegex(@"\x1b\[[0-9;?]*[A-Za-z]")]
    private static partial Regex EscapeSequence();

    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern SimpleConsole Create(TextWriter underlyingTextWriter, TextWriter? outputWriter = null);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void Process(SimpleConsole console);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_WindowSizeReader")]
    private static extern void SetWindowSizeReader(SimpleConsole console, Func<(int Width, int Height)?> value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CursorPositionReader")]
    private static extern void SetCursorPositionReader(SimpleConsole console, Func<bool, (int Left, int Top)?> value);

    private sealed class SynchronizedWriter : StringWriter
    {// The console writes only spans, while a test reads the text.
        private readonly Lock lockObject = new();

        public string Text
        {
            get
            {
                using (this.lockObject.EnterScope())
                {
                    return this.ToString();
                }
            }
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            using (this.lockObject.EnterScope())
            {
                base.Write(buffer);
            }
        }
    }
}
