// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Writes to and reads from the console of the user who executes a command: the local console, or that of the remote user if the command was sent with <c>remote</c>.<br/>
/// Use it instead of the console itself in every command that can be executed remotely.
/// </summary>
public interface IUserInterfaceService : IConsoleService
{
    /// <summary>
    /// Enqueues a line of text as input, as if the user had typed and submitted it. The remote console ignores it.
    /// </summary>
    /// <param name="message">The text to submit. If null, empty input is submitted.</param>
    void EnqueueLine(string? message = null);

    /// <summary>
    /// Reads a line of input from the user.
    /// </summary>
    /// <param name="cancelOnEscape">If true, allows the user to cancel input with the Escape key.</param>
    /// <param name="description">An optional description to display to the user.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the read operation.</param>
    /// <returns>The input, or the reason why there is none (canceled or terminated).</returns>
    Task<InputResult> ReadLine(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Prompts the user for a yes/no response.
    /// </summary>
    /// <param name="cancelOnEscape">If true, allows the user to cancel input with the Escape key.</param>
    /// <param name="description">An optional description to display to the user.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the read operation.</param>
    /// <returns><see cref="InputResultKind.Success"/> for yes, <see cref="InputResultKind.No"/> for no, or the reason why there is no answer (canceled or terminated).</returns>
    Task<InputResultKind> ReadYesNo(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a password from the user. The input is masked.
    /// </summary>
    /// <param name="cancelOnEscape">If true, allows the user to cancel input with the Escape key.</param>
    /// <param name="description">An optional description to display to the user.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the read operation.</param>
    /// <returns>The password, which can be empty, or the reason why there is none (canceled or terminated).</returns>
    Task<InputResult> ReadPassword(bool cancelOnEscape, string? description, CancellationToken cancellationToken = default);

    /*/// <summary>
    /// Notifies the user with a message at the specified log level.
    /// </summary>
    /// <param name="logger">The logger to use for logging the notification.</param>
    /// <param name="level">The log level of the notification.</param>
    /// <param name="message">The message to display.</param>
    /// <returns>A task that represents the asynchronous notification operation.</returns>
    Task Notify(ILogger? logger, LogLevel level, string message);*/

    /// <summary>
    /// Writes a line in the color of a log level. Nothing is written to the log.
    /// </summary>
    /// <param name="logLevel">The log level that selects the color.</param>
    /// <param name="message">The message to display. If null, an empty line is written.</param>
    void WriteLine(LogLevel logLevel, string? message);
}
