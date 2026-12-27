// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Netsphere.Crypto;

namespace Lp.T3cs;

/// <summary>
/// The statement of an owner about its own value, which nobody else confirms. In contrast, a merger signs a <see cref="MergedProof"/>. Not used yet.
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
