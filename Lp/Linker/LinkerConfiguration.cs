// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp;

/// <summary>
/// The settings of the <see cref="Linker"/>, stored in the file <see cref="Filename"/>.
/// </summary>
[TinyhandObject(ImplicitMemberNameAsKey = true, EnumAsString = true)]
public partial record LinkerConfiguration : MergerConfigurationBase
{
    public const string Filename = "LinkerConfiguration.tinyhand";

    public LinkerConfiguration()
    {
    }
}
