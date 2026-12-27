// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Netsphere.Crypto;
using Tinyhand.IO;

namespace Lp.T3cs;

#pragma warning disable SA1401 // Fields should be private

/// <summary>
/// Two contracts joined into one: signed by the mergers of both sides, then by the linker that the proofs name.<br/>
/// <c>TryCreate()</c> joins the evidence for both sides. The linkage is valid after the linker has signed it (<see cref="SeedKeyExtensions.TrySign(SeedKey, Linkage)"/>).
/// </summary>
[TinyhandObject(ReservedKeyCount = Linkage.ReservedKeyCount)]
public partial class Linkage
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public const int ReservedKeyCount = 11;

    public const int SignatureLevel = TinyhandWriter.DefaultSignatureLevel + 10;

    #region FieldAndProperty

    [Key(0)]
    public Contract Contract1 { get; protected set; }

    [Key(1)]
    public Contract Contract2 { get; protected set; }

    [Key(2)]
    public long LinkedMics { get; protected set; }

    [Key(3)]
    public long ExpirationMics { get; protected set; }

    [Key(4, Level = SignatureLevel + 1)]
    private byte[]? linkerSignature;

    [Key(5, Level = TinyhandWriter.DefaultSignatureLevel + 1)]
    public byte[]? MergerSignature10 { get; protected set; }

    [Key(6, Level = TinyhandWriter.DefaultSignatureLevel + 2)]
    public byte[]? MergerSignature11 { get; protected set; }

    [Key(7, Level = TinyhandWriter.DefaultSignatureLevel + 3)]
    public byte[]? MergerSignature12 { get; protected set; }

    [Key(8, Level = TinyhandWriter.DefaultSignatureLevel + 1)]
    public byte[]? MergerSignature20 { get; protected set; }

    [Key(9, Level = TinyhandWriter.DefaultSignatureLevel + 2)]
    public byte[]? MergerSignature21 { get; protected set; }

    [Key(10, Level = TinyhandWriter.DefaultSignatureLevel + 3)]
    public byte[]? MergerSignature22 { get; protected set; }

    public ContractableProof Proof1 => this.Contract1.Proof;

    public ContractableProof Proof2 => this.Contract2.Proof;

    #endregion

    public static bool TryCreate(ContractableEvidence evidence1, ContractableEvidence evidence2, [MaybeNullWhen(false)] out Linkage linkage)
        => TryCreate(() => new Linkage(), evidence1, evidence2, out linkage);

    protected Linkage()
    {
        this.Contract1 = default!;
        this.Contract2 = default!;
    }

    /// <summary>
    /// Hides the proofs that were signed by another key: replaces them with their hashes. This cannot be undone.
    /// </summary>
    /// <param name="owner">The key whose proofs remain visible.</param>
    public void StripProof(ref SignaturePublicKey owner)
    {
        if (!this.Proof1.GetSignatureKey().Equals(owner))
        {
            this.Contract1 = this.Contract1.StripProof();
        }

        if (!this.Proof2.GetSignatureKey().Equals(owner))
        {
            this.Contract2 = this.Contract2.StripProof();
        }
    }

    /// <summary>
    /// Validates the visible proofs, and checks that they name exactly one linker. Does not verify any signature.
    /// </summary>
    /// <param name="validationOptions">The options for the validation of the proofs.</param>
    /// <returns><c>true</c> if the linkage is valid; otherwise, <c>false</c>.</returns>
    public bool Validate(ValidationOption validationOptions = default)
        => this.Validate(validationOptions, out _);

    /// <summary>
    /// Validates the linkage, and verifies the signatures of the mergers and the linker.<br/>
    /// Does not verify the signatures of the proofs, and does not check <see cref="ExpirationMics"/>.
    /// </summary>
    /// <param name="validationOptions">The options for the validation of the proofs.</param>
    /// <returns><c>true</c> if the linkage and the signatures are valid; otherwise, <c>false</c>.</returns>
    public bool ValidateAndVerify(ValidationOption validationOptions = default)
    {
        if (!this.Validate(validationOptions, out var linkerPublicKey))
        {
            return false;
        }

        var evidence = ContractableEvidence.Pool.Rent();
        try
        {
            evidence.FromLinkage(this, true);
            if (!evidence.ValidateAndVerifyExceptProof(validationOptions))
            {
                return false;
            }

            evidence.FromLinkage(this, false);
            if (!evidence.ValidateAndVerifyExceptProof(validationOptions))
            {
                return false;
            }
        }
        finally
        {
            ContractableEvidence.Pool.Return(evidence);
        }

        var writer = TinyhandWriter.CreateFromBytePool();
        writer.Level = SignatureLevel;
        try
        {
            ((ITinyhandSerializable)this).Serialize(ref writer, TinyhandSerializerOptions.Signature);
            writer.FlushAndGetReadOnlySpan(out var span, out _);
            return linkerPublicKey.Verify(span, this.linkerSignature);
        }
        catch
        {
            return false;
        }
        finally
        {
            writer.Dispose();
        }
    }

    internal void SetSignInternal(byte[] sign)
    {
        this.linkerSignature = sign;
    }

    /// <summary>
    /// Gets the key of the linker that signs this linkage. If both proofs name a linker, it must be the same; a hidden proof names none.
    /// </summary>
    /// <param name="linkerPublicKey">The key of the linker, or the default value if the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> if the proofs name exactly one linker; otherwise, <see langword="false"/>.</returns>
    internal bool TryGetLinkerPublicKey(out SignaturePublicKey linkerPublicKey)
    {
        var p1 = this.Proof1.TryGetLinkerPublicKey(out var publicKey);
        var p2 = this.Proof2.TryGetLinkerPublicKey(out var publicKey2);
        if ((p1 && !publicKey.Validate()) || (p2 && !publicKey2.Validate()))
        {// The linker is not set.
            linkerPublicKey = default;
            return false;
        }

        if (p1)
        {
            if (p2)
            {
                if (publicKey.Equals(publicKey2))
                {
                    linkerPublicKey = publicKey;
                    return true;
                }
            }
            else
            {
                linkerPublicKey = publicKey;
                return true;
            }
        }
        else
        {
            if (p2)
            {
                linkerPublicKey = publicKey2;
                return true;
            }
        }

        linkerPublicKey = default;
        return false;
    }

    protected static bool TryCreate<TLinkage>(Func<TLinkage> constructor, ContractableEvidence evidence1, ContractableEvidence evidence2, [MaybeNullWhen(false)] out TLinkage linkage)
        where TLinkage : Linkage
    {
        linkage = default;
        if (evidence1.IsPrimary)
        {
            if (evidence2.IsPrimary)
            {
                return false;
            }
        }
        else
        {
            if (evidence2.IsPrimary)
            {
                (evidence1, evidence2) = (evidence2, evidence1);
            }
            else
            {
                return false;
            }
        }

        if (!evidence1.Contract1.Equals(evidence2.Contract1) ||
            !evidence1.Contract2.Equals(evidence2.Contract2))
        {
            return false;
        }

        if (evidence1.LinkedMicsId != evidence2.LinkedMicsId)
        {
            return false;
        }

        if (evidence1.ExpirationMics != evidence2.ExpirationMics)
        {
            return false;
        }

        if (!evidence1.ValidateAndVerify(ValidationOption.Default) ||
            !evidence2.ValidateAndVerify(ValidationOption.Default))
        {
            return false;
        }

        linkage = constructor();
        linkage.Contract1 = evidence1.Contract1;
        linkage.Contract2 = evidence1.Contract2;
        linkage.LinkedMics = evidence1.LinkedMicsId;
        linkage.ExpirationMics = evidence1.ExpirationMics;
        linkage.MergerSignature10 = evidence1.MergerSignature0;
        linkage.MergerSignature11 = evidence1.MergerSignature1;
        linkage.MergerSignature12 = evidence1.MergerSignature2;
        linkage.MergerSignature20 = evidence2.MergerSignature0;
        linkage.MergerSignature21 = evidence2.MergerSignature1;
        linkage.MergerSignature22 = evidence2.MergerSignature2;

        if (!linkage.TryGetLinkerPublicKey(out _))
        {// No linker can sign it.
            linkage = default;
            return false;
        }

        return true;
    }

    private bool Validate(ValidationOption validationOptions, out SignaturePublicKey linkerPublicKey)
    {
        if (!this.Proof1.Validate(validationOptions) || !this.Proof2.Validate(validationOptions))
        {
            linkerPublicKey = default;
            return false;
        }

        return this.TryGetLinkerPublicKey(out linkerPublicKey);
    }
}
