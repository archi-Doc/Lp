// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

public partial class Batch
{
    /// <summary>
    /// Removes a batch without a confirmation.
    /// </summary>
    [SimpleCommand("remove-batch")]
    public class RemoveBatch : ISimpleCommand<ExecuteOptions>
    {
        public RemoveBatch(ILogger<RemoveBatch> logger, VaultControl vaultControl)
        {
            this.vaultControl = vaultControl;
            this.logger = logger;
        }

        public async Task Execute(ExecuteOptions options, string[] args, CancellationToken cancellationToken)
        {
            var name = GetName(options.Name);
            if (this.vaultControl.Root.Remove(name))
            {
                if (await this.vaultControl.TrySaveAsync())
                {
                    this.logger.GetWriter()?.Write(Hashed.CommandGroup.Removed, options.Name);
                }
            }
            else
            {
                this.logger.GetWriter(LogLevel.Warning)?.Write(Hashed.CommandGroup.NotFound, options.Name);
            }
        }

        private readonly ILogger logger;
        private readonly VaultControl vaultControl;
    }
}
