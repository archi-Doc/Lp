// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp;
using Tinyhand;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="T3csResultAndValue{TValue}"/>: the result and the value are serialized together.
/// </summary>
public class T3csResultAndValueTest
{
    [Fact]
    public void TheResultAndTheValueAreSentTogether()
    {
        var success = Send(new T3csResultAndValue<string>("a"));
        Assert.True(success.IsSuccess);
        Assert.False(success.IsFailure);
        Assert.Equal("a", success.Value);

        var failure = Send(new T3csResultAndValue<string>(T3csResult.NotAuthenticated));
        Assert.True(failure.IsFailure);
        Assert.False(failure.IsSuccess);
        Assert.Equal(T3csResult.NotAuthenticated, failure.Result);
        Assert.Null(failure.Value);

        var failureWithValue = Send(new T3csResultAndValue<int>(T3csResult.InvalidData, 1)); // For example, the position of the invalid data
        Assert.Equal((T3csResult.InvalidData, 1), (failureWithValue.Result, failureWithValue.Value));

        // A caller of a service that returns only a result reads the value.
        Assert.Equal(T3csResult.NotAuthenticated, Send(new T3csResultAndValue<T3csResult>(T3csResult.NotAuthenticated)).Value);

        static T3csResultAndValue<T> Send<T>(T3csResultAndValue<T> value)
            => TinyhandSerializer.Deserialize<T3csResultAndValue<T>>(TinyhandSerializer.Serialize(value));
    }
}
