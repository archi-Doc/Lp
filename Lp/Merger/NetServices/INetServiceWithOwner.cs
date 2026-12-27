// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// A service whose client authenticates as the owner of a credit.<br/>
/// <see cref="Services.LpService"/> connects to such a service, and authenticates before it returns the service.
/// </summary>
public interface INetServiceWithOwner : INetService
{
    Task<NetResult> Authenticate(OwnerToken token);
}
