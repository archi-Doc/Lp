// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics;
using Lp.Data;
using Lp.Logging;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Interfaces;

namespace Lp.NetServices;

/// <summary>
/// Keeps the runners that are registered at this node, starts them for the command <c>remotebench</c>, and combines their results.<br/>
/// A run removes the registrations, so each runner has to register again for the next run. The class is thread-safe.
/// </summary>
public class RemoteBenchControl
{
    /// <summary>
    /// Gets or sets the interval of the check whether every runner has reported its record.
    /// </summary>
    internal TimeSpan CheckInterval { get; set; } = TimeSpan.FromSeconds(1);

    public RemoteBenchControl(IServiceProvider serviceProvider, ILogger<RemoteBenchControl> logger, NetTerminal netTerminal)
    {
        this.logger = logger;
        this.netTerminal = netTerminal;
        this.fileLogger = serviceProvider.GetService<FileLogOutput<NetsphereLoggerOptions>>();
    }

    private readonly ILogger logger;
    private readonly NetTerminal netTerminal;
    private readonly IFileLogOutput? fileLogger;
    private readonly SingleTask singleTask = new();

    private readonly object syncObject = new();
    private HashSet<ClientConnection> connections = new();
    private Dictionary<ClientConnection, RemoteBenchRecord?> records = new();

    public void Register(ClientConnection clientConnection)
    {
        bool result;
        lock (this.syncObject)
        {
            this.connections.RemoveWhere(static x => x.IsClosedOrDisposed);
            result = this.connections.Add(clientConnection);
        }

        this.logger.GetWriter()?.Write($"Registered({result}): {clientConnection.ToString()}");
    }

    /// <summary>
    /// Starts the registered runners and aggregates their records.<br/>
    /// If the node or the key of the options is invalid, an error is logged and the runners remain registered.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task that aggregates the records, or <see langword="null"/> if the aggregation is already running.</returns>
    public Task? Start(Subcommands.RemoteBenchOptions options, CancellationToken cancellationToken)
    {
        return this.singleTask.TryRun(async () =>
        {// A rejected call must not change the current run, so everything is done here.
            if (await this.netTerminal.ResolveNode(options.Node, options.RemotePrivateKey, this.logger, cancellationToken) is not { } node)
            {// The runners get the options too, so check them before the start.
                return;
            }

            ClientConnection[] array;
            lock (this.syncObject)
            {
                this.records.Clear();
                array = this.connections.ToArray();
                this.connections.Clear();
                foreach (var x in array)
                {
                    this.records[x] = default;
                }
            }

            for (var i = 0; i < array.Length; i++)
            {
                _ = Process(i, array[i]);
            }

            async Task Process(int index, ClientConnection clientConnection)
            {
                var service = clientConnection.GetService<IRemoteBenchRunner>();
                var remoteNode = index == 0 ? null : node;
                var remotePrivateKey = index == 0 ? null : options.RemotePrivateKey;
                var result = await service.Start(options.Total, options.Concurrent, remoteNode, remotePrivateKey);
                if (result == NetResult.Success)
                {
                    this.logger.GetWriter()?.Write($"Start: {clientConnection}");
                }
                else
                {
                    lock (this.syncObject)
                    {// Do not wait for a record that will never be reported.
                        this.records.Remove(clientConnection);
                    }

                    this.logger.GetWriter()?.Write($"Unregistered: {clientConnection}");
                }
            }

            if (this.fileLogger is not null)
            {// Reset
                this.fileLogger.DeleteAllLogs();
            }

            var sw = Stopwatch.StartNew();
            while (await Task.TryDelay(this.CheckInterval, cancellationToken))
            {
                lock (this.syncObject)
                {
                    if (this.records.Values.Any(x => x is null))
                    {// Incomplete
                        if (sw.Elapsed < TimeSpan.FromMinutes(1))
                        {
                            continue;
                        }
                    }

                    var count = 0;
                    long successCount = 0;
                    long failureCount = 0;
                    long elapsedMilliseconds = 0;
                    long countPerSecond = 0;
                    long averageLatency = 0;
                    foreach (var x in this.records)
                    {
                        if (x.Value is not null)
                        {
                            count++;
                            successCount += x.Value.SuccessCount;
                            failureCount += x.Value.FailureCount;
                            elapsedMilliseconds += x.Value.ElapsedMilliseconds;
                            countPerSecond += x.Value.CountPerSecond;
                            averageLatency += x.Value.AverageLatency;
                        }
                    }

                    if (count == 0)
                    {
                        this.logger.GetWriter()?.Write($"No record");
                    }
                    else
                    {
                        elapsedMilliseconds /= count;
                        averageLatency /= count;

                        this.logger.GetWriter()?.Write($"{count} Records:");
                        this.logger.GetWriter()?.Write($"Total: Success/Failure {successCount}/{failureCount}, {elapsedMilliseconds} ms, {countPerSecond} c/s, latency {averageLatency} ms");
                    }

                    break;
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {// The command was canceled (it waits for this task).
                return;
            }

            // Send
            if (string.IsNullOrEmpty(node) ||
                await this.fileLogger.FlushAndGetPath(this.logger) is null)
            {// The upload was not requested, or there is nothing to send.
                return;
            }

            var result = await RemoteDataHelper.SendLog(this.netTerminal, this.fileLogger, node, options.RemotePrivateKey, "RemoteBench.Server.txt");
            if (result != NetResult.Success)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, "RemoteBench.Server.txt", HashedString.FromEnum(result));
            }
        });
    }

    public void Report(ClientConnection clientConnection, RemoteBenchRecord record)
    {
        lock (this.syncObject)
        {
            if (this.records.ContainsKey(clientConnection))
            {// Otherwise, the record belongs to a previous run that was canceled.
                this.records[clientConnection] = record;
            }
        }
    }
}
