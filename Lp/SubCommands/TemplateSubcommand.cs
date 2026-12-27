// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Services;
using Lp.T3cs;
using SimpleCommandLine;

namespace Lp.Subcommands;

/// <summary>
/// This is a template implementation of a subcommand.<br/>
/// To create a custom subcommand, copy the code, remove any unnecessary parts, and use constructor injection to obtain the required objects.<br/>
/// Do not forget to register the subcommand type with context.AddSubcommand().
/// </summary>
[SimpleCommand(Name)]
public class TemplateSubcommand : ISimpleCommand<TemplateSubcommand.Options>
{
    public const string Name = "template-subcommand";

    /// <summary>
    /// The options of <see cref="TemplateSubcommand"/>.
    /// </summary>
    public record Options
    {
        [SimpleOption("Credit", Description = "Credit", IsRequired = true)]
        public Credit Credit { get; init; } = Credit.UnsafeConstructor();

        [SimpleOption("Code", Description = LpConstants.CodeDescription, IsRequired = true)]
        public string Code { get; init; } = string.Empty;
    }

    private readonly ILogger logger;
    private readonly IUserInterfaceService userInterfaceService;
    private readonly LpService lpService;

    public TemplateSubcommand(SimpleParser simpleParser, ILogger<TemplateSubcommand> logger, IUserInterfaceService userInterfaceService, LpService lpService)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.lpService = lpService;

        if (simpleParser.TryGetOption(Name, "Credit", out var option))
        {
            option.Description = Example.Credit.ConvertToString();
        }
    }

    public async Task Execute(Options options, string[] args, CancellationToken cancellationToken)
    {
        this.userInterfaceService.WriteLine(LogLevel.Information, "Template subcommand");
        this.userInterfaceService.WriteLineInformation("Default");
        this.userInterfaceService.WriteLineWarning("Warning");
        this.userInterfaceService.WriteLineError("Error");

        var seedKey = await this.lpService.GetSeedKeyFromCode(options.Code, cancellationToken).ConfigureAwait(false);
        if (seedKey is null)
        {
            return;
        }

        this.logger.GetWriter()?.Write(seedKey.GetSignaturePublicKey().ToString());
        this.logger.GetWriter()?.Write(options.Credit.ToString()); // Not all options: the code can be a private key.
    }
}
