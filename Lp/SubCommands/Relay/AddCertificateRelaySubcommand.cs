// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;
using Netsphere.Relay;
using SimpleCommandLine;

namespace Lp.Subcommands.Relay;

/// <summary>
/// Adds a relay to the outgoing circuit of this node, or to the incoming circuit with the option <c>Incoming</c>.<br/>
/// The relay node accepts only the key that belongs to its <see cref="Lp.Data.LpOptions.CertificateRelayPublicKey"/>.
/// </summary>
[SimpleCommand("add-certificate-relay")]
public class AddCertificateRelaySubcommand : ISimpleCommand<AddCertificateRelayOptions>
{
    public AddCertificateRelaySubcommand(ILogger<AddCertificateRelaySubcommand> logger, IUserInterfaceService userInterfaceService, NetTerminal netTerminal, LpService lpService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.netTerminal = netTerminal;
        this.lpService = lpService;
    }

    public async Task Execute(AddCertificateRelayOptions options, string[] args, CancellationToken cancellationToken)
    {
        RelayCircuit relayCircuit = options.Incoming switch
        {
            true => this.netTerminal.IncomingCircuit,
            false => this.netTerminal.OutgoingCircuit,
        };

        this.userInterfaceService.WriteLine($"Add {relayCircuit.KindText} relay");

        // Code
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken);
        if (seedKey is null)
        {
            return;
        }

        if (!NetNode.TryParseNetNode(this.logger, options.RelayNode, out var netNode))
        {
            return;
        }

        if (options.Incoming)
        {
            relayCircuit.AllowOpenSesami = true;
            relayCircuit.AllowUnknownIncoming = true;
        }

        var canAdd = relayCircuit.CanAddRelay(0, default);
        if (canAdd != RelayResult.Success)
        {// The circuit is full. Otherwise, the relay node would assign an exchange that remains until it expires.
            this.userInterfaceService.WriteLine($"AddRelay: {canAdd.ToString()}");
            return;
        }

        using (var relayConnection = await this.netTerminal.ConnectForRelay(netNode, options.Incoming, relayCircuit.NumberOfRelays))
        {
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while connecting
                return;
            }

            if (relayConnection is null)
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, netNode.ToString());
                return;
            }

            var block = relayCircuit.NewAssignRelayBlock();
            var token = new CertificateToken<AssignRelayBlock>(block);
            relayConnection.SignWithSalt(token, seedKey);
            var r = await relayConnection.SendAndReceive<CertificateToken<AssignRelayBlock>, AssignRelayResponse>(token, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (r.IsFailure || r.Value is null)
            {
                this.userInterfaceService.WriteLine(r.Result.ToString());
                return;
            }
            else if (r.Value.Result != RelayResult.Success)
            {// r.Result is Success here, so show the relay result.
                this.userInterfaceService.WriteLine(r.Value.Result.ToString());
                return;
            }

            var result = await relayCircuit.AddRelay(block, r.Value, relayConnection);
            this.userInterfaceService.WriteLine($"AddRelay: {result.ToString()}");
            if (result != RelayResult.Success)
            {
                return;
            }

            this.userInterfaceService.WriteLine(relayCircuit.NumberOfRelays.ToString());

            var outerAddress = new NetAddress(r.Value.OuterRelayId, netNode.Address);
            this.userInterfaceService.WriteLine($"Outer address: {outerAddress.ToString()}");

            /*var outerEndpoint = new NetEndpoint(r.Value.RelayId, clientConnection.DestinationEndpoint.EndPoint);
            var packet = RelayOperatioPacket.SetOuterEndPoint(outerEndpoint);
            var result2 = await this.netTerminal.PacketTerminal.SendAndReceive<RelayOperatioPacket, RelayOperatioResponse>(NetAddress.Relay, packet, -1);
            this.userInterfaceService.WriteLine($"CreateOuterEndPoint: {result2.Result.ToString()}");
            this.userInterfaceService.WriteLine($"OuterEndPoint: {outerEndpoint.ToString()}");*/
        }
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly NetTerminal netTerminal;
    private readonly LpService lpService;
}

/// <summary>
/// The options of <see cref="AddCertificateRelaySubcommand"/>.
/// </summary>
public record AddCertificateRelayOptions
{
    [SimpleOption("Code", IsRequired = true, Description = "Code")]
    public string Code { get; init; } = string.Empty;

    [SimpleOption("RelayNode", IsRequired = true, Description = "Relay node")]
    public string RelayNode { get; init; } = string.Empty;

    [SimpleOption("Incoming", IsRequired = false, Description = "")]
    public bool Incoming { get; init; } = false;
}
