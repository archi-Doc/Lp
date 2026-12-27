// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimplePrompt;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="ReadLineOptions.YesNo"/>, which <see cref="global::Lp.Services.ConsoleUserInterfaceService"/> uses for its yes/no prompts: only yes or no is accepted.
/// </summary>
public class ConsoleUserInterfaceServiceTest
{
    [Theory]
    [InlineData("y", true)]
    [InlineData(" y", true)]
    [InlineData("YES", true)]
    [InlineData("n", true)]
    [InlineData("No", true)]
    [InlineData("", false)]
    [InlineData("x", false)]
    [InlineData("ye", false)]
    [InlineData("not", false)]
    public void TheConsoleAcceptsOnlyYesOrNo(string text, bool accepted)
    {// ReadYesNo relies on this. The console itself cannot be tested, because the process has only one, and it ends with the first unit.
        Assert.NotNull(ReadLineOptions.YesNo.SubmitHook);
        Assert.Equal(accepted ? text : null, ReadLineOptions.YesNo.SubmitHook(text));
    }
}
