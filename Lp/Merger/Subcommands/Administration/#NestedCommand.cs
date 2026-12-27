// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using Netsphere.Crypto;
using SimpleCommandLine;
using SimplePrompt;

namespace Lp.Subcommands.MergerRemote;

/// <summary>
/// The prompt of the command <c>merger-admin</c>, and the connection that its commands use.
/// </summary>
public class NestedCommand : NestedCommand<NestedCommand>
{
    public static void Configure(IUnitConfigurationContext context)
    {
        var t = typeof(NestedCommand);
        context.TryAddScoped(t);

        var group = context.GetCommandGroup(t);
        // group.AddCommand(typeof(LpNewCredentialSubcommand));
        group.AddCommand(typeof(ShowMergerKeySubcommand));
        group.AddCommand(typeof(CreateCreditSubcommand));
    }

    public NestedCommand(UnitContext context, IServiceProvider serviceProvider)
        : base(context, serviceProvider)
    {
        this.Prompt = "merger-admin > ";
    }

    public RobustConnection? RobustConnection { get; set; }

    public SeedKey? RemoteKey { get; set; }
}

/// <summary>
/// <c>merger-admin</c>: connects to the administration service of a merger, authenticates with the remote key, and opens a prompt for the commands of the administrator.
/// </summary>
[SimpleCommand("merger-admin")]
public class Command : ISimpleCommand<CommandOptions>
{
    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly NestedCommand nestedcommand;
    private readonly LpService lpService;
    private readonly RobustConnection.Factory robustConnectionFactory;

    public Command(ILogger<Command> logger, IUserInterfaceService userInterfaceService, NestedCommand nestedcommand, LpService lpService, RobustConnection.Factory robustConnectionFactory)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.nestedcommand = nestedcommand;
        this.lpService = lpService;
        this.robustConnectionFactory = robustConnectionFactory;
    }

    public async Task Execute(CommandOptions options, string[] args, CancellationToken cancellationToken)
    {
        if (!NetNode.TryParseNetNode(this.logger, options.Node, out var node))
        {
            return;
        }

        /*var code = options.Code;
        if (string.IsNullOrEmpty(code) && args.Length > 0)
        {
            code = args[0];
        }*/

        // Code
        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken);
        if (seedKey is null)
        {
            return;
        }

        this.userInterfaceService.WriteLine($"Node: {node.ToString()}");
        this.userInterfaceService.WriteLine($"Remote key: {seedKey.GetSignaturePublicKey()}");

        this.nestedcommand.RobustConnection = this.robustConnectionFactory.Create(node, async connection =>
        {// If the command is canceled while it connects, do not send a token of the remote key.
            return !cancellationToken.IsCancellationRequested && await Authenticate(connection, seedKey, this.logger, cancellationToken);
        });

        try
        {
            if (await this.nestedcommand.RobustConnection.Get(this.logger, cancellationToken) is not { } connection)
            {
                return;
            }

            this.userInterfaceService.WriteLine($"Retention: {connection.Agreement.MinimumConnectionRetentionMics.MicsToTimeSpanString()}");
            this.userInterfaceService.WriteLine($"Connection successful (merger-admin)");

            await this.nestedcommand.MainAsync(cancellationToken);
        }
        finally
        {// The connection is used only in this nested session.
            this.nestedcommand.RobustConnection?.Dispose();
        }
    }

    /// <summary>
    /// Authenticates the connection to the administration service of a merger. The reason of a failure is logged, because <see cref="RobustConnection"/> does not return it.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="seedKey">The key whose public key the merger accepts.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The token of the command. A failure after the cancellation is not logged.</param>
    /// <returns><see langword="true"/> if the authentication succeeded.</returns>
    internal static async Task<bool> Authenticate(ClientConnection connection, SeedKey seedKey, ILogger logger, CancellationToken cancellationToken)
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
            if (!cancellationToken.IsCancellationRequested)
            {// Otherwise, canceled while waiting for the response
                logger.GetWriter(LogLevel.Error)?.Write(HashedString.FromEnum(r.Result));
            }

            return false;
        }
    }
}

/// <summary>
/// The options of <c>merger-admin</c>.
/// </summary>
public record CommandOptions
{
    [SimpleOption("Node", Description = "Node information", IsRequired = true)]
    public string Node { get; init; } = string.Empty;

    [SimpleOption("Code", Description = "Remote code (secret key, vault, authority)", IsRequired = true)]
    public string Code { get; init; } = string.Empty;

    // [SimpleOption("PrivateKey", Description = "Signature private key string")]
    // public string PrivateKey { get; init; } = string.Empty;
}
