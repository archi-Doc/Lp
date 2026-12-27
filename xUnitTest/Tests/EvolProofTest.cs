// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="EvolProof"/>: its validation, its content, and the mergers that sign its evidence.
/// </summary>
public class EvolProofTest
{
    private readonly SeedKey owner = SeedKey.NewSignature();
    private readonly SignaturePublicKey ownerKey;
    private readonly CreditIdentity identity;
    private readonly Value source;
    private readonly Value destination;

    public EvolProofTest()
    {
        this.ownerKey = this.owner.GetSignaturePublicKey();
        this.identity = new(LpConstants.LpIdentifier, this.ownerKey, [this.ownerKey]);
        this.source = new(this.ownerKey, 10, LpConstants.LpCredit);
        this.destination = new(this.ownerKey, 20, this.identity.ToCredit()!);
    }

    [Fact]
    public void TheIdentityMustBelongToTheDestinationCredit()
    {
        Assert.True(this.owner.TrySignAndValidate(new EvolProof(default, this.source, this.destination, default), 60));
        Assert.True(this.owner.TrySignAndValidate(new EvolProof(default, this.source, this.destination, this.identity), 60));
        Assert.False(this.owner.TrySignAndValidate(new EvolProof(default, this.source, this.destination, LpConstants.LpIdentity), 60)); // The identity of the source
        Assert.False(this.owner.TrySignAndValidate(new EvolProof(default, this.source, this.destination, this.identity with { SourceIdentifier = default }), 60));
    }

    [Fact]
    public void BothValuesMustBeValid()
    {
        var invalid = new Value(this.ownerKey, LpConstants.MaxPoint + 1, this.destination.Credit);
        Assert.False(this.owner.TrySignAndValidate(new EvolProof(default, invalid, this.destination, default), 60));
        Assert.False(this.owner.TrySignAndValidate(new EvolProof(default, this.source, invalid, default), 60));
    }

    [Fact]
    public void TheMergersOfTheSourceCreditSignTheEvidence()
    {
        var merger = SeedKey.NewSignature();
        var sourceCredit = new Credit(default, [merger.GetSignaturePublicKey()]);
        var proof = new EvolProof(default, new Value(this.ownerKey, 10, sourceCredit), this.destination, default);
        Assert.True(this.owner.TrySign(proof, 60));

        var now = Mics.GetCorrected();
        var evidence = new ContractableEvidence(true, proof, proof, now, now + Mics.FromSeconds(60));
        Assert.False(this.owner.TrySign(evidence)); // The merger of the destination credit
        Assert.True(merger.TrySign(evidence));
        Assert.True(evidence.ValidateAndVerify());
    }

    [Fact]
    public void TheContentIsTheSourceAndTheDestination()
    {
        var proof = new EvolProof(default, this.source, this.destination, default);
        var same = new EvolProof(this.ownerKey, this.source, this.destination, this.identity);
        Assert.True(this.owner.TrySign(same, 60));
        Assert.True(proof.ContentEquals(same));

        Assert.False(proof.ContentEquals(null));
        Assert.False(proof.ContentEquals(new EvolProof(default, this.source, this.source, default)));
        Assert.False(proof.ContentEquals(new EvolProof(default, this.destination, this.destination, default)));
    }
}
