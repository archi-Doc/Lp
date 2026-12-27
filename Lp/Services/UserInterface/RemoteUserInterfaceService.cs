// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;

namespace Lp.Services;

/// <summary>
/// This is a wrapper class that sends local console calls to a remote endpoint.
/// </summary>
internal class RemoteUserInterfaceService : IUserInterfaceService
{
    private readonly IRemoteUserInterfaceReceiver receiver;
    private int lineNumber = -1;

    public RemoteUserInterfaceService(IRemoteUserInterfaceReceiver receiver)
    {
        this.receiver = receiver;
    }

    public bool EnableColor { get; set; } = true;

    public void Write(string? message = null, ConsoleColor color = (ConsoleColor)(-1))
    {
        this.receiver.Write(message, this.EnableColor ? color : ConsoleHelper.DefaultColor);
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

        this.receiver.WriteLine(Interlocked.Increment(ref this.lineNumber), logLevel, message);
    }

    public void WriteLine(string? message = default, ConsoleColor color = ConsoleHelper.DefaultColor)
    {
        this.receiver.WriteLine(Interlocked.Increment(ref this.lineNumber), message, this.EnableColor ? color : ConsoleHelper.DefaultColor);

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

    public async Task<InputResult> ReadLineAsync(CancellationToken cancellationToken)
    {
        var result = await this.receiver.ReadLine(cancellationToken).ConfigureAwait(false);
        return ToInputResult(result, cancellationToken);
    }

    public async Task<InputResult> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        var result = await this.receiver.ReadLine(cancelOnEscape, description, cancellationToken).ConfigureAwait(false);
        return ToInputResult(result, cancellationToken);
    }

    public async Task<InputResult> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        var result = await this.receiver.ReadPassword(cancelOnEscape, description, cancellationToken).ConfigureAwait(false);
        return ToInputResult(result, cancellationToken);
    }

    public async Task<InputResultKind> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default)
    {
        var result = await this.receiver.ReadYesNo(cancelOnEscape, description, cancellationToken).ConfigureAwait(false);
        return ToInputResult(result, cancellationToken).Kind;
    }

    private static InputResult ToInputResult(NetResultAndValue<RemoteInputResult> result, CancellationToken cancellationToken)
    {
        if (result.IsSuccess && result.Value is { } value)
        {
            return value.ToInputResult();
        }

        // The command was canceled, or the connection was lost.
        return new(cancellationToken.IsCancellationRequested ? InputResultKind.Canceled : InputResultKind.Terminated);
    }
}
