// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using Tinyhand.IO;
using ValueLink.Integrality;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="MergerProof"/>: who can enable or disable a merger, and which proof replaces a stored one.
/// </summary>
public class MergerProofTest
{
    [Fact]
    public void AMergerCanOnlyDisableItself()
    {
        var merger = SeedKey.NewSignature();
        var proof = new MergerProof(merger.GetSignaturePublicKey());
        Assert.False(SeedKey.NewSignature().TrySign(proof, 60));
        Assert.True(merger.TrySignAndValidate(proof, 60));

        // A merger can sign another content, but it is not accepted.
        typeof(MergerProof).GetProperty(nameof(MergerProof.Validity))!.SetValue(proof, true);
        Assert.True(merger.TrySign(proof, 60));
        Assert.False(proof.ValidateAndVerify());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLpKeyEnablesOrDisablesAMerger(bool validity)
    {
        var merger = SeedKey.NewSignature();
        var proof = new MergerProof(merger.GetSignaturePublicKey(), validity);
        Assert.False(merger.TrySign(proof, 60));

        var publicKey = LpConstants.LpPublicKey;
        Assert.True(proof.PrepareForSigning(ref publicKey, 60)); // The secret key is not available.
        Assert.Equal(publicKey, proof.GetSignatureKey());
        Assert.True(proof.Validate(default));
        Assert.Equal(validity, proof.Validity);
    }

    [Fact]
    public void TheSignatureCoversTheValidity()
    {
        var merger = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.Equal(GetSignedData(new MergerProof(merger, true)), GetSignedData(new MergerProof(merger, true)));
        Assert.NotEqual(GetSignedData(new MergerProof(merger, true)), GetSignedData(new MergerProof(merger, false))); // The secret key of the LpKey is not available.
    }

    [Fact]
    public void OnlyANewerProofReplacesAStoredProof()
    {
        var goshujin = new MergerProof.GoshujinClass();
        CredentialProofTest.CheckReplacement(MergerProof.Integrality.Default, goshujin, goshujin.GetArray, publicKey => new MergerProof(publicKey));
    }

    internal static byte[] GetSignedData(Proof proof)
    {// As in SeedKeyExtensions.TrySign()
        var writer = TinyhandWriter.CreateFromBytePool();
        writer.Level = TinyhandWriter.DefaultSignatureLevel;
        try
        {
            TinyhandSerializer.SerializeObject<Proof>(ref writer, proof, TinyhandSerializerOptions.Signature);
            return writer.FlushAndGetArray();
        }
        finally
        {
            writer.Dispose();
        }
    }
}
