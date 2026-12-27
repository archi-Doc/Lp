// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Tinyhand.IO;

namespace Lp.T3cs;

/// <summary>
/// A proof with the signatures of all mergers of its credit.<br/>
/// The mergers sign in their order (<see cref="SeedKeyExtensions"/>), because each signature also covers the preceding ones.
/// </summary>
[TinyhandUnion(0, typeof(CredentialEvidence))]
[TinyhandObject(ReservedKeyCount = Evidence.ReservedKeyCount)]
public abstract partial class Evidence
{
    /// <summary>
    /// The number of reserved keys.
    /// </summary>
    public const int ReservedKeyCount = 4;

    #region FieldAndProperty

    public abstract Proof BaseProof { get; } // Owned by derived classes

    [Key(0, Level = TinyhandWriter.DefaultSignatureLevel + 1)]
    public byte[]? MergerSignature0 { get; protected set; }

    [Key(1, Level = TinyhandWriter.DefaultSignatureLevel + 2)]
    public byte[]? MergerSignature1 { get; protected set; }

    [Key(2, Level = TinyhandWriter.DefaultSignatureLevel + 3)]
    public byte[]? MergerSignature2 { get; protected set; }

    #endregion

    public virtual bool Validate(ValidationOption validationOptions)
        => this.BaseProof?.Validate(validationOptions) == true; // A received evidence can lack its proof.

    /// <summary>
    /// Validates the proof, and verifies its signature and the signatures of the mergers.
    /// </summary>
    /// <param name="validationOptions">The options for the validation of the proof.</param>
    /// <param name="mergerIndex">The number of merger signatures to verify, starting with the first merger. The default value covers all mergers of the credit.</param>
    /// <returns><c>true</c> if everything is valid; <c>false</c> if not, or if the proof has no valid credit.</returns>
    public virtual bool ValidateAndVerify(ValidationOption validationOptions = default, int mergerIndex = LpConstants.MaxMergers)
        => this.ValidateAndVerifyExceptProof(validationOptions, mergerIndex) &&
        this.BaseProof.ValidateAndVerify(validationOptions);

    /// <summary>
    /// Validates the proof, and verifies the signatures of the mergers, but not the signature of the proof.
    /// </summary>
    /// <param name="validationOptions">The options for the validation of the proof.</param>
    /// <param name="mergerIndex">The number of merger signatures to verify, starting with the first merger. The default value covers all mergers of the credit.</param>
    /// <returns><c>true</c> if everything is valid; <c>false</c> if not, or if the proof has no valid credit.</returns>
    public bool ValidateAndVerifyExceptProof(ValidationOption validationOptions, int mergerIndex = LpConstants.MaxMergers)
    {
        if (mergerIndex < 0)
        {
            return false;
        }

        if (!this.Validate(validationOptions))
        {
            return false;
        }

        if (!this.BaseProof.TryGetCredit(out var credit) ||
            !credit.Validate())
        {// A credit without valid mergers would pass without any merger signature.
            return false;
        }

        mergerIndex = Math.Min(mergerIndex, credit.MergerCount);
        if (mergerIndex > 0 && !Verify(0, this.MergerSignature0))
        {
            return false;
        }

        if (mergerIndex > 1 && !Verify(1, this.MergerSignature1))
        {
            return false;
        }

        if (mergerIndex > 2 && !Verify(2, this.MergerSignature2))
        {
            return false;
        }

        return true;

        bool Verify(int mergerIndex, byte[]? signature)
        {
            if (signature is null)
            {
                return false;
            }

            var writer = TinyhandWriter.CreateFromBytePool();
            writer.Level = TinyhandWriter.DefaultSignatureLevel + mergerIndex;
            try
            {
                ((ITinyhandSerializable)this).Serialize(ref writer, TinyhandSerializerOptions.Signature);
                writer.FlushAndGetReadOnlySpan(out var span, out _);
                return credit.Mergers[mergerIndex].Verify(span, signature);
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
    }

    public byte[]? GetSignature(int index)
        => index switch
        {
            0 => this.MergerSignature0,
            1 => this.MergerSignature1,
            2 => this.MergerSignature2,
            _ => null,
        };

    public override string ToString() => this.ToString(default);

    public string ToString(IConversionOptions? conversionOptions)
    {
        if (this.BaseProof?.TryGetCredit(out var credit) == true)
        {
            return $"{{{this.BaseProof.ToString(conversionOptions)}}}{credit.Mergers.ToMergerString(conversionOptions)}";
        }
        else
        {
            return $"{{ {this.BaseProof?.ToString(conversionOptions)} }}"; // A received evidence can lack its proof.
        }
    }

    internal bool SetSignInternal(int mergerIndex, byte[] signature)
    {
        switch (mergerIndex)
        {
            case 0:
                this.MergerSignature0 = signature;
                return true;

            case 1:
                this.MergerSignature1 = signature;
                return true;

            case 2:
                this.MergerSignature2 = signature;
                return true;

            default:
                return false;
        }
    }
}
