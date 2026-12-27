// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Diagnostics;
using Netsphere.Packet;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// Pings a node, and shows the response and the round-trip time.
/// </summary>
[SimpleCommand("ping")]
public class PingSubcommand : ISimpleCommand<PingOptions>
{
    public PingSubcommand(ILogger<PingSubcommand> logger, LpUnit lpUnit)
    {
        this.LpUnit = lpUnit;
        this.logger = logger;
    }

    public async Task Execute(PingOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!NetAddress.TryParse(this.logger, options.Node, out var address))
        {
            return;
        }

        for (var n = 0; n < options.Count; n++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            await this.Ping(address, options, cancellationToken);

            if (n < options.Count - 1 &&
                !await Task.TryDelay(TimeSpan.FromSeconds(options.Interval), cancellationToken))
            {
                break;
            }
        }
    }

    public async Task Ping(NetAddress address, PingOptions options, CancellationToken cancellationToken = default)
    {
        this.logger.GetWriter()?.Write($"Ping: {address.ToString()}");

        var packetTerminal = this.LpUnit.NetUnit.NetTerminal.PacketTerminal;

        var sw = Stopwatch.StartNew();
        var p = new PingPacket("test56789");
        var result = await packetTerminal.SendAndReceive<PingPacket, PingPacketResponse>(address, p, 0, cancellationToken, EndpointResolution.NetAddress);

        sw.Stop();
        if (result.Value is not null)
        {
            this.logger.GetWriter()?.Write($"Received: {result.ToString().CleanupInput()} - {sw.ElapsedMilliseconds} ms"); // The response contains the name of the other node.
            this.logger.GetWriter()?.Write(result.Value.ToString().CleanupInput());

            if (result.Value.SourceEndpoint.EndPoint is { } endpoint)
            {
                this.LpUnit.NetUnit.NetStats.ReportEndpoint(endpoint);
            }
        }
        else if (!cancellationToken.IsCancellationRequested)
        {
            this.logger.GetWriter(LogLevel.Error)?.Write($"{result}");
        }
    }

    public LpUnit LpUnit { get; set; }

    private ILogger logger;
}

/// <summary>
/// The options of <see cref="PingSubcommand"/>.
/// </summary>
public record PingOptions
{
    [SimpleOption("Node", Description = "Node address", IsRequired = true)]
    public string Node { get; init; } = string.Empty;

    [SimpleOption("Count", Description = "Count")]
    public int Count { get; init; } = 1;

    [SimpleOption("Interval", Description = "Interval (seconds)")]
    public int Interval { get; init; } = 2;

    public override string ToString() => $"{this.Node}";
}
