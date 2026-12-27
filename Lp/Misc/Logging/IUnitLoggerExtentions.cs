// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp;

/// <summary>
/// Writes the localized text of an identifier of <see cref="Hashed"/> to a log.
/// </summary>
public static class IUnitLoggerExtentions
{
    public static void Write(this LogWriter writer, ulong hash)
        => writer.Write(HashedString.Get(hash));

    public static void Write(this LogWriter writer, ulong hash, object obj1)
        => writer.Write(HashedString.Get(hash, obj1));

    public static void Write(this LogWriter writer, ulong hash, object obj1, object obj2)
        => writer.Write(HashedString.Get(hash, obj1, obj2));
}
