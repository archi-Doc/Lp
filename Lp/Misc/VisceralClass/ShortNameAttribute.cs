// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Data;

/// <summary>
/// Sets the name by which <see cref="IVisceralOperation{T}"/> finds a member. It replaces the name of the member.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public class ShortNameAttribute : Attribute
{
    public string Name { get; set; }

    public ShortNameAttribute(string name)
    {
        this.Name = name;
    }
}
