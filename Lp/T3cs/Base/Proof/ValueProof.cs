// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// A value that is confirmed by its owner. In contrast, a merger signs a <see cref="MergedProof"/>.
/// </summary>
[TinyhandObject]
public sealed partial class ValueProof : ProofWithValue
{
    #region FieldAndProperty

    #endregion

    public ValueProof(Value value)
        : base(value)
    {
    }
}
