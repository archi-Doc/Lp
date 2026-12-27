// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc.Threading;

namespace xUnitTest;

/// <summary>
/// Terminates a session (a prompt that reads and executes commands) while one of its commands runs.
/// </summary>
internal static class SessionTermination
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Terminates the session of the last command. An <see cref="ExecutionGroup"/> cancels its children before itself, and here the time between them is long enough for another command.
    /// </summary>
    /// <param name="stack">The stack on which the command is the last one.</param>
    /// <param name="hasEnded">Returns <see langword="true"/> if the session has ended. The session is not canceled earlier.</param>
    /// <returns>A task that is completed when the session is canceled.</returns>
    public static Task TerminateSession(this ExecutionStack stack, Func<bool> hasEnded)
    {
        var session = stack.LastCore!.Parent!;
        var lastChild = new ExecutionGroup(session); // Canceled after the command, and before the session.
        lastChild.CancellationToken.Register(() => SpinWait.SpinUntil(hasEnded, Timeout));
        return Task.Run(() => session.RequestTermination());
    }
}
