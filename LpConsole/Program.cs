// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1210 // Using directives should be ordered alphabetically by namespace

global using Arc;
global using Arc.Threading;
global using Arc.Unit;
global using Lp;
using System.Runtime.InteropServices;
using Lp.Data;
using Microsoft.Extensions.DependencyInjection;
using SimplePrompt;

namespace LpConsole;

/// <summary>
/// The console application of Lp. It locks the data directory, so that only one process uses it, and shuts down in the usual order if the window is closed or the process receives a termination signal.
/// </summary>
public class Program
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5); // Windows ends the process about 5 seconds after the window is closed.
    private static readonly ManualResetEventSlim Completed = new();
    private static LpUnit.Product? unit;

    public static async Task Main(string[] args)
    {
        AppCloseHandler.Register(() =>
        {// Console window closing or process terminated.
            // executionStack.TopContext?.Signal(ExecutionSignal.Terminate);
            TerminateAndWait();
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

        // Without a handler, these signals end the process at once ("docker stop", "systemctl stop", a closed terminal). On Windows, SIGHUP is the close of the window, which is handled above.
        using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
        using var sighup = OperatingSystem.IsWindows() ? default : PosixSignalRegistration.Create(PosixSignal.SIGHUP, OnSignal);

        try
        {
            await Run(args);
        }
        finally
        {
            Completed.Set();
        }
    }

    private static void OnSignal(PosixSignalContext context)
    {
        if (unit is not null)
        {// Shut down in the usual order. While the unit is built, there is nothing to save, and the signal ends the process.
            context.Cancel = true;
            TerminateAndWait();
        }
    }

    /// <summary>
    /// Requests the termination of the unit, and waits until <see cref="Main"/> has saved the data, but not longer than <see cref="CloseTimeout"/>.<br/>
    /// If the window is closed, the system ends the process when the calling handler returns. After a signal on Unix, the process continues until <see cref="Main"/> returns.
    /// </summary>
    private static void TerminateAndWait()
    {
        if (unit is { } product)
        {// The cores on the execution stack are children of the root, so they are canceled as well.
            product.Context.ExecutionRoot.RequestTermination(); // Send a termination signal to the root.
            Completed.Wait(CloseTimeout);
        }
    }

    private static async Task Run(string[] args)
    {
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
