// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;
using Netsphere.Crypto;

namespace Playground;

/// <summary>
/// The network service that the commands of the playground call. This node provides it itself.
/// </summary>
[NetService]
public interface ITestService : INetService, INetServiceWithUpdateAgreement
{
    Task<string?> DoubleString(string input, CancellationToken cancellationToken = default);

    Task<byte[]?> Pingpong(byte[] data, CancellationToken cancellationToken = default);
}

[NetObject]
internal class TestServiceImpl : ITestService
{
    async Task<string?> ITestService.DoubleString(string input, CancellationToken cancellationToken)
        => input + input;

    // [NetServiceFilter<NullFilter>]
    public async Task<byte[]?> Pingpong(byte[] data, CancellationToken cancellationToken)
    {
        return data;
    }

    async Task<NetResult> INetServiceWithUpdateAgreement.UpdateAgreement(CertificateToken<ConnectionAgreement> token)
    {
        var transmissionContext = TransmissionContext.Current;
        if (!transmissionContext.ServerConnection.ValidateAndVerifyWithSalt(token))
        {// Invalid token
            return NetResult.NotAuthenticated;
        }

        return NetResult.Success;
    }
}
