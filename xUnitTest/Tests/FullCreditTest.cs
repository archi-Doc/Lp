// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="FullCredit.ContainsAsync"/>: a stored evol is found by its content, and a proof of an unknown owner is not found, whether or not there is owner data.
/// </summary>
public class FullCreditTest
{
    [Fact]
    public async Task MissingOwnerIsReportedBeforeAndAfterOwnerStorageIsSet()
    {
        var key = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new Credit(default, [key]);
        var value = new Value(key, 1, credit);
        var proof = new EvolProof(key, value, value, null);
        var fullCredit = new FullCredit(credit);
        Assert.False(await fullCredit.ContainsAsync(proof));
        fullCredit.Owners.Set(new OwnerData.GoshujinClass());
        Assert.False(await fullCredit.ContainsAsync(proof));
    }

    [Fact]
    public async Task AStoredEvolIsFoundByItsContent()
    {// The key is the owner, the merger and the linker.
        var key = SeedKey.NewSignature();
        var publicKey = key.GetSignaturePublicKey();
        var credit = new Credit(default, [publicKey]);
        var source = new Value(publicKey, 1, credit);
        var destination = new Value(publicKey, 2, credit);
        var otherSide = new TestLinkageProof(publicKey, destination);
        Assert.True(key.TrySign(otherSide, 60));

        var ownerData = new OwnerData();
        ownerData.Initialize(publicKey);
        ownerData.Linkages.Add(CreateLinkage(CreateProof(source, source)));
        ownerData.Linkages.Add(CreateLinkage(CreateProof(source, destination)));
        var owners = new OwnerData.GoshujinClass();
        Assert.NotNull(owners.Add(ownerData));
        var fullCredit = new FullCredit(credit);
        fullCredit.Owners.Set(owners);

        Assert.True(await fullCredit.ContainsAsync(CreateProof(source, destination))); // Another signature
        Assert.False(await fullCredit.ContainsAsync(CreateProof(destination, destination)));
        Assert.False(await fullCredit.ContainsAsync(CreateProof(source, new Value(publicKey, 3, credit))));
        var otherOwner = SeedKey.NewSignature().GetSignaturePublicKey();
        Assert.False(await fullCredit.ContainsAsync(new EvolProof(publicKey, new Value(otherOwner, 1, credit), destination, null)));

        EvolProof CreateProof(Value source, Value destination)
        {
            var proof = new EvolProof(publicKey, source, destination, null);
            Assert.True(key.TrySignAndValidate(proof, 60));
            return proof;
        }

        AccountableLinkage CreateLinkage(EvolProof proof)
        {
            var linkedMics = Mics.GetCorrected() + proof.DestinationValue.Point; // Unique
            var evidence1 = new ContractableEvidence(true, proof, otherSide, linkedMics, linkedMics + Mics.FromSeconds(60));
            var evidence2 = new ContractableEvidence(false, proof, otherSide, linkedMics, linkedMics + Mics.FromSeconds(60));
            Assert.True(key.TrySign(evidence1));
            Assert.True(key.TrySign(evidence2));
            Assert.True(AccountableLinkage.TryCreate(evidence1, evidence2, out var linkage));
            return linkage;
        }
    }
}
