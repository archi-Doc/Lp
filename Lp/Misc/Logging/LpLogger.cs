// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Microsoft.Extensions.DependencyInjection;

namespace Lp.Logging;

/// <summary>
/// Contains the builder that defines where Lp writes its logs.
/// </summary>
public class LpLogger
{
    /// <summary>
    /// Registers the log filters, and the rules that select the output of a log.<br/>
    /// Debug logs are discarded, information of <see cref="CrystalControl"/> goes only to the log file, and all other logs go to the console and the log file.<br/>
    /// Low-level network logs go to the network log file, but Netsphere writes them only if it is built with <c>LogLowLevelNet</c>.
    /// </summary>
    public class Builder : UnitBuilder
    {
        private static bool IsSubclassOfRawGeneric(Type? generic, Type? toCheck)
        {
            while (toCheck != null && toCheck != typeof(object))
            {
                var cur = toCheck.IsGenericType ? toCheck.GetGenericTypeDefinition() : toCheck;
                if (generic == cur)
                {
                    return true;
                }

                toCheck = toCheck.BaseType;
            }

            return false;
        }

        public Builder()
            : base()
        {
            this.Configure(context =>
            {
                // Filters
                context.AddSingleton<MachineLogFilter>();
                context.AddSingleton<TemporaryMemoryLogFilter>();

                // Resolver
                context.ClearLogOutputResolvers();
                context.AddLogOutputResolver(NetUnit.LowLevelLoggerResolver<FileLogOutput<NetsphereLoggerOptions>>);
                context.AddLogOutputResolver(context =>
                {
                    if (context.LogSourceType == typeof(MemoryLogOutput))
                    {// TemporaryMemoryLogFilter requests the writers of this source.
                        context.SetOutput<MemoryLogOutput>();
                        return;
                    }

                    if (context.LogLevel == LogLevel.Debug)
                    {// Debug -> no output
                        // context.SetOutput<FileLogOutput<NetsphereLoggerOptions>>();
                        return;
                    }
                    else if (context.LogLevel == LogLevel.Information)
                    {
                        if (context.LogSourceType == typeof(CrystalControl))
                        {
                            context.SetOutput<FileLogOutput<FileLogOutputOptions>>();
                            return;
                        }
                    }

                    /*if (IsSubclassOfRawGeneric(typeof(BigMachines.Machine<>), context.LogSourceType))
                    {// Machines
                        context.SetOutput<BackgroundAndFileLogger>();
                        context.SetFilter<MachineLogFilter>();
                        return;
                    }*/

                    /*if (context.LogSourceType == typeof(ClientTerminal))
                    {// ClientTerminal
                        if (context.TryGetOptions<LpOptions>(out var options) &&
                        options.NetsphereOptions.EnableLogger)
                        {
                            context.SetOutput<StreamLogger<ClientTerminalLoggerOptions>>();
                        }

                        return;
                    }
                    else if (context.LogSourceType == typeof(ServerTerminal))
                    {// ServerTerminal
                        if (context.TryGetOptions<LpOptions>(out var options) &&
                        options.NetsphereOptions.EnableLogger)
                        {
                            context.SetOutput<StreamLogger<ServerTerminalLoggerOptions>>();
                        }

                        return;
                    }
                    else if (context.LogSourceType == typeof(NetSocketObsolete))
                    {
                        context.SetOutput<EmptyLogOutput>();
                        return;
                    }*/

                    context.SetOutput<ConsoleAndFileLogOutput>();
                });
            });
        }
    }
}
