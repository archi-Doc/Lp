// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Lp.T3cs;

namespace Lp.Services;

/// <summary>
/// Creates and locks equity credits in the persistent storage of this node, for example for the root of a domain. The credits of a <see cref="Merger"/> are stored separately.
/// </summary>
public class CreditService
{
    private readonly CreditPoint.GoshujinClass creditPoints;

    public CreditService(CreditPoint.GoshujinClass creditPoints)
    {
        this.creditPoints = creditPoints;
    }

    /// <summary>
    /// Creates the credit if it does not exist, and locks it. Dispose the returned scope to release the lock.
    /// </summary>
    /// <param name="creditIdentity">The identity of the credit.</param>
    /// <param name="cancellationToken">The token to end the wait for the lock.</param>
    /// <returns>The scope of the credit. It is not valid if the identity is not valid, or if the lock was not acquired before the timeout or the cancellation.</returns>
    public async ValueTask<DataScope<EquityCredit>> CreateEquityCredit(CreditIdentity creditIdentity, CancellationToken cancellationToken = default)
    {
        var credit = creditIdentity.ToCredit();
        if (credit is null)
        {
            return new DataScope<EquityCredit>(DataScopeResult.Obsolete);
        }

        var dataScope = await this.creditPoints.TryLock(credit, AcquisitionMode.GetOrCreate, LpParameters.LockTimeout, cancellationToken, x =>
        {
            var obj = new EquityCredit();
            obj.Initialize(credit, creditIdentity);
            return obj;
        }).ConfigureAwait(false);

        return Unsafe.As<DataScope<CreditBase>, DataScope<EquityCredit>>(ref dataScope);
    }
}
