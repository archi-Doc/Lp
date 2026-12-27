// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Microsoft.Extensions.DependencyInjection;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// The base class of a console that a command opens inside the console, for example <c>merger-client</c>.<br/>
/// Its commands are those of the command group of <typeparamref name="TCommand"/>, to which the derived class adds them while the unit is configured.
/// </summary>
/// <typeparam name="TCommand">The derived class.</typeparam>
public class NestedCommand<TCommand>
    where TCommand : NestedCommand<TCommand>
{
    private readonly IServiceProvider serviceProvider;
    private readonly ExecutionStack executionStack;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly Type[] commandTypes;

    public SimpleParserOptions SimpleParserOptions { get; }

    public SimpleParser SimpleParser { get; }

    public string Prompt { get; protected set; } = "> ";

    public NestedCommand(UnitContext context, IServiceProvider serviceProvider)
    {
        this.serviceProvider = serviceProvider;
        this.executionStack = this.serviceProvider.GetRequiredService<ExecutionStack>();

        this.commandTypes = context.GetCommandTypes(typeof(TCommand));
        this.SimpleParserOptions = LpUnit.CreateParserOptions(this.serviceProvider);

        // this.serviceProvider.GetRequiredService<UserInterfaceServiceContext>().InitializeLocal();
        this.SimpleParser = new SimpleParser(this.commandTypes, this.SimpleParserOptions);
        this.userInterfaceService = this.serviceProvider.GetRequiredService<IUserInterfaceService>();
    }

    /// <summary>
    /// Reads and executes command lines until the user enters <c>exit</c>, the input ends or is canceled, or a command throws an exception.
    /// </summary>
    /// <param name="cancellationToken">The token that the calling command received. It must belong to an <see cref="ExecutionGroup"/>; otherwise, the method returns immediately.</param>
    /// <returns>A task that is completed when the console is closed.</returns>
    public async Task MainAsync(CancellationToken cancellationToken)
    {
        var parent = cancellationToken.AsExecution<ExecutionGroup>();
        if (parent is null)
        {
            return;
        }

        using (var executionContext = this.executionStack.PushNew(parent, (x, signal) =>
        {
            if (signal == ExecutionSignal.Terminate)
            {
                x.RequestTermination();
            }
        }))
        {
            while (executionContext.CanContinue)
            {
                var result = await this.userInterfaceService.ReadLine(false, this.Prompt, executionContext.Token).ConfigureAwait(false);
                if (!result.IsSuccess)
                {// Canceled, Terminated, Timeout
                    break;
                }

                if (string.Equals(result.Text, "exit", StringComparison.OrdinalIgnoreCase))
                {// Exit
                    break;
                }

                // NestedCommand
                try
                {
                    if (this.SimpleParser.Parse(result.Text))
                    {
                        var canceled = false;
                        using (var executionContext2 = this.executionStack.PushNew(executionContext, (x, signal) =>
                        {
                            if (signal == ExecutionSignal.Cancel)
                            {
                                canceled = true;
                                x.RequestTermination();
                                this.userInterfaceService.WriteLineError(Hashed.Dialog.Canceled);
                            }
                        }))
                        {
                            try
                            {
                                await this.SimpleParser.Execute(executionContext2.Token);
                            }
                            catch (OperationCanceledException) when (executionContext2.IsTerminated)
                            {// Canceled by the user, or terminated
                            }

                            if (executionContext2.IsTerminated && !canceled)
                            {// The session is being terminated. A command is terminated before its session, so CanContinue may still be true.
                                break;
                            }
                        }
                    }
                    else
                    {
                        if (this.SimpleParser.HelpCommandName != string.Empty)
                        {
                            this.SimpleParser.ShowHelp();
                        }
                        else
                        {
                            this.userInterfaceService.WriteLine("Invalid subcommand.");
                        }
                    }

                    continue;
                }
                catch (Exception e)
                {
                    this.userInterfaceService.WriteLine(e.ToString());
                    break;
                }
            }
        }

        this.userInterfaceService.WriteLineError(Hashed.Dialog.Exit);
        await Task.Delay(LpParameters.ExitDelayMilliseconds, CancellationToken.None); // Also after a cancellation
    }
}
