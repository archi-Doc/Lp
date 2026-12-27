// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1210 // Using directives should be ordered alphabetically by namespace

global using Arc;
global using Arc.Threading;
global using Arc.Unit;
global using Lp;
using Lp.Data;
using Microsoft.Extensions.DependencyInjection;
using SimpleCommandLine;
using SimplePrompt;

namespace LpConsole;

public class Program
{
    private static LpUnit.Product? unit;

    public static async Task Main(string[] args)
    {
        AppCloseHandler.Register(() =>
        {// Console window closing or process terminated.
            if (unit?.Context.ServiceProvider.GetService<ExecutionStack>() is { } executionStack)
            {
                // executionStack.TopContext?.Signal(ExecutionSignal.Terminate);
                while (executionStack.FirstCore is { } core)
                {
                    core.Dispose();
                    Thread.Sleep(100);
                }
            }

            var result = unit?.Context.ExecutionRoot.WaitForTerminationAsync(TimeSpan.FromSeconds(2)).Result;
            if (result != true)
            {
                unit?.Context.ExecutionRoot.RequestTermination(); // Send a termination signal to the root.
                unit?.Context.ExecutionRoot.WaitForTerminationAsync(TimeSpan.FromSeconds(2)).Wait();
            }
        });

        Console.CancelKeyPress += (s, e) =>
        {// Ctrl+C pressed
            e.Cancel = true;

            if (unit?.Context.ServiceProvider.GetService<ExecutionStack>() is { } executionStack)
            {
                if (executionStack.IsEmpty)
                {
                    try
                    {
                        if (unit?.LpUnit is { } lpUnit)
                        {
                            lpUnit.TryTerminate().Wait();
                        }
                        else
                        {// Still loading (e.g., entering the vault password)
                            unit?.Context.ExecutionRoot.RequestTermination(); // Send a termination signal to the root.
                        }
                    }
                    catch
                    {
                        unit?.Context.ExecutionRoot.RequestTermination(); // Send a termination signal to the root.
                    }
                }
                else
                {
                    executionStack.LastCore?.SendSignal(ExecutionSignal.Terminate);
                }
            }

            // var keyInfo = new ConsoleKeyInfo(keyChar: '\u0003', ConsoleKey.C, false, false, true);
            // SimpleConsole.GetOrCreate().EnqueueKey(keyInfo);
        };

        var builder = new LpUnit.Builder()
            .PreConfigure(context =>
            {
            })
            .Configure(context =>
            {
                // Subcommand

                // NetService

                // ServiceFilter

                // Unit
                LpConsole.Example.ExampleUnit.Configure(context);

                // Looger resolver
                context.AddLogOutputResolver(context =>
                {
                    if (context.LogLevel == LogLevel.Debug)
                    {
                        context.SetOutput<ConsoleLogOutput>();
                        return;
                    }
                });
            });
        // .ConfigureBuilder(new LpConsole.Example.ExampleUnit.Builder()); // Alternative

        var commandLine = LpUnit.Builder.JoinArguments(args);
        SimpleCommandLine.SimpleParserHelper.AppendEnvironmentVariable(ref commandLine, "lpargs");

        unit = builder.Build(commandLine);

        using var directoryLock = LockDataDirectory(unit.Context.Options.DataDirectory);
        if (directoryLock is null)
        {
            return;
        }

        var options = unit.Context.ServiceProvider.GetRequiredService<LpOptions>();
        await unit.Run(options);
        await unit.Context.ExecutionRoot.WaitForTerminationAsync(TerminationOptions.IncludeIndependent); // Wait for the termination infinitely.
    }

    private static DataDirectoryLock? LockDataDirectory(string dataDirectory)
    {
        try
        {
            if (DataDirectoryLock.TryCreate(dataDirectory) is { } directoryLock)
            {
                return directoryLock;
            }

            Console.WriteLine("The application is already running, so it will be terminated.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {// The directory is not writable, so neither the vault nor the data could be saved.
            Console.WriteLine(e.Message);
        }

        return default;
    }
}
