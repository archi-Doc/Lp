// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;

namespace Lp;

/// <summary>
/// The settings that mergers and linkers have in common.<br/>
/// If the name is empty, a name is created from the name of the node.
/// </summary>
[TinyhandObject(ImplicitMemberNameAsKey = true, EnumAsString = true)]
public partial record MergerConfigurationBase
{
    [MaxLength(Alias.MaxAliasLength)]
    public partial string Name { get; set; } = string.Empty;
}

/// <summary>
/// The settings of a <see cref="Merger"/> or a <see cref="RelayMerger"/>. Each of them has its own file.
/// </summary>
[TinyhandObject(ImplicitMemberNameAsKey = true, EnumAsString = true, SkipDefaultValues = false)]
public partial record MergerConfiguration : MergerConfigurationBase
{
    public const string MergerFilename = "MergerConfiguration";
    public const string RelayMergerFilename = "RelayMergerConfiguration";
    public const int DefaultMaxCredit = 1_000_000;

    public enum Type
    {
        Multi,
        Single,
    }

    public MergerConfiguration()
    {
    }

    public IMergerService.InformationResult ToInformationResult()
    {
        return new IMergerService.InformationResult() with { MergerName = this.Name, };
    }

    public Type MergerType { get; set; }

    public Credit? SingleCredit { get; set; }

    public int MaxCredits { get; set; } = DefaultMaxCredit;

    [TinyhandOnDeserialized]
    public void OnDeserialized()
    {
        if (this.MergerType == Type.Single)
        {
            this.MaxCredits = 1;
        }
        else if (this.MaxCredits <= 0)
        {// Earlier versions wrote 0 instead of the default.
            this.MaxCredits = DefaultMaxCredit;
        }
    }
}
