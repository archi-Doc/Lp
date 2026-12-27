// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere;

namespace xUnitTest;

/// <summary>
/// Lets the commands accept the loopback address of the test nodes until it is disposed. Otherwise, they accept only public addresses.<br/>
/// It changes the whole process, so use it only in the test classes of <see cref="Lp.LpFixtureCollection"/>. A test that expects such an address to be rejected belongs to the collection too.
/// </summary>
internal sealed class LocalAddressScope : IDisposable
{
    private readonly bool skipValidation = NetAddress.SkipValidation;

    public LocalAddressScope()
    {
        NetAddress.SkipValidation = true;
    }

    public void Dispose()
        => NetAddress.SkipValidation = this.skipValidation;
}
