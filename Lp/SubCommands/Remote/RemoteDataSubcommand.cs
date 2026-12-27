// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Logging;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Interfaces;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("remotedata")]
internal class RemoteDataSubcommand : ISimpleCommand<RemoteDataOptions>
{
    public RemoteDataSubcommand(IServiceProvider serviceProvider, ILogger<RemoteDataSubcommand> logger, NetTerminal netTerminal)
    {
        this.logger = logger;
        this.fileLogger = serviceProvider.GetService<FileLogOutput<NetsphereLoggerOptions>>();
        this.netTerminal = netTerminal;
    }

    public async Task Execute(RemoteDataOptions options, string[] args, CancellationToken cancellationToken)
    {
        this.logger.GetWriter()?.Write($"RemoteData");

        if (await this.netTerminal.ResolveNode(options.Node, options.RemotePrivateKey, this.logger, cancellationToken) is not { } node)
        {
            return;
        }

        if (this.fileLogger is not null)
        {// Reset
            this.fileLogger.DeleteAllLogs();
        }

        var r = await NetHelper.TryGetStreamService<IRemoteData>(this.netTerminal, node, options.RemotePrivateKey, 100_000_000);
        if (cancellationToken.IsCancellationRequested)
        {// Canceled while connecting. Do not start the upload.
            r.Connection?.Dispose();
            return;
        }

        if (r.Connection is null ||
            r.Service is null)
        {// Invalid node or key of the environment, or the connection failed.
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, options.Node);
            return;
        }

        try
        {
            this.logger.GetWriter()?.Write($"Put RemoteData.data");
            var sendStream = await r.Service.Put("RemoteData.data", 1024 * 1024);
            if (sendStream is null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, "RemoteData.data", options.Node);
                return;
            }

            await sendStream.Send(new byte[1024 * 1024], cancellationToken); // Must not exceed the length declared by Put().
            var result = await sendStream.CompleteSendAndReceive(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {// The interrupted upload is not an error.
                return;
            }

            this.LogResult(result, "RemoteData.data", sendStream.SentLength);

            if (await this.fileLogger.FlushAndGetPath(this.logger) is not { } path)
            {
                return;
            }

            using var fileStream = File.OpenRead(path);
            sendStream = await r.Service.Put("RemoteData.txt", fileStream.Length);
            if (sendStream is null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, "RemoteData.txt", options.Node);
                return;
            }

            var r3 = await NetHelper.StreamToSendStream(fileStream, sendStream, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            this.LogResult(r3, "RemoteData.txt", sendStream.SentLength);
        }
        finally
        {
            r.Connection.Dispose();
        }
    }

    private void LogResult(NetResultAndValue<NetResult> result, string name, long length)
    {// The result of the transmission, and the result of the server
        var logLevel = result.IsSuccess && result.Value == NetResult.Success ? LogLevel.Information : LogLevel.Error;
        this.logger.GetWriter(logLevel)?.Write($"Put({result}) {name} {length} bytes");
    }

    private readonly ILogger logger;
    private readonly IFileLogOutput? fileLogger;
    private readonly NetTerminal netTerminal;
}

/// <summary>
/// The options of <see cref="RemoteDataSubcommand"/>.
/// </summary>
public record RemoteDataOptions
{
    [SimpleOption("Node", Description = "Node address", IsRequired = false)]
    public string Node { get; init; } = string.Empty;

    [SimpleOption("Remoteprivatekey", Description = "Remote private key", IsRequired = false)]
    public string RemotePrivateKey { get; init; } = string.Empty;
}
