// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using SimpleCommandLine;
using SimplePrompt;

namespace Lp.Subcommands.MergerClient;

/// <summary>
/// The prompt of the command <c>merger-client</c>, and the connection and the authority that its commands use.
/// </summary>
public class NestedCommand
    : NestedCommand<NestedCommand>
{
    public static void Configure(IUnitConfigurationContext context)
    {
        var t = typeof(NestedCommand);
        context.TryAddScoped(t);

        var group = context.GetCommandGroup(t);
        group.AddCommand(typeof(InfoCommand));
        group.AddCommand(typeof(CreateCreditCommand));
    }

    public NestedCommand(UnitContext context, IServiceProvider serviceProvider)
        : base(context, serviceProvider)
    {
        this.Prompt = "merger-client > ";
    }

    public RobustConnection? RobustConnection { get; set; }

    public Authority? Authority { get; set; }
}

/// <summary>
/// <c>merger-client</c>: opens a prompt for the commands of a merger client. The connection is authenticated with the key of the authority when it is first used.
/// </summary>
[SimpleCommand("merger-client")]
public class Command : ISimpleCommand<Command.Options>
{
    /// <summary>
    /// The options of <c>merger-client</c>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Node", Description = "Node information", IsRequired = true)]
        public string Node { get; init; } = string.Empty;

        [SimpleOption("Authority", Description = "Authority name", IsRequired = true)]
        public string Authority { get; init; } = string.Empty;

        public override string ToString() => $"{this.Node}";
    }

    public Command(ILogger<Command> logger, IUserInterfaceService userInterfaceService, AuthorityControl authorityControl, NestedCommand nestedcommand, RobustConnection.Factory robustConnectionFactory)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.authorityControl = authorityControl;
        this.nestedcommand = nestedcommand;
        this.robustConnectionFactory = robustConnectionFactory;
    }

    public async Task Execute(Command.Options options, string[] args, CancellationToken cancellationToken)
    {
        NetNode? node = Alternative.NetNode;
        if (!string.IsNullOrEmpty(options.Node))
        {
            if (!NetNode.TryParseNetNode(this.logger, options.Node, out var n))
            {
                return;
            }

            node = n;
        }

        this.nestedcommand.Authority = await this.authorityControl.GetAuthority(options.Authority, null, cancellationToken);
        if (this.nestedcommand.Authority is null)
        {
            this.authorityControl.LogFailure(this.logger, options.Authority);
            return;
        }

        this.nestedcommand.RobustConnection = this.robustConnectionFactory.Create(node, (x, _) => NetsphereHelper.SetAuthenticationToken(x, this.nestedcommand.Authority));
        // this.nestedcommand.RobustConnection = this.robustConnectionFactory.Create(node, x => RobustConnection.SetAuthenticationToken(x, authority.UnsafeGetPrivateKey()));
        this.userInterfaceService.WriteLine(node.ToString());
        try
        {
            await this.nestedcommand.MainAsync(cancellationToken);
        }
        finally
        {// The connection is used only in this nested session.
            this.nestedcommand.RobustConnection?.Dispose();
        }
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly AuthorityControl authorityControl;
    private readonly NestedCommand nestedcommand;
    private readonly RobustConnection.Factory robustConnectionFactory;
}
