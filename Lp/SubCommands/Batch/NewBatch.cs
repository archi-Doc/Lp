// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;

namespace Lp.Subcommands;

public partial class Batch
{
    /// <summary>
    /// Creates a batch. An existing batch is not changed.
    /// </summary>
    [SimpleCommand("new-batch")]
    public class NewBatch : ISimpleCommand<Options>
    {
        public NewBatch(ILogger<NewBatch> logger, IUserInterfaceService userInterfaceService, VaultControl vaultControl)
        {
            this.logger = logger;
            this.userInterfaceService = userInterfaceService;
            this.vaultControl = vaultControl;
        }

        public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
        {
            var name = GetName(options.Name);
            if (this.vaultControl.Root.Contains(name))
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.CommandGroup.AlreadyExists, options.Name);
                return;
            }

            var commands = SplitCommands(options.Command);
            if (this.vaultControl.Root.TryAdd(name, commands, out _))
            {
                if (await this.vaultControl.TrySaveAsync())
                {
                    this.logger.GetWriter()?.Write(Hashed.CommandGroup.Created, options.Name);
                    ShowCommands(commands, this.userInterfaceService);
                }
            }
            else
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.CommandGroup.AlreadyExists, options.Name);
            }
        }

        private readonly ILogger logger;
        private readonly IUserInterfaceService userInterfaceService;
        private readonly VaultControl vaultControl;
    }
}
