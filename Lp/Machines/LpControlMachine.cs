// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Data;
using SimplePrompt;

namespace Lp.Machines;

/// <summary>
/// Updates the state of the merger, the relay merger and the linker every second, and terminates the application when <see cref="LpOptions.Lifespan"/> has elapsed.
/// </summary>
[MachineObject(UseServiceProvider = true)]
public partial class LpControlMachine : Machine
{
    private const int IntervalInSeconds = 1;
    private const int DisplayIntervalInSeconds = 10;

    #region FieldAndProperty

    private readonly ILogger logger;
    private readonly LpUnit lpUnit;
    private readonly LpOptions options;
    private long lifespan;

    #endregion

    public LpControlMachine(ILogger<LpControlMachine> logger, LpUnit lpUnit, LpOptions options)
    {
        this.logger = logger;
        this.lpUnit = lpUnit;
        this.options = options;
        this.DefaultInterval = TimeSpan.FromSeconds(IntervalInSeconds);

        this.lifespan = -1;
        if (this.options.Lifespan > 0)
        {
            this.lifespan = this.options.Lifespan;
        }
    }

    [StateMethod(0)]
    protected async Task<StateResult> Update(StateParameter parameter)
    {
        var result = this.ProcessLifespan();
        if (result != StateResult.Continue)
        {
            return result;
        }

        await this.lpUnit.Merger.UpdateState();
        await this.lpUnit.RelayMerger.UpdateState();
        await this.lpUnit.Linker.UpdateState();

        return StateResult.Continue;
    }

    private StateResult ProcessLifespan()
    {
        if (this.lifespan >= 0)
        {
            this.lifespan -= IntervalInSeconds;
            if (this.lifespan <= 0)
            {
                this.logger.GetWriter(LogLevel.Warning)?.Write($"Lp is terminating because the specified time has elapsed.");
                _ = this.lpUnit.TryTerminate(true);
                return StateResult.Terminate;
            }
            else if (this.lifespan % DisplayIntervalInSeconds == 0)
            {
                this.logger.GetWriter(LogLevel.Information)?.Write($"Lp will terminate in {this.lifespan} seconds.");
            }
        }

        return StateResult.Continue;
    }
}
