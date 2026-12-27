// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Lp.Data;

/// <summary>
/// Reads and writes the public fields and properties of an instance by name.<br/>
/// <see cref="TryGet{TValue}"/> and <see cref="TrySet{TValue}"/> return false if there is no such member, or if it cannot be read or written with the specified type. <see cref="TryGet{TValue}"/> also returns false if the value is null.
/// </summary>
/// <typeparam name="T">The type of the instance.</typeparam>
public interface IVisceralOperation<T>
{
    public string[] GetNames();

    public bool TryGet<TValue>(string name, [MaybeNullWhen(false)] out TValue value);

    public bool TrySet<TValue>(string name, TValue value);
}
