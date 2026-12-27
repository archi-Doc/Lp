// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Data;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="VisceralClass"/>: public members are read and written by their name or short name.
/// </summary>
public class VisceralClassTest
{
    [Fact]
    public void FieldsPropertiesAndAliasesCanBeReadAndWritten()
    {
        var target = new Target();
        var operation = VisceralClass.TryGet(target)!;
        Assert.True(operation.TrySet("Field", 42));
        Assert.True(operation.TryGet<int>("Field", out var field));
        Assert.Equal(42, field);
        Assert.Equal(42, target.Field);
        Assert.True(operation.TrySet("p", "changed"));
        Assert.True(operation.TryGet<string>("p", out var property));
        Assert.Equal("changed", property);
        Assert.False(operation.TrySet("ReadOnly", 2));
        Assert.False(operation.TrySet("missing", 2));
        Assert.False(operation.TrySet("Field", "wrong type"));
        Assert.False(operation.TryGet<int>("p", out _));
        Assert.False(operation.TryGet<int>("missing", out _));
        Assert.Contains("Field", operation.GetNames());
        Assert.Contains("p", operation.GetNames());
    }

    [Fact]
    public void AMemberThatThrowsIsAFailure()
    {
        var operation = VisceralClass.TryGet(new ThrowingTarget())!;
        Assert.False(operation.TryGet<int>("Throwing", out _));
        Assert.False(operation.TrySet("Throwing", 1));
        Assert.False(operation.TryGet<int>("WriteOnly", out _));
    }

    [Fact]
    public void AStructureKeepsTheWrittenValues()
    {
        var operation = VisceralClass.TryGet(new TargetStruct() { Field = 1, })!;
        foreach (var x in new[] { "Field", "Property", })
        {
            Assert.True(operation.TrySet(x, 5));
            Assert.True(operation.TryGet<int>(x, out var value));
            Assert.Equal(5, value);
        }
    }

    private struct TargetStruct
    {
#pragma warning disable SA1401 // Fields should be private
        public int Field;
#pragma warning restore SA1401 // Fields should be private

        public int Property { get; set; }
    }

    private sealed class ThrowingTarget
    {
        public int Throwing
        {
            get => throw new InvalidOperationException();
            set => throw new InvalidOperationException();
        }

        public int WriteOnly
        {
            set
            {
            }
        }
    }

    private sealed class Target
    {
#pragma warning disable SA1401 // Fields should be private
        public int Field = 0;
#pragma warning restore SA1401 // Fields should be private

        [ShortName("p")]
        public string Property { get; set; } = string.Empty;

        public int ReadOnly => 1;
    }
}
