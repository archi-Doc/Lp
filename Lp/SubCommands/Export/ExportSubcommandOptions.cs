// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Lp.Data;
using SimpleCommandLine;

namespace Lp.Subcommands;

[SimpleCommand("options")]
public class ExportSubcommandOptions : ISimpleCommand<ExportSubcommandOptionsOptions>
{
    public ExportSubcommandOptions(ILogger<ExportSubcommandOptions> logger, IUserInterfaceService userInterfaceService, LpUnit lpUnit)
    {
        this.logger = logger;
        this.userInterfaceService = userInterfaceService;
        this.LpUnit = lpUnit;
    }

    public async Task Execute(ExportSubcommandOptionsOptions options, string[] args, CancellationToken cancellationToken)
    {
        var utf = TinyhandSerializer.SerializeToUtf8(this.LpUnit.LpBase.Options with { OptionsPath = string.Empty, });

        var path = this.LpUnit.LpBase.CombineDataPathAndPrepareDirectory(options.Output, LpOptions.DefaultOptionsName);
        if (File.Exists(path) &&
            await this.userInterfaceService.ReadYesNo(true, Hashed.Dialog.ConfirmOverwrite, path, cancellationToken) != InputResultKind.Success)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(path, utf, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.Save, path, e.Message);
            return;
        }

        this.logger.GetWriter()?.Write(Hashed.Success.Output, path);
    }

    public LpUnit LpUnit { get; set; }

    private ILogger<ExportSubcommandOptions> logger;
    private IUserInterfaceService userInterfaceService;
}

public record ExportSubcommandOptionsOptions
{
    [SimpleOption("Output", Description = "Output path")]
    public string Output { get; init; } = string.Empty;

    public override string ToString() => $"{this.Output}";
}
