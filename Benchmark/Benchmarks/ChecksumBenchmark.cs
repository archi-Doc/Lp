// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Arc.Crypto;
using Benchmark.Design;
using BenchmarkDotNet.Attributes;
using Tinyhand;
using Tinyhand.IO;

namespace Benchmark;

/// <summary>
/// A value with three ways to calculate its checksum: from the serialized form, directly from the memory, and from a copy of the fields.
/// </summary>
[TinyhandObject]
public readonly partial struct ChecksumStruct
{
    public ChecksumStruct(ulong a, ulong b, ulong c, ulong d)
    {
        this.A = a;
        this.B = b;
        this.C = c;
        this.D = d;
    }

    [Key(0)]
    public readonly ulong A;

    [Key(1)]
    public readonly ulong B;

    [Key(2)]
    public readonly ulong C;

    [Key(3)]
    public readonly ulong D;

    public ulong GetChecksum()
    {
        var writer = default(TinyhandWriter);
        try
        {
            TinyhandSerializer.SerializeObject(ref writer, this);
            writer.FlushAndGetReadOnlySpan(out var span, out _);
            return Arc.Crypto.FarmHash.Hash64(span);
        }
        finally
        {
            writer.Dispose();
        }
    }

    public unsafe ulong GetChecksum2()
    {
        return Arc.Crypto.FarmHash.Hash64(new ReadOnlySpan<byte>(Unsafe.AsPointer(ref Unsafe.AsRef(in this)), sizeof(ChecksumStruct)));
    }

    public unsafe ulong GetChecksum3()
    {
        Span<byte> buffer = stackalloc byte[32];
        var span = buffer;
        BitConverter.TryWriteBytes(span, this.A);
        span = span.Slice(8);
        BitConverter.TryWriteBytes(span, this.B);
        span = span.Slice(8);
        BitConverter.TryWriteBytes(span, this.C);
        span = span.Slice(8);
        BitConverter.TryWriteBytes(span, this.D);

        return Arc.Crypto.FarmHash.Hash64(buffer);
    }
}

/// <summary>
/// Compares the three ways in which <see cref="ChecksumStruct"/> calculates its checksum.
/// </summary>
[Config(typeof(BenchmarkConfig))]
public class ChecksumBenchmark
{
    public ChecksumStruct TestStruct { get; set; }

    public ChecksumBenchmark()
    {
        this.TestStruct = new(1, 2222, 3333333, 4444444444);
    }

    [GlobalSetup]
    public void Setup()
    {
    }

    [GlobalCleanup]
    public void Cleanup()
    {
    }

    [Benchmark]
    public ulong Checksum()
        => this.TestStruct.GetChecksum();

    [Benchmark]
    public ulong Checksum2()
        => this.TestStruct.GetChecksum2();

    [Benchmark]
    public ulong Checksum3()
        => this.TestStruct.GetChecksum3();
}
