// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.NetServices;

/// <summary>
/// Transfers <see cref="InputResult"/> to the remote node, including the reason if there is no input.
/// </summary>
[TinyhandObject]
public partial record class RemoteInputResult
{
    [Key(0)]
    public InputResultKind Kind { get; private set; } = InputResultKind.Terminated;

    [Key(1)]
    public string Text { get; private set; } = string.Empty;

    public RemoteInputResult(InputResult result)
    {
        this.Kind = result.Kind;
        this.Text = result.Text;
    }

    private RemoteInputResult()
    {
    }

    public InputResult ToInputResult()
        => this.Kind == InputResultKind.Success ? new(this.Text) : new(this.Kind);
}
