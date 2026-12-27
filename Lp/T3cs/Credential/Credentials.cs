// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.T3cs;

/// <summary>
/// The credentials that this node knows: the mergers and linkers, and the linkages between credits.<br/>
/// There is one instance for each unit. It is saved, and entries that are no longer valid are removed when it is loaded.
/// </summary>
[TinyhandObject(UseServiceProvider = true)]
public sealed partial class Credentials
{
    #region FieldAndProperty

    [Key(0)]
    public CredentialNodes Nodes { get; private set; } = new();

    [Key(1)]
    public CredentialLinks Links { get; private set; } = new();

    #endregion

    public Credentials()
    {
    }

    private void Validate()
    {
        this.Nodes.Validate();
        this.Links.Validate();
    }

    [TinyhandOnDeserialized]
    private void OnDeserialized()
    {
        this.Validate();
    }
}
