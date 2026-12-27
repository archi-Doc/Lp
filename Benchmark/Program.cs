// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

/*  BenchmarkDotNet, small template code
 *  PM> Install-Package BenchmarkDotNet
 */

using System.Reflection;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

#pragma warning disable SA1401 // Fields should be pvriate

namespace Benchmark;

/// <summary>
/// Runs the benchmarks that the command line selects, or asks which ones to run if there are no arguments.
/// </summary>
public class Program
{
    public static void Main(string[] args)
    {
        // var summary = BenchmarkRunner.Run<TestBenchmark>();
        var switcher = new BenchmarkSwitcher(new[]
        {
            typeof(LpAllocationBenchmark),
            typeof(LpSignatureBenchmark),
            typeof(SignaturePublicKeyBenchmark),
            typeof(EmbryoBenchmark),
            typeof(ServiceIdBenchmark),
            typeof(KeyBenchmark),
            typeof(ResendListBenchmark),
            typeof(NetSenderBenchmark),
            typeof(PacketBenchmark),
            typeof(AddressBenchmark),
            typeof(ChecksumBenchmark),
            typeof(CreditBenchmark),
            typeof(DoubleDecimalBenchmark),
            typeof(MicsBenchmark),
            typeof(PacketPoolBenchmark),
            typeof(AesBenchmark),
            typeof(IdentifierBenchmark),
            typeof(TemplateBenchmark),
        });
        switcher.Run(args);
    }

    public static void DebugRun<T>()
        where T : new()
    { // Run a benchmark in debug mode.
        var t = new T();
        var type = typeof(T);
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
        var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var x in fields)
        { // Set Fields.
            var attr = (ParamsAttribute[])x.GetCustomAttributes(typeof(ParamsAttribute), false);
            if (attr != null && attr.Length > 0)
            {
                if (attr[0].Values.Length > 0)
                {
                    x.SetValue(t, attr[0].Values[0]);
                }
            }
        }

        foreach (var x in properties)
        { // Set Properties.
            var attr = (ParamsAttribute[])x.GetCustomAttributes(typeof(ParamsAttribute), false);
            if (attr != null && attr.Length > 0)
            {
                if (attr[0].Values.Length > 0)
                {
                    x.SetValue(t, attr[0].Values[0]);
                }
            }
        }

        foreach (var x in methods.Where(i => i.GetCustomAttributes(typeof(GlobalSetupAttribute), false).Length > 0))
        { // [GlobalSetupAttribute]
            x.Invoke(t, null);
        }

        foreach (var x in methods.Where(i => i.GetCustomAttributes(typeof(BenchmarkAttribute), false).Length > 0))
        { // [BenchmarkAttribute]
            x.Invoke(t, null);
        }

        foreach (var x in methods.Where(i => i.GetCustomAttributes(typeof(GlobalCleanupAttribute), false).Length > 0))
        { // [GlobalCleanupAttribute]
            x.Invoke(t, null);
        }

        // obsolete code:
        // methods.Where(i => i.CustomAttributes.Select(j => j.AttributeType).Contains(typeof(GlobalSetupAttribute)))
        // bool IsNullableType(Type type) => type.IsGenericType && type.GetGenericTypeDefinition().Equals(typeof(Nullable<>));
        /* var targetType = IsNullableType(x.FieldType) ? Nullable.GetUnderlyingType(x.FieldType) : x.FieldType;
                    if (targetType != null)
                    {
                        var value = Convert.ChangeType(attr[0].Values[0], targetType);
                        x.SetValue(t, value);
                    }*/
    }
}

/// <summary>
/// The configuration of most benchmarks: a medium job, the measurement of allocations, and a report in the Markdown of GitHub.
/// </summary>
public class BenchmarkConfig : BenchmarkDotNet.Configs.ManualConfig
{
    public BenchmarkConfig()
    {
        this.AddExporter(BenchmarkDotNet.Exporters.MarkdownExporter.GitHub);
        this.AddDiagnoser(BenchmarkDotNet.Diagnosers.MemoryDiagnoser.Default);

        // this.AddJob(Job.ShortRun.With(BenchmarkDotNet.Environments.Platform.X64).WithWarmupCount(1).WithIterationCount(1));
        // this.AddJob(BenchmarkDotNet.Jobs.Job.MediumRun.WithGcForce(true).WithId("GcForce medium"));
        // this.AddJob(BenchmarkDotNet.Jobs.Job.ShortRun);
        this.AddJob(BenchmarkDotNet.Jobs.Job.MediumRun);
        // this.AddJob(BenchmarkDotNet.Jobs.Job.LongRun);
    }
}
