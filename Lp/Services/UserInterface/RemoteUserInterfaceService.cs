// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Text;
using Lp.NetServices;

namespace Lp.Services;

/// <summary>
/// The console of a remote user. The output of a command is sent to the node of the user in the original order, and the input is read there.
/// </summary>
internal class RemoteUserInterfaceService : IUserInterfaceService
{
    private const int MaxJoinedLength = 16 * 1024; // Far below ConnectionAgreement.MaxBlockSize, because a block that is too large is not sent.

    private enum OutputKind
    {
        Text,
        Line,
        LogLine,
    }

    private readonly record struct OutputFormat(OutputKind Kind, ConsoleColor Color, LogLevel LogLevel);

    private sealed class Output
    {// One transmission to the remote console
        private readonly string? message;
        private StringBuilder? joined;

        public OutputFormat Format { get; }

        public Output(OutputFormat format, string? message)
        {
            this.Format = format;
            this.message = message;
        }

        public bool TryJoin(OutputFormat format, string? message)
        {
            if (format != this.Format ||
                format.Kind == OutputKind.Text ||
                string.IsNullOrEmpty(message) ||
                string.IsNullOrEmpty(this.message))
            {// The remote console writes its prefix once for each text, and none for a blank line.
                return false;
            }

            if ((this.joined?.Length ?? this.message.Length) + message.Length >= MaxJoinedLength)
            {
                return false;
            }

            this.joined ??= new(this.message);
            this.joined.Append('\n').Append(message);
            return true;
        }

        public string? GetMessage()
            => this.joined?.ToString() ?? this.message;
    }

    private readonly IRemoteUserInterfaceReceiver receiver;
    private readonly Lock lockObject = new();
    private Output? waitingOutput; // lockObject. The last output, until it is sent.
    private Task lastWrite = Task.CompletedTask;
    private int lineNumber = -1;

    public RemoteUserInterfaceService(IRemoteUserInterfaceReceiver receiver)
    {
        this.receiver = receiver;
    }

    public bool EnableColor { get; set; } = true;

    public void Write(string? message = null, ConsoleColor color = (ConsoleColor)(-1))
    {
        color = this.EnableColor ? color : ConsoleHelper.DefaultColor;
        this.Enqueue(new(OutputKind.Text, color, default), message);
    }

    public void Write(ReadOnlySpan<char> message, ConsoleColor color = (ConsoleColor)(-1))
    {
        this.Write(message.ToString(), color);
    }

    public void WriteLine(LogLevel logLevel, string? message)
    {
        if (!this.EnableColor)
        {// The receiver selects the color of the level.
            this.WriteLine(message);
            return;
        }

        this.Enqueue(new(OutputKind.LogLine, default, logLevel), message);
    }

    public void WriteLine(string? message = default, ConsoleColor color = ConsoleHelper.DefaultColor)
    {
        color = this.EnableColor ? color : ConsoleHelper.DefaultColor;
        this.Enqueue(new(OutputKind.Line, color, default), message);

        /*var r = StringHelper.AppendPrefix(this.Prefix, message);
        this.console.WriteLine(r.Rent.AsSpan(0, r.Length), color);
        if (r.Rent.Length > 0)
        {
            ArrayPool<char>.Shared.Return(r.Rent);
        }*/
    }

    public void WriteLine(ReadOnlySpan<char> message, ConsoleColor color = ConsoleHelper.DefaultColor)
    {
        this.WriteLine(message.ToString(), color);

        /*var r = StringHelper.AppendPrefix(this.Prefix, message);
        this.console.WriteLine(r.Rent.AsSpan(0, r.Length), color);
        if (r.Rent.Length > 0)
        {
            ArrayPool<char>.Shared.Return(r.Rent);
        }*/
    }

    public void EnqueueLine(string? message = null)
    {
    }

    public ConsoleKeyInfo ReadKey(bool intercept) => default;

    public bool KeyAvailable => false;

    public Task<InputResult> ReadLineAsync(CancellationToken cancellationToken)
        => this.Read(() => this.receiver.ReadLine(cancellationToken), cancellationToken);

    public Task<InputResult> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
        => this.Read(() => this.receiver.ReadLine(cancelOnEscape, description, cancellationToken), cancellationToken);

    public Task<InputResult> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
        => this.Read(() => this.receiver.ReadPassword(cancelOnEscape, description, cancellationToken), cancellationToken);

    public async Task<InputResultKind> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
        => (await this.Read(() => this.receiver.ReadYesNo(cancelOnEscape, description, cancellationToken), cancellationToken).ConfigureAwait(false)).Kind;

    /// <summary>
    /// Waits until the previous output has been displayed on the remote console. If the connection is lost, the output is discarded.
    /// </summary>
    /// <returns>A task that represents the wait.</returns>
    internal Task Flush()
    {
        using (this.lockObject.EnterScope())
        {
            return this.lastWrite;
        }
    }

    private void Enqueue(OutputFormat format, string? message)
    {// The remote console handles each transmission separately, so wait for the previous one to keep the order. The lines that are written meanwhile are sent together.
        using (this.lockObject.EnterScope())
        {
            if (this.waitingOutput?.TryJoin(format, message) == true)
            {
                return;
            }

            this.waitingOutput = new(format, message);
            this.lastWrite = this.SendAfter(this.lastWrite, this.waitingOutput);
        }
    }

    private async Task SendAfter(Task previous, Output output)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        string? message;
        using (this.lockObject.EnterScope())
        {
            if (this.waitingOutput == output)
            {// The next line needs its own transmission.
                this.waitingOutput = null;
            }

            message = output.GetMessage();
        }

        var format = output.Format;
        await (format.Kind switch
        {
            OutputKind.Text => this.receiver.Write(message, format.Color),
            OutputKind.Line => this.receiver.WriteLine(++this.lineNumber, message, format.Color),
            _ => this.receiver.WriteLine(++this.lineNumber, format.LogLevel, message),
        }).ConfigureAwait(false);
    }

    private async Task<InputResult> Read(Func<Task<NetResultAndValue<RemoteInputResult>>> read, CancellationToken cancellationToken)
    {
        await this.Flush().WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); // The output explains the question. If the command is canceled, do not wait for it.
        var result = await read().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is { } value)
        {
            return value.ToInputResult();
        }

        // The command was canceled, or the connection was lost.
        return new(cancellationToken.IsCancellationRequested ? InputResultKind.Canceled : InputResultKind.Terminated);
    }
}
