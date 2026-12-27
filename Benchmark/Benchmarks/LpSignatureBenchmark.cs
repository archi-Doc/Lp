// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using BenchmarkDotNet.Attributes;
using Lp;
using Lp.T3cs;
using Netsphere;
using Netsphere.Crypto;
using LpCredit = Lp.T3cs.Credit;

namespace Benchmark;

/// <summary>
/// Signs and verifies the objects that the mergers and the linkers exchange.
/// </summary>
[MemoryDiagnoser]
public class LpSignatureBenchmark
{
    private const int ValiditySeconds = 3600 * 24; // Longer than the benchmark.

    private SeedKey merger = default!;
    private LinkProof proof = default!;
    private ContractableEvidence evidence = default!;
    private LinkLinkage linkage = default!;

    [GlobalSetup]
    public void Setup()
    {
        this.merger = SeedKey.NewSignature();
        var linker = SeedKey.NewSignature();
        var linkerKey = linker.GetSignaturePublicKey();
        var ownerKey = SeedKey.NewSignature().GetSignaturePublicKey();
        var credit = new LpCredit(default, [this.merger.GetSignaturePublicKey()]);

        this.proof = new LinkProof(linkerKey, new Value(ownerKey, 1, credit));
        var proof2 = new LinkProof(linkerKey, new Value(ownerKey, 2, credit));
        ThrowIfFalse(this.merger.TrySign(this.proof, ValiditySeconds) && this.merger.TrySign(proof2, ValiditySeconds));

        var now = Mics.GetCorrected();
        var expiration = now + Mics.FromSeconds(ValiditySeconds);
        this.evidence = new ContractableEvidence(true, this.proof, proof2, now, expiration);
        var evidence2 = new ContractableEvidence(false, this.proof, proof2, now, expiration);
        ThrowIfFalse(this.merger.TrySign(this.evidence) && this.merger.TrySign(evidence2));

        Mics.UpdateFastCorrected(); // The validation uses the cached time, which only a running unit updates.
        ThrowIfFalse(LinkLinkage.TryCreate(this.evidence, evidence2, out var linkage) && linker.TrySign(linkage));
        this.linkage = linkage!;

        // A refused object would be measured without its signatures.
        ThrowIfFalse(this.SignProof() && this.VerifyProof() && this.VerifyEvidence() && this.VerifyLinkage());
    }

    [Benchmark]
    public bool SignProof()
        => this.merger.TrySign(new LinkProof(this.proof.LinkerPublicKey, this.proof.Value), ValiditySeconds);

    [Benchmark]
    public bool VerifyProof() => this.proof.ValidateAndVerify();

    [Benchmark]
    public bool VerifyEvidence() => this.evidence.ValidateAndVerify();

    [Benchmark]
    public bool VerifyLinkage() => this.linkage.ValidateAndVerify();

    private static void ThrowIfFalse(bool result)
    {
        if (!result)
        {
            throw new InvalidOperationException();
        }
    }
}
