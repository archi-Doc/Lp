// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

public partial class Batch
{
    /// <summary>
    /// Enters the command lines of a batch into the console, as if the user had typed them. They are executed after this command has ended.
    /// </summary>
    [SimpleCommand("execute-batch")]
    public class ExecuteBatch : ISimpleCommand<ExecuteOptions>
    {
        private readonly IUserInterfaceService userInterfaceService;
        private readonly LpUnit lpUnit;
        private readonly VaultControl vaultControl;
        private readonly ILogger logger;

        public ExecuteBatch(ILogger<ExecuteBatch> logger, IUserInterfaceService userInterfaceService, LpUnit lpUnit, VaultControl vaultControl)
        {
            this.userInterfaceService = userInterfaceService;
            this.lpUnit = lpUnit;
            this.vaultControl = vaultControl;
            this.logger = logger;
        }

        public async Task Execute(ExecuteOptions options, string[] args, CancellationToken cancellationToken)
        {
            var name = GetName(options.Name);
            if (!this.vaultControl.Root.TryGet<string[]>(name, out var commands, out _))
            {
                this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.CommandGroup.NotFound, options.Name);
                return;
            }

            foreach (var x in commands)
            {
                if (!string.IsNullOrEmpty(x))
                {
                    this.userInterfaceService.WriteLine(x);
                }
            }

            foreach (var x in commands)
            {
                if (!string.IsNullOrEmpty(x))
                {
                    this.userInterfaceService.EnqueueLine(x);
                }
            }

            // this.userInterfaceService.WriteLine($">> {x}");
            // this.lpUnit.Subcommand(x);
        }
    }
}
