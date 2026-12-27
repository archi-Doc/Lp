// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using SimpleCommandLine;

namespace Lp.NetServices;

/// <summary>
/// Implements <see cref="IRemoteUserInterfaceSender"/>. Only the commands of <see cref="LpUnit.RemoteSubcommands"/> are available.<br/>
/// Each connection has its own instance, with its own authentication and service scope. When the connection is closed, its commands are canceled.
/// </summary>
[NetObject]
public partial class RemoteUserInterfaceSenderAgent : IRemoteUserInterfaceSender, INetObject
{
    private readonly IServiceScope serviceScope;
    private readonly IServiceProvider serviceProvider;
    private readonly LpBase lpBase;
    private readonly ILogger logger;
    private readonly ExecutionGroup commands;
    private readonly Lock lockObject = new();
    private readonly HashSet<int> canceledIds = new(); // lockObject. Commands that were canceled while they were not running: before they arrived, or after they finished.

    public bool IsAuthenticated { get; private set; }

    public RemoteUserInterfaceSenderAgent(ExecutionRoot root, /*ExecutionStack executionStack, */IServiceProvider serviceProvider, LpBase lpBase, ILogger<RemoteUserInterfaceSenderAgent> logger)
    {
        this.commands = new(root);
        this.serviceScope = serviceProvider.CreateScope();
        this.serviceProvider = this.serviceScope.ServiceProvider;
        this.lpBase = lpBase;
        this.logger = logger;
    }

    void INetObject.OnConnectionClosed()
    {
        this.commands.Dispose(); // First, because the commands use the services of the scope.
        this.serviceScope.Dispose();
    }

    async Task<NetResultAndValue<string>> IRemoteUserInterfaceSender.ConnectBidirectionally(CertificateToken<ConnectionAgreement> token)
    {
        var serverConnection = TransmissionContext.Current.ServerConnection;
        if (token is null ||
            !token.ValidateAndVerify(serverConnection) ||
            !token.PublicKey.Equals(this.lpBase.RemotePublicKey))
        {
            return new(NetResult.NotAuthenticated, string.Empty);
        }

        serverConnection.Agreement.AcceptAll(token.Target); // Customized ConnectBidirectionally()
        TransmissionContext.Current.ServerConnection.PrepareBidirectionalConnection();

        this.IsAuthenticated = true;
        this.logger.GetWriter(LogLevel.Warning)?.Write($"Connected from {serverConnection.DestinationNode}");

        return new(NetResult.Success, this.lpBase.NodeName);
    }

    async Task<NetResult> IRemoteUserInterfaceSender.Send(int id, string message)
    {
        if (!this.IsAuthenticated ||
            TransmissionContext.Current.ServerConnection.BidirectionalConnection is not { } clientConnection)
        {
            return NetResult.NotAuthenticated;
        }

        if (id == 0)
        {
            return NetResult.InvalidData;
        }

        /*var context = this.remoteStack.TryPush(id, this.remoteStack.Root, default);//
        if (context is null)
        {
            return NetResult.Refused;
        }*/

        this.logger.GetWriter(LogLevel.Warning)?.Write($"Remote >> {message}");

        var receiver = clientConnection.GetService<IRemoteUserInterfaceReceiver>();
        var simpleParser = this.CreateParser(receiver);
        var userInterfaceService = this.serviceProvider.GetRequiredService<IUserInterfaceService>(); // The scope may have been disposed when the command ends.

        ExecutionGroup group;
        using (this.lockObject.EnterScope())
        {
            if (this.canceledIds.Remove(id))
            {// The cancellation has overtaken the command.
                _ = receiver.ReturnInputControl(id);
                return NetResult.Success;
            }

            // Each command has its own group, so that finishing or canceling one command does not affect a newer one.
            group = new(this.commands);
            group.Id = id;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await simpleParser.ParseAndExecute(message, group.CancellationToken).WaitAsync(clientConnection.Agreement.TransmissionTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                this.logger.GetWriter(LogLevel.Warning)?.Write("Timeout");
                userInterfaceService.WriteLineError(Hashed.Error.CommandTimeout);
            }
            catch (OperationCanceledException) when (group.IsTerminated)
            {// Canceled by the user, or the connection was closed
            }
            catch (Exception e)
            {// Nobody awaits this task, so report the exception to the user of the command, as the local console does.
                userInterfaceService.WriteLine(e.ToString());
            }
            finally
            {
                group.Dispose();

                if (userInterfaceService is RemoteUserInterfaceService remoteUserInterfaceService)
                {// The user must not get the control before the output.
                    await remoteUserInterfaceService.Flush().ConfigureAwait(false);
                }

                // Return control of console input.
                await receiver.ReturnInputControl(id).ConfigureAwait(false);
            }
        });
        // _ = this.simpleParser.ParseAndRunAsync(message).ConfigureAwait(false);

        return NetResult.Success;
    }

    Task<NetResult> IRemoteUserInterfaceSender.Cancel(int id)
    {
        if (!this.IsAuthenticated ||
            TransmissionContext.Current.ServerConnection.BidirectionalConnection is null)
        {
            return Task.FromResult(NetResult.NotAuthenticated);
        }

        ExecutionCore? group;
        using (this.lockObject.EnterScope())
        {
            group = this.commands.FindChild(id);
            if (group is null)
            {
                this.canceledIds.Add(id);
            }
        }

        group?.RequestTermination(); // The code of the command may continue here, so not in the lock. Send() disposes the group at the end, because the command can still create a session in it.
        return Task.FromResult(NetResult.Success);
    }

    private SimpleParser CreateParser(IRemoteUserInterfaceReceiver receiver)
    {// A parser holds the state of one command line, and commands can overlap after a cancellation. So each command has its own parser.
        this.serviceProvider.GetRequiredService<UserInterfaceServiceContext>().InitializeRemote(receiver);
        return new SimpleParser(LpUnit.RemoteSubcommands, LpUnit.CreateParserOptions(this.serviceProvider));
    }
}
