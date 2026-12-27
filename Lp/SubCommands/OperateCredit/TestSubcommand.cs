// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using SimpleCommandLine;

namespace Lp.Subcommands.OperateCredit;

/// <summary>
/// Tests the output to the log and, three seconds later, to the user interface in the nested console of <see cref="OperateCreditCommand"/>.
/// </summary>
[SimpleCommand("test")]
public class TestSubcommand : ISimpleCommand
{
    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;

    public TestSubcommand(ILogger<TestSubcommand> logger, IUserInterfaceService userInterfaceService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
    }

    public async Task Execute(string[] args, CancellationToken cancellationToken)
    {
        try
        {
            this.logger.GetWriter()?.Write($"Log");
            await Task.Delay(3000, cancellationToken);
            this.userInterfaceService.WriteLine("UI");
        }
        catch (OperationCanceledException)
        {
        }
    }
}
