// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Benchmark;

/// <summary>
/// A template for a new benchmark. A copy of it has to be added to the list in <see cref="Program.Main(string[])"/>.
/// </summary>
[Config(typeof(BenchmarkConfig))]
public class TemplateBenchmark
{
    [Params(10)]
    public int Length { get; set; }

    public TemplateBenchmark()
    {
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
    public byte[] Test1()
    {
        return new byte[this.Length];
    }
}
