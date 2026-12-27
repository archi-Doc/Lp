// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

public partial class Batch
{
    /// <summary>
    /// Replaces the command lines of a batch, or creates the batch if it does not exist.
    /// </summary>
    [SimpleCommand("change-batch")]
    public class ChangeBatch : ISimpleCommand<Options>
    {
        private readonly ILogger logger;
        private readonly IUserInterfaceService userInterfaceService;
        private readonly VaultControl vaultControl;

        public ChangeBatch(ILogger<ChangeBatch> logger, IUserInterfaceService userInterfaceService, VaultControl vaultControl)
        {
            this.logger = logger;
            this.userInterfaceService = userInterfaceService;
            this.vaultControl = vaultControl;
        }

        public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
        {
            var name = GetName(options.Name);
            /*if (!this.vaultControl.Root.Contains(name))
            {
                this.logger.GetWriter()?.Write(Hashed.Custom.NotFound, options.Name);
                return;
            }*/

            var commands = SplitCommands(options.Command);
            this.vaultControl.Root.Add(name, commands);
            if (await this.vaultControl.TrySaveAsync())
            {
                this.logger.GetWriter()?.Write(Hashed.CommandGroup.Set, options.Name);
                ShowCommands(commands, this.userInterfaceService);
            }
        }
    }
}
