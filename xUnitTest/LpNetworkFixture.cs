// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Net;
using Arc.Threading;
using Arc.Unit;
using Lp;
using Lp.Data;
using Lp.Net;
using Lp.NetServices;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Xunit;

namespace xUnitTest.Lp;

/// <summary>
/// Starts the network of the unit, and a second node (<see cref="Client"/>) which connects to it through the loopback address.<br/>
/// The operating system assigns both ports, so several test processes can run at the same time. The machines do not run.<br/>
/// The unit offers the basal service, the remote benchmark and the remote console. A test enables the other services that it needs with <c>NetUnit.Services</c>.
/// </summary>
public sealed class LpNetworkFixture : LpFixture
{
    #region FieldAndProperty

    /// <summary>
    /// Gets the key that is allowed to use the remote console of the unit.
    /// </summary>
    public SeedKey RemoteSeedKey { get; }

    public UnitContext ClientContext { get; }

    public NetTerminal Client => this.ClientContext.ServiceProvider.GetRequiredService<NetTerminal>();

    /// <summary>
    /// Gets the address and the public key of the unit.
    /// </summary>
    public NetNode ServerNode { get; private set; } = new();

    /// <summary>
    /// Gets the addresses (IPv4 and IPv6) and the public key of the client.
    /// </summary>
    public NetNode ClientNode { get; private set; } = new();

    /// <summary>
    /// Gets the user interface of the client, which records the output of the remote console and answers its prompts.
    /// </summary>
    internal ScriptedUserInterfaceService ClientUserInterface { get; } = new();

    /// <summary>
    /// Gets the time to wait for the client to terminate. <see cref="DisposeAsync"/> throws an exception if the client needs more.
    /// </summary>
    internal TimeSpan ClientTerminationTimeout { get; init; } = TimeSpan.FromSeconds(10);

    private readonly NetUnit.Product clientProduct;

    #endregion

    public LpNetworkFixture()
        : this(SeedKey.NewSignature())
    {
    }

    private LpNetworkFixture(SeedKey remoteSeedKey)
        : base(new() { NodeName = "Server", RemotePublicKey = remoteSeedKey.GetSignaturePublicKey().ToString(), })
    {
        this.RemoteSeedKey = remoteSeedKey;
        this.clientProduct = new NetUnit.Builder().Configure(context =>
        {
            context.ClearLogOutputResolvers();
            context.AddSingleton<ExecutionStack>();
            context.AddSingleton<LpSettings>();
            context.AddSingleton<LpBase>(); // For IBasalService
            context.AddSingleton<Credentials>();
            context.Services.AddSingleton<IUserInterfaceService>(this.ClientUserInterface);
        }).Build();
        this.ClientContext = this.clientProduct.Context;
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        var netUnit = this.ServiceProvider.GetRequiredService<LpUnit>().NetUnit;
        netUnit.Services.EnableNetService<IBasalService>();
        netUnit.Services.EnableNetService<IRemoteBenchHost>();
        await this.Context.SendPrepareAsync();
        await this.Context.SendStartAsync();
        this.ServerNode = new(new NetAddress(IPAddress.Loopback, (ushort)netUnit.NetTerminal.Port), netUnit.NetTerminal.NodePublicKey);

        this.ClientContext.ServiceProvider.GetRequiredService<NetUnit>().Services.EnableNetService<IBasalService>();
        await this.clientProduct.Run(new() { NodeName = "Client", EnableServer = true, }, false);
        this.ClientNode = new(new NetAddress(IPAddress.Loopback, IPAddress.IPv6Loopback, (ushort)this.Client.Port), this.Client.NodePublicKey);
    }

    /// <summary>
    /// Creates a connection from the client to the unit.
    /// </summary>
    /// <param name="authenticationDelegate">The authentication, or <see langword="null"/> if it is not required.</param>
    /// <returns>The connection, which is established when it is used.</returns>
    public RobustConnection CreateRobustConnection(RobustConnection.AuthenticationDelegate? authenticationDelegate)
        => new RobustConnection.Factory(this.Client).Create(this.ServerNode, authenticationDelegate);

    public override async ValueTask DisposeAsync()
    {
        try
        {
            var root = this.ClientContext.ExecutionRoot;
            await Terminate(root, this.ClientTerminationTimeout, async () =>
            {
                await this.clientProduct.Terminate();
                root.RequestTermination(TerminationOptions.IncludeIndependent);
            });
        }
        finally
        {// Terminate the server and delete its data even if the client fails.
            await base.DisposeAsync();
        }
    }
}
