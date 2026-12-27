// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Data;

/// <summary>
/// Gives access to the members of an object by name.
/// </summary>
public sealed class VisceralClass
{
    private VisceralClass()
    {
    }

    /// <summary>
    /// Gets the operation that reads and writes the public members of an instance by name.
    /// </summary>
    /// <typeparam name="T">The type of the instance.</typeparam>
    /// <param name="instance">The instance. A structure is copied: the operation changes only its own copy.</param>
    /// <returns>The operation.</returns>
    public static IVisceralOperation<T>? TryGet<T>(T instance)
    {
        return new VisceralOperation<T>(Cached<T>.ope, instance);
    }

    internal static class Cached<T>
    {
#pragma warning disable SA1307 // Accessible fields should begin with upper-case letter
#pragma warning disable SA1401 // Fields should be private
        internal static VisceralOperator<T> ope;

        static Cached()
        {
            ope = new VisceralOperator<T>();
        }
    }
}
