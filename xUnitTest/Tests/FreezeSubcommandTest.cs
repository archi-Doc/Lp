// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Subcommands;
using Xunit;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="FreezeSubcommand"/>: a long duration can be canceled, and one that is too long is rejected.
/// </summary>
public class FreezeSubcommandTest
{
    private readonly ScriptedUserInterfaceService ui = new();

    [Fact]
    public async Task ADurationThatIsTooLongIsRejected()
    {// The number of milliseconds overflowed an int, so the command completed at once.
        var command = new FreezeSubcommand(this.ui);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => command.Execute(new(), ["4294968"], TestContext.Current.CancellationToken));
        Assert.DoesNotContain("Freeze completed", this.ui.Lines);
    }

    [Fact]
    public async Task ALongDurationCanBeCanceled()
    {
        using var source = new CancellationTokenSource();
        var task = new FreezeSubcommand(this.ui).Execute(new(), ["3000000"], source.Token);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }
}
