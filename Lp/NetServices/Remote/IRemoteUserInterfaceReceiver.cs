// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.NetServices;

[NetService]
public interface IRemoteUserInterfaceReceiver : INetService
{
    Task Write(string? message, ConsoleColor color);

    Task WriteLine(int lineNumber, string? message, ConsoleColor color);

    Task WriteLine(int lineNumber, LogLevel logLevel, string? message);

    Task<NetResultAndValue<RemoteInputResult>> ReadLine(CancellationToken cancellationToken);

    Task<NetResultAndValue<RemoteInputResult>> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken);

    Task<NetResultAndValue<RemoteInputResult>> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken);

    Task<NetResultAndValue<RemoteInputResult>> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken);

    Task ReturnInputControl(int id);

    IUserInterfaceService UserInterfaceService { get; set; }

    string OutputPrefix { get; set; }

    string InputPrefix { get; set; }

    int Id { get; set; }
}
