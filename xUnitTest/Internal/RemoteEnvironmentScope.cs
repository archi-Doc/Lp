// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;

namespace xUnitTest;

/// <summary>
/// Sets the environment variables that replace the omitted options of the remote commands, until it is disposed.<br/>
/// It changes the whole process, so use it only in the test classes of <see cref="Lp.LpFixtureCollection"/>.
/// </summary>
internal sealed class RemoteEnvironmentScope : IDisposable
{
    private readonly string? node = Environment.GetEnvironmentVariable(NetConstants.NodeName); // Of the developer
    private readonly string? secretKey = Environment.GetEnvironmentVariable(NetConstants.RemoteSecretKeyName);

    public RemoteEnvironmentScope(string? node, string? secretKey)
        => Set(node, secretKey);

    public void Dispose()
        => Set(this.node, this.secretKey);

    private static void Set(string? node, string? secretKey)
    {
        Environment.SetEnvironmentVariable(NetConstants.NodeName, node);
        Environment.SetEnvironmentVariable(NetConstants.RemoteSecretKeyName, secretKey);
    }
}
