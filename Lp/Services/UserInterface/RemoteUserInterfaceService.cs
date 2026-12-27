// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;

namespace Lp.Services;

/// <summary>
/// This is a wrapper class that sends local console calls to a remote endpoint.
/// </summary>
internal class RemoteUserInterfaceService : IUserInterfaceService
{
    private readonly IRemoteUserInterfaceReceiver receiver;
    private readonly Lock lockObject = new();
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
        this.Enqueue(() => this.receiver.Write(message, color));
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

        this.Enqueue(() => this.receiver.WriteLine(++this.lineNumber, logLevel, message));
    }

    public void WriteLine(string? message = default, ConsoleColor color = ConsoleHelper.DefaultColor)
    {
        color = this.EnableColor ? color : ConsoleHelper.DefaultColor;
        this.Enqueue(() => this.receiver.WriteLine(++this.lineNumber, message, color));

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

    private void Enqueue(Func<Task> write)
    {// The remote console handles each transmission separately, so wait for the previous one to keep the order.
        using (this.lockObject.EnterScope())
        {
            this.lastWrite = WriteAfter(this.lastWrite, write);
        }

        static async Task WriteAfter(Task previous, Func<Task> write)
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await write().ConfigureAwait(false);
        }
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
