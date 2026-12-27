// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="MergerConfiguration.MaxCredits"/>: a missing or invalid limit becomes the default, and a single merger has one credit.
/// </summary>
public class MergerConfigurationTest
{
    [Fact]
    public void ANewConfigurationHasTheDefaultLimit()
    {
        Assert.Equal(MergerConfiguration.DefaultMaxCredit, new MergerConfiguration().MaxCredits);
        Assert.Equal(MergerConfiguration.DefaultMaxCredit, TinyhandSerializer.ReconstructObject<MergerConfiguration>().MaxCredits);
        Assert.Contains($"MaxCredits={MergerConfiguration.DefaultMaxCredit}", TinyhandSerializer.SerializeToString(new MergerConfiguration())); // The user can see and change it.
    }

    [Theory]
    [InlineData("Name=\"a\"", MergerConfiguration.DefaultMaxCredit)]
    [InlineData("MaxCredits=0", MergerConfiguration.DefaultMaxCredit)] // Earlier versions wrote 0.
    [InlineData("MaxCredits=-1", MergerConfiguration.DefaultMaxCredit)]
    [InlineData("MaxCredits=5", 5)]
    [InlineData("MergerType=\"Single\"", 1)]
    public void TheLimitIsReadFromTheFile(string text, int maxCredits)
        => Assert.Equal(maxCredits, TinyhandSerializer.DeserializeFromString<MergerConfiguration>(text)!.MaxCredits);
}
