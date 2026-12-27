// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using Arc.Unit;
using Lp;

namespace xUnitTest;

/// <summary>
/// An <see cref="IUserInterfaceService"/> that answers password prompts from a script, and ReadLine from <see cref="LineSource"/>.<br/>
/// A <see langword="null"/> entry, or the end of the script, is answered as <see cref="InputResultKind.Terminated"/>.
/// </summary>
internal sealed class ScriptedUserInterfaceService : IUserInterfaceService
{
    private readonly Queue<string?> passwords;

    public ScriptedUserInterfaceService(params string?[] passwords)
    {
        this.passwords = new(passwords);
    }

    public int PasswordRequests { get; private set; }

    /// <summary>
    /// Gets the tokens of all requests for input, in order.
    /// </summary>
    public ConcurrentQueue<CancellationToken> InputTokens { get; } = new();

    /// <summary>
    /// Gets the lines that the user sees. A text that contains newlines is several lines, as on the console.
    /// </summary>
    public ConcurrentQueue<string> Lines { get; } = new(); // Remote output is written by several threads.

    /// <summary>
    /// Gets the texts that have been written without a newline.
    /// </summary>
    public ConcurrentQueue<string> Texts { get; } = new();

    /// <summary>
    /// Gets or sets the function that is called for each ReadLine and returns the line that the user enters, or <see langword="null"/> if there is no scripted answer.
    /// </summary>
    public Func<string?>? LineSource { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a prompt without a scripted answer waits until it is canceled, instead of being terminated at once.
    /// </summary>
    public bool WaitsForCancellation { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a yes/no prompt is answered with yes.
    /// </summary>
    public bool AnswersYes { get; set; }

    public bool EnableColor { get; set; }

    public bool KeyAvailable => false;

    public Task<InputResult> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        this.PasswordRequests++;
        this.InputTokens.Enqueue(cancellationToken);
        return this.passwords.TryDequeue(out var password) && password is not null
            ? Task.FromResult(new InputResult(password))
            : this.NoInput(cancellationToken);
    }

    public Task<InputResult> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        this.InputTokens.Enqueue(cancellationToken);
        return this.LineSource?.Invoke() is { } line
            ? Task.FromResult(new InputResult(line))
            : this.NoInput(cancellationToken);
    }

    public async Task<InputResultKind> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        this.InputTokens.Enqueue(cancellationToken);
        return this.AnswersYes ? InputResultKind.Success : (await this.NoInput(cancellationToken)).Kind;
    }

    public Task<InputResult> ReadLineAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new InputResult(InputResultKind.Terminated));

    public ConsoleKeyInfo ReadKey(bool intercept) => default;

    public void EnqueueLine(string? message = null)
    {
    }

    public void WriteLine(LogLevel logLevel, string? message)
        => this.WriteLine(message.AsSpan());

    public void Write(string? message = null, ConsoleColor color = ConsoleColor.Gray)
        => this.Write(message.AsSpan(), color);

    public void Write(ReadOnlySpan<char> message, ConsoleColor color = ConsoleColor.Gray)
        => this.Texts.Enqueue(message.ToString());

    public void WriteLine(string? message = null, ConsoleColor color = ConsoleColor.Gray)
        => this.WriteLine(message.AsSpan(), color);

    public void WriteLine(ReadOnlySpan<char> message, ConsoleColor color = ConsoleColor.Gray)
    {
        foreach (var x in message.Split('\n'))
        {
            this.Lines.Enqueue(message[x].ToString());
        }
    }

    private async Task<InputResult> NoInput(CancellationToken cancellationToken)
    {
        if (!this.WaitsForCancellation)
        {
            return new(InputResultKind.Terminated);
        }

        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return new(InputResultKind.Canceled);
    }
}
