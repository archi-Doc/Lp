// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using Lp;
using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;
using Tinyhand;
using LpCredit = Lp.T3cs.Credit;

namespace Benchmark;

/// <summary>
/// Measures the time and the allocations of small operations of Lp, such as parsing, formatting and listing names.
/// </summary>
[MemoryDiagnoser]
public class LpAllocationBenchmark
{
    private readonly ushort[] indices = Enumerable.Range(0, 23).Select(x => (ushort)x).ToArray();
    private string phrase = string.Empty;
    private Authority authority = default!;
    private LpCredit credit = default!;
    private SignaturePublicKey[] mergers = [];
    private PeerProof proof = default!;
    private PeerProof proofCopy = default!;
    private Vault vault = default!;
    private Value value = default!;
    private string valueText = string.Empty;
    private string lines = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        this.phrase = Seedphrase.Create(this.indices);
        this.authority = new Authority(new byte[32], AuthorityLifecycle.Application, 0);
        this.credit = new LpCredit(default, [this.authority.GetSignaturePublicKey()]);
        _ = this.authority.GetSeedKey(this.credit);

        this.mergers = [SeedKey.NewSignature().GetSignaturePublicKey(), SeedKey.NewSignature().GetSignaturePublicKey()];

        var seedKey = SeedKey.NewSignature();
        this.proof = new PeerProof(seedKey.GetSignaturePublicKey());
        seedKey.TrySign(this.proof, 60);
        this.proofCopy = TinyhandSerializer.Deserialize<PeerProof>(TinyhandSerializer.Serialize(this.proof))!;

        this.vault = new Vault(default!);
        for (var i = 0; i < 16; i++)
        {
            this.vault.AddByteArray($"Authority/name{i}", [1]);
        }

        this.value = new Value(this.mergers[0], 1, this.credit);
        this.valueText = this.value.ToString();
        if (!this.ParseValue())
        {// A refused text would be measured only up to the error.
            throw new InvalidOperationException();
        }

        this.lines = string.Join('\n', Enumerable.Repeat("NodeName:Server, Alternative:False, Test:False", 10));
    }

    [Benchmark]
    public byte[]? ParseSeedphrase() => Seedphrase.TryGetSeed(this.phrase);

    [Benchmark]
    public string CreateSeedphrase() => Seedphrase.Create(this.indices);

    [Benchmark]
    public SeedKey GetCachedAuthorityKey() => this.authority.GetSeedKey(this.credit);

    [Benchmark]
    public string CleanupUnchangedInput() => "ordinary clean input".CleanupInput();

    [Benchmark]
    public string CleanupControlCharacters() => "  a\tb\rc\nd  ".CleanupInput();

    [Benchmark]
    public bool CompareProofSignatures() => this.proof.Equals(this.proofCopy);

    [Benchmark]
    public string FormatMergers() => this.mergers.ToMergerString(default);

    [Benchmark]
    public string[] ListVaultNames() => this.vault.GetNames();

    [Benchmark]
    public string[] ListVaultNamesByPrefix() => this.vault.GetNames("Authority/");

    [Benchmark]
    public string FormatValue() => this.value.ToString();

    [Benchmark]
    public bool ParseValue() => Value.TryParse(this.valueText, out _, out _);

    [Benchmark]
    public int AppendPrefixToLines()
    {// The remote console does this for each text it receives.
        var r = StringHelper.AppendPrefix("[Remote] ", this.lines);
        ArrayPool<char>.Shared.Return(r.Rent);
        return r.Length;
    }
}
