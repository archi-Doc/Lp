// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;

namespace Lp.Services;

/// <summary>
/// Selects the console of a service scope. After <see cref="InitializeRemote"/>, <see cref="IUserInterfaceService"/> is the console of the remote user, otherwise the local console.<br/>
/// The first initialization is final, and it must take place before the service is resolved.
/// </summary>
public class UserInterfaceServiceContext
{
    public bool Initialized { get; private set; }

    public IRemoteUserInterfaceReceiver? Receiver { get; private set; }

    public UserInterfaceServiceContext()
    {
    }

    public void InitializeLocal()
    {
        if (this.Initialized)
        {
            return;
        }

        this.Initialized = true;
    }

    public void InitializeRemote(IRemoteUserInterfaceReceiver receiver)
    {
        if (this.Initialized)
        {
            return;
        }

        this.Receiver = receiver; // First, because another command of the connection may already see that it is initialized.
        this.Initialized = true;
    }
}
