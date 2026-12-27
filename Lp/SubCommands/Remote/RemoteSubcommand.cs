// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.NetServices;
using Lp.Services;
using Microsoft.Extensions.DependencyInjection;
using Netsphere.Crypto;
using SimpleCommandLine;
using SimplePrompt;

namespace Lp.Subcommands;

/// <summary>
/// Opens a console of another node, in which the user can execute the commands of <see cref="LpUnit.RemoteSubcommands"/> on that node.<br/>
/// The node accepts only the key that belongs to its <see cref="LpBase.RemotePublicKey"/>.
/// </summary>
[SimpleCommand("remote")]
public class RemoteSubcommand : ISimpleCommand<RemoteSubcommand.Options>
{
    /// <summary>
    /// The options of <see cref="RemoteSubcommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Node", Description = "Node information", IsRequired = true)]
        public string Node { get; init; } = string.Empty;

        [SimpleOption("Code", Description = "Remote code (secret key, vault, authority)", IsRequired = true)]
        public string Code { get; init; } = string.Empty;
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;
    private readonly NetTerminal netTerminal;
    // private readonly RobustConnection.Factory robustConnectionFactory;
    // private readonly SimpleConsole simpleConsole;
    private readonly ExecutionStack executionStack;

    public RemoteSubcommand(ILogger<RemoteSubcommand> logger, IUserInterfaceService userInterfaceService, LpService lpService, NetTerminal netTerminal, ExecutionStack executionStack)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;
        this.netTerminal = netTerminal;
        // this.robustConnectionFactory = robustConnectionFactory;
        this.executionStack = executionStack;
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        var parent = cancellationToken.AsExecution<ExecutionGroup>();
        if (parent is null)
        {
            return;
        }

        if (!NetNode.TryParseNetNode(this.logger, options.Node, out var node))
        {
            return;
        }

        // Code
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken);
        if (seedKey is null)
        {
            return;
        }

        this.userInterfaceService.WriteLine($"Node: {node.ToString()}");
        this.userInterfaceService.WriteLine($"Remote key: {seedKey.GetSignaturePublicKey()}");

        /*var robustConnection = this.robustConnectionFactory.Create(
            node,
            new(
                async connection =>
                {
                    var token = AuthenticationToken.CreateAndSign(seedKey, connection);
                    var r = await connection.GetService<IMergerAdministration>().Authenticate(token);
                    if (r.IsSuccess)
                    {
                        connection.Agreement.AcceptAll(r.Value);
                        return true;
                    }
                    else
                    {
                        return false;
                    }
                }));

        if (await robustConnection.Get() is not { } connection)
        {
            this.logger.GetWriter()?.Write(Hashed.Error.Connect, node.ToString());
            return;
        }*/

        using (var connection = await this.netTerminal.Connect(node, Connection.ConnectMode.NoReuse).ConfigureAwait(false))
        {
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while connecting. Do not send a token of the remote key.
                return;
            }

            if (connection is null)
            {// Failed to connect
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, node.ToString());
                return;
            }

            var senderService = connection.GetService<IRemoteUserInterfaceSender>();
            var agreement = new ConnectionAgreement();
            agreement.MinimumConnectionRetentionMics = Mics.FromMinutes(1);
            agreement.TransmissionTimeout = TimeSpan.FromMinutes(1);
            var token = CertificateToken<ConnectionAgreement>.CreateAndSign(agreement, seedKey, connection);

            // // Customized ConnectBidirectionally()
            var serverConnection = connection.PrepareBidirectionalConnection();
            var resultAndValue = await senderService.ConnectBidirectionally(token);
            if (cancellationToken.IsCancellationRequested)
            {// Canceled while waiting for the response
                return;
            }

            if (resultAndValue.IsSuccessAndValid)
            {
                connection.Agreement.EnableBidirectionalConnection = true;
                connection.Agreement.AcceptAll(token.Target);
            }
            else
            {
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Connect, node.ToString());
                this.userInterfaceService.WriteLine(HashedString.FromEnum(resultAndValue.Result));
                return;
            }

            this.logger.GetWriter()?.Write(Hashed.Success.Connect, node.ToString());
            var nodeName = resultAndValue.Value.CleanupInput(); // The server is not trusted, and control characters could change the console.
            if (nodeName.Length > Alias.MaxAliasLength)
            {
                nodeName = nodeName.Substring(0, Alias.MaxAliasLength);
            }

            var context = serverConnection.GetContext();
            context.EnableNetService<IRemoteUserInterfaceReceiver>();
            if (context.GetOrCreateNetService<IRemoteUserInterfaceReceiver>() is not { } receiver)
            {
                return;
            }

            receiver.UserInterfaceService = this.userInterfaceService;
            receiver.OutputPrefix = $"[{nodeName}] ";
            receiver.InputPrefix = $"{nodeName} >> ";

            using (var executionGroup = this.executionStack.PushNew(parent, (x, signal) =>
            {
                if (signal == ExecutionSignal.Terminate)
                {
                    x.RequestTermination();
                }
            }))
            {
                while (executionGroup.CanContinue)
                {
                    var result = await this.userInterfaceService.ReadLine(false, receiver.InputPrefix, executionGroup.CancellationToken).ConfigureAwait(false);
                    // var result = await this.simpleConsole.ReadLineAsync(readineOptions, scope.CancellationToken).ConfigureAwait(false);
                    if (!result.IsSuccess)
                    {
                        break;
                    }

                    if (string.Equals(result.Text, "exit", StringComparison.OrdinalIgnoreCase))
                    {// Exit
                        return;
                    }

                    this.logger.GetWriter()?.Write(result.Text);
                    var canceled = false;
                    using (var executionGroup2 = this.executionStack.PushNew(executionGroup, (x, signal) =>
                    {
                        if (signal == ExecutionSignal.Cancel)
                        {
                            canceled = true;
                            senderService.Cancel(x.Id);
                            x.RequestTermination(); // Perform cancellation in advance in case the network is disconnected.
                            this.userInterfaceService.WriteLineError(Hashed.Dialog.Canceled);
                        }
                    }))
                    using (var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(executionGroup2.CancellationToken, connection.CancellationToken))
                    {// Neither the answer to Send() nor the return of the control is certain, so stop waiting if the user cancels the command or the connection is closed.
                        receiver.Id = executionGroup2.Id;

                        try
                        {
                            var netResult = await senderService.Send(executionGroup2.Id, result.Text).WaitAsync(linkedSource.Token).ConfigureAwait(false);
                            if (netResult != NetResult.Success)
                            {
                                this.userInterfaceService.WriteLineError(HashedString.FromEnum(netResult));
                                break;
                            }

                            await executionGroup2.CompletionTask.WaitAsync(linkedSource.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (!executionGroup2.IsTerminated)
                        {// The connection was closed.
                            this.userInterfaceService.WriteLineError(HashedString.FromEnum(NetResult.Closed));
                            break;
                        }
                        catch (OperationCanceledException)
                        {
                        }
                        finally
                        {
                            // executionGroup2.RequestTermination();
                        }

                        if (executionGroup2.IsTerminated && !canceled)
                        {// The session is being terminated. A command is terminated before its session, so CanContinue may still be true.
                            break;
                        }
                    }
                }
            }

            this.userInterfaceService.WriteLineError(Hashed.Dialog.Exit);
            await Task.Delay(LpParameters.ExitDelayMilliseconds, CancellationToken.None); // Also after a cancellation
        }
    }
}
