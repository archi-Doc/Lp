// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.NetServices;

/// <summary>
/// Runs the commands of a remote user on this node. The node offers the service only if <see cref="Data.LpOptions.RemotePublicKey"/> is set.<br/>
/// Call <see cref="ConnectBidirectionally"/> first, with a token signed with that key. The output goes to the <see cref="IRemoteUserInterfaceReceiver"/> of the caller.
/// </summary>
[NetService]
public interface IRemoteUserInterfaceSender : INetService
{
    Task<NetResultAndValue<string>> ConnectBidirectionally(CertificateToken<ConnectionAgreement> token);

    Task<NetResult> Send(int id, string message);

    Task<NetResult> Cancel(int id);
}
