// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Buffers;
using System.Drawing;
using System.Text.RegularExpressions;
using Lp.Data;
using Lp.NetServices.Remote;

namespace Lp.NetServices;

/// <summary>
/// Shows the output of a remote command on the local console, with a prefix, and reads the input there.<br/>
/// A prompt ends when the command with the identifier <see cref="Id"/> is canceled.
/// </summary>
[NetObject]
public partial class RemoteUserInterfaceReceiverAgent : IRemoteUserInterfaceReceiver
{
    private const int WriterCapacity = 16;
    // public const string GroupName = "RemoteUi";

    // private readonly ExecutionRoot executionRoot;
    private readonly LpSettings lpSettings;
    private readonly ExecutionStack executionStack;
    // private readonly OrderedLineWriter writer;

    public IUserInterfaceService UserInterfaceService { get; set; }

    public string OutputPrefix { get; set; } = "[Remote] ";

    public string InputPrefix { get; set; } = "Remote >> ";

    public CancellationToken CancellationToken { get; set; }

    public int Id { get; set; }

    public RemoteUserInterfaceReceiverAgent(ExecutionRoot executionRoot, ExecutionStack executionStack, IUserInterfaceService userInterfaceService, LpSettings lpSettings)
    {
        // this.executionRoot = executionRoot;
        this.executionStack = executionStack;
        // this.executionGroup = this.executionRoot.GetOrAddGroup(false, GroupName);
        this.UserInterfaceService = userInterfaceService;
        this.lpSettings = lpSettings;

        /*this.writer = new(WriterCapacity, (message, color) =>
        {
            var r = StringHelper.AppendPrefix(this.OutputPrefix, message);
            this.UserInterfaceService.WriteLine(r.Rent.AsSpan(0, r.Length), color);
            if (r.Rent.Length > 0)
            {
                ArrayPool<char>.Shared.Return(r.Rent);
            }
        });*/
    }

    async Task<NetResultAndValue<RemoteInputResult>> IRemoteUserInterfaceReceiver.ReadLine(CancellationToken cancellationToken)
    {
        return await this.Read(x => this.UserInterfaceService.ReadLineAsync(x));
    }

    async Task<NetResultAndValue<RemoteInputResult>> IRemoteUserInterfaceReceiver.ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
    {
        return await this.Read(x => this.UserInterfaceService.ReadLine(cancelOnEscape, this.InputPrefix + description, x));

        /*using (var scope = this.executionStack.Push((x, signal) =>
        {
            if (signal == ExecutionSignal.Terminate)
            {
                x.CancellationTokenSource.Cancel();
            }
        }))
        {
            var result = await this.consoleUserInterfaceService.ReadLine(cancelOnEscape, this.InputPrefix + description, scope.CancellationToken);
            var state = TransmissionContext.Current.ServerConnection.CurrentState;
            return new(result.Text);
        }*/
    }

    async Task<NetResultAndValue<RemoteInputResult>> IRemoteUserInterfaceReceiver.ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
    {
        return await this.Read(x => this.UserInterfaceService.ReadPassword(cancelOnEscape, this.InputPrefix + description, x));
    }

    Task<NetResultAndValue<RemoteInputResult>> IRemoteUserInterfaceReceiver.ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken)
    {
        return this.Read(async x => new(await this.UserInterfaceService.ReadYesNo(cancelOnEscape, this.InputPrefix + description, x)));
    }

    Task IRemoteUserInterfaceReceiver.Write(string? message, ConsoleColor color)
    {
        this.UserInterfaceService.Write(this.OutputPrefix + this.ApplyColorOption(message), color);
        return Task.CompletedTask;
    }

    Task IRemoteUserInterfaceReceiver.WriteLine(int lineNumber, string? message, ConsoleColor color)
    {
        // this.writer.Add(lineNumber, message, color);

        var r = StringHelper.AppendPrefix(this.OutputPrefix, this.ApplyColorOption(message));
        this.UserInterfaceService.WriteLine(r.Rent.AsSpan(0, r.Length), color);
        if (r.Rent.Length > 0)
        {
            ArrayPool<char>.Shared.Return(r.Rent);
        }

        return Task.CompletedTask;
    }

    Task IRemoteUserInterfaceReceiver.WriteLine(int lineNumber, LogLevel logLevel, string? message)
    {
        /*var color = logLevel switch
        {
            LogLevel.Debug => this.lpSettings.Color.Information,
            LogLevel.Information => this.lpSettings.Color.Information,
            LogLevel.Warning => this.lpSettings.Color.Warning,
            LogLevel.Error => this.lpSettings.Color.Error,
            LogLevel.Fatal => this.lpSettings.Color.Fatal,
            _ => this.lpSettings.Color.Information,
        };

        this.writer.Add(lineNumber, message, color);*/

        var r = StringHelper.AppendPrefix(this.OutputPrefix, this.ApplyColorOption(message));
        this.UserInterfaceService.WriteLine(logLevel, r.Rent.AsSpan(0, r.Length).ToString());
        if (r.Rent.Length > 0)
        {
            ArrayPool<char>.Shared.Return(r.Rent);
        }

        return Task.CompletedTask;
    }

    Task IRemoteUserInterfaceReceiver.ReturnInputControl(int id)
    {
        if (this.executionStack.Find(id) is TaskCompletionGroup group)
        {
            group.SetCompleted();
        }

        return Task.CompletedTask;
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex ColorSequence();

    private string? ApplyColorOption(string? message)
    {// The server has already formatted its log lines with its own option, but the console belongs to the client.
        return message is null || this.UserInterfaceService.EnableColor ? message : ColorSequence().Replace(message, string.Empty);
    }

    private async Task<NetResultAndValue<RemoteInputResult>> Read(Func<CancellationToken, Task<InputResult>> function)
    {
        if (this.executionStack.Find(this.Id) is not { } core)
        {// The command has already been canceled, so nothing could end the prompt.
            return new(new RemoteInputResult(new InputResult(InputResultKind.Canceled)));
        }

        return new(new RemoteInputResult(await function(core.CancellationToken).ConfigureAwait(false)));
    }
}
