// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Machines;

/// <summary>
/// Writes a log every two seconds, to test the log outputs. Lp does not start it.
/// </summary>
[MachineObject(UseServiceProvider = true)]
// [TinyhandObject(UseServiceProvider = true)]
public partial class LogTesterMachine : Machine
{
    public LogTesterMachine(ILogger<LogTesterMachine> logger)
    {
        this.logger = logger;
        this.DefaultInterval = TimeSpan.FromSeconds(2);
    }

    public int Count { get; set; }

    [StateMethod(0)]
    protected StateResult Initial(StateParameter parameter)
    {
        this.logger.GetWriter(LogLevel.Information)?.Write($"Log test: {this.Count++}");
        // this.logger.GetWriter()?.Write($"{DateTime.Now.ToString()}, {Mics.ToDateTime(Mics.GetFixedUtcNow()).ToString()}");

        return StateResult.Continue;
    }

    private ILogger<LogTesterMachine> logger;
}
