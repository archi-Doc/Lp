// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.NetServices;

/// <summary>
/// The host of a distributed benchmark. A node offers it only if <see cref="Data.LpOptions.TestFeatures"/> is enabled.<br/>
/// A runner registers with <c>ConnectBidirectionally</c>, sends requests when it is started, and reports the result.
/// </summary>
[NetService]
public interface IRemoteBenchHost : IRemoteBenchService, INetServiceWithConnectBidirectionally, INetServiceWithUpdateAgreement
{
    Task<byte[]?> Pingpong(byte[] data);

    Task<SendStreamAndReceive<ulong>?> GetHash(long maxLength);

    Task Report(RemoteBenchRecord record);
}

/// <summary>
/// The part of the benchmark host that calculates the hash of received data.
/// </summary>
[NetService]
public interface IRemoteBenchService : INetService
{
    Task<ulong> GetHash(byte[] data);
}
