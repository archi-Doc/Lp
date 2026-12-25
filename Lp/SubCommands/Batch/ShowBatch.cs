// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

public partial class Batch
{
    [SimpleCommand("show-batch")]
    public class ShowBatch : ISimpleCommand<ExecuteOptions>
    {
        public ShowBatch(ILogger<ShowBatch> logger, VaultControl vaultControl)
        {
            this.logger = logger;
            this.vaultControl = vaultControl;
        }

        public async Task Execute(ExecuteOptions options, string[] args, CancellationToken cancellationToken)
        {
            var name = GetName(options.Name);
            if (!this.vaultControl.Root.TryGet<string[]>(name, out var commands, out _))
            {
                this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.CommandGroup.NotFound, options.Name);
                return;
            }

            ShowCommands(commands, this.logger);
        }

        private readonly ILogger logger;
        private readonly VaultControl vaultControl;
    }
}
