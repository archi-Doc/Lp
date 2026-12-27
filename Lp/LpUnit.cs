// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

#pragma warning disable SA1210 // Using directives should be ordered alphabetically by namespace

global using Arc;
global using Arc.Crypto;
global using Arc.Threading;
global using Arc.Unit;
global using BigMachines;
global using CrystalData;
global using Lp;
global using Netsphere;
global using Tinyhand;
global using ValueLink;
using System.Text;
using Lp.Data;
using Lp.Logging;
using Lp.Net;
using Lp.NetServices;
using Lp.Services;
using Lp.Subcommands;
using Lp.T3cs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Netsphere.Crypto;
using Netsphere.Relay;
using SimpleCommandLine;
using SimplePrompt;

namespace Lp;

/// <summary>
/// Connects the services of a node, and controls its startup, the console loop and the shutdown.<br/>
/// It depends on the persistent data. Get it from <see cref="Product.LpUnit"/>, because it cannot be resolved before the data has been loaded.
/// </summary>
public class LpUnit
{
    public static readonly Type[] RemoteSubcommands = [
        // typeof(RemoteSubcommand),
        typeof(InteractiveTestSubcommand),
        typeof(FreezeSubcommand),
        typeof(InspectSubcommand),
        typeof(BenchmarkSubcommand),
        typeof(ShowOwnNetNodeSubcommand),
        typeof(ShowNodeControlStateSubcommand),
        typeof(TestSubcommand),
        typeof(Lp.Subcommands.OperateCredit.OperateCreditCommand),
    ];

    #region Builder

    /// <summary>
    /// Registers the services, machines and commands of Lp, and reads <see cref="LpOptions"/> from the option file and the arguments.<br/>
    /// An application adds its own services and commands before it builds the unit.
    /// </summary>
    public class Builder : UnitBuilder<Product>
    {
        public Builder()
            : base()
        {
            this.PreConfigure(context =>
            {
                // Create SimpleConsole instance.
                _ = SimpleConsole.Instance;

                this.LoadStrings();
                this.LoadLpOptions(context);
            });

            this.Configure(context =>
            {
                // Main services
                context.AddSingleton<RobustConnection.Factory>();
                context.AddSingleton<LpUnit>();
                context.AddSingleton<LpBase>();
                context.AddSingleton<LpOptions>();
                context.AddSingleton<NetsphereLoggerOptions>();
                context.Services.AddScoped<LpService>(); // Scoped, because it uses IUserInterfaceService (the console of the remote user if the command is remote).
                context.AddSingleton<LpBoardService>();
                context.AddSingleton<CreditService>();
                context.AddSingleton<ExecutionRoot>();
                context.Services.AddScoped<ExecutionStack>(); // Scoped for the same reason as LpService: Ctrl+C and Ctrl+Q on this console must not reach the command of a remote user.

                // Console services
                context.Services.TryAddSingleton<SimpleConsole>(sp => SimpleConsole.Instance);
                context.AddSingleton<ConsoleUserInterfaceService>();
                context.Services.AddScoped<UserInterfaceServiceContext>();
                context.Services.TryAddScoped<IUserInterfaceService>(sp =>
                {
                    var context = sp.GetService<UserInterfaceServiceContext>();
                    if (context?.Receiver is { } receiver)
                    {
                        return new RemoteUserInterfaceService(receiver);
                    }
                    else
                    {
                        return sp.GetRequiredService<ConsoleUserInterfaceService>();
                    }
                });
                context.Services.TryAddScoped<IConsoleService>(sp => sp.GetRequiredService<IUserInterfaceService>());

                context.Services.TryAddSingleton<SimpleParser>(sp => sp.GetRequiredService<LpUnit>().subcommandParser);
                context.AddSingleton<VaultControl>();
                context.AddTransient<Vault>();
                context.AddSingleton<IStorageKey, StorageKeyVault>();
                context.Services.AddScoped<AuthorityControl>(); // Scoped for the same reason as LpService.
                context.AddSingleton<DomainControl>();
                context.AddSingleton<DomainRadiant>();
                context.AddSingleton<DomainServiceAgent>();
                context.AddSingleton<RemoteBenchControl>();

                context.AddSingleton<Credentials>();
                context.AddSingleton<Merger>();
                context.AddSingleton<RelayMerger>();
                context.AddSingleton<Linker>();
                ConfigureRelay(context);

                // context.AddSingleton<DomainServer>();

                // RPC / Filters
                context.AddTransient<NetServices.TestOnlyFilter>();
                context.AddTransient<NetServices.MergerOrTestFilter>();

                // Machines
                context.AddSingleton<BigMachine>();
                context.Services.AddSingleton<BigMachineBase>(x => x.GetRequiredService<BigMachine>()); // The same instance, because LpUnit starts and stops only this one.
                context.AddTransient<Machines.TemplateMachine>();
                context.AddTransient<Machines.LogTesterMachine>();
                context.AddTransient<Machines.LpControlMachine>();
                context.AddTransient<T3cs.Domain.DomainMachine>(); // Machines must be transient: BigMachines creates a new instance per machine (and on re-creation).
                context.AddTransient<Machines.RelayPeerMachine>();
                context.AddTransient<Machines.NodeControlMachine>();
                context.AddTransient<Services.LpDogmaMachine>();

                // Subcommands
                context.AddSubcommand(typeof(Lp.Subcommands.TemplateSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.FreezeSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.InspectSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.OpenDataDirectorySubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.TestSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.InteractiveTestSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.MicsSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.GCSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.PingSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.RestartRemoteContainerSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.RemoteSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.RemoteBenchSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.RemoteDataSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.PunchSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.BenchmarkSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.NewSeedphraseSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.MergerClient.Command));
                context.AddSubcommand(typeof(Lp.Subcommands.MergerRemote.Command));
                context.AddSubcommand(typeof(Lp.Subcommands.NewTokenSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.ShowPeerNetNodeSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.ShowOwnNetNodeSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.ShowNodeControlStateSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.AddNetNodeSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.GetNetNodeSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.GetNodeInformationSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.LpDogmaGetInformationSubcommand));
                context.AddSubcommand(typeof(Lp.Subcommands.OperateCredit.OperateCreditCommand));

                context.AddSubcommand(typeof(Lp.Subcommands.Credential.ShowCredentialsCommand));

                context.AddSubcommand(typeof(Lp.Subcommands.LpCreateCreditSubcommand));

                context.AddSubcommand(typeof(Lp.T3cs.Domain.AddDomainSubcommand));
                context.AddSubcommand(typeof(Lp.T3cs.Domain.RemoveDomainSubcommand));
                context.AddSubcommand(typeof(Lp.T3cs.Domain.ListDomainSubcommand));
                context.AddSubcommand(typeof(Lp.T3cs.Domain.ShowDomainMachineSubcommand));

                // Lp.Subcommands.CrystalData.CrystalStorageSubcommand.Configure(context);
                // Lp.Subcommands.CrystalData.CrystalDataSubcommand.Configure(context);

                Lp.Subcommands.ExportSubcommand.Configure(context);
                // Lp.Subcommands.FlagSubcommand.Configure(context);
                Lp.Subcommands.AuthorityCommand.Subcommand.Configure(context);
                Lp.Subcommands.VaultCommand.Subcommand.Configure(context);
                Lp.Subcommands.Batch.Configure(context);
                Lp.Subcommands.MergerClient.NestedCommand.Configure(context);
                Lp.Subcommands.MergerRemote.NestedCommand.Configure(context);
                Lp.Subcommands.Relay.Subcommand.Configure(context);
                Lp.Subcommands.KeyCommand.Subcommand.Configure(context);
                Lp.Subcommands.OperateCredit.NestedCommand.Configure(context);
                Lp.Subcommands.T3cs.Subcommand.Configure(context);
            });

            this.PostConfigure(context =>
            {
                // FileLogOutputOptions
                context.SetOptions(context.GetOrCreateOptions<FileLogOutputOptions>() with
                {
                    FilePath = Path.Combine(context.DataDirectory, "Logs/Log.txt"),
                    MaxLogCapacityInMegabytes = 20,
                });

                // NetsphereLoggerOptions
                var netsphereLoggerOptions = context.GetOrCreateOptions<Lp.Logging.NetsphereLoggerOptions>();
                context.SetOptions(netsphereLoggerOptions with
                {
                    FilePath = Path.Combine(context.DataDirectory, "Logs/Net.txt"),
                    MaxLogCapacityInMegabytes = 100,
                    FormatterOptions = netsphereLoggerOptions.FormatterOptions with { TimestampFormat = "mm:ss.ffffff K", },
                    ClearLogsAtStartup = true,
                    MaxQueueLength = 100_000,
                });

                // ConsoleLogOutputOptions
                var lpOptions = context.GetOrCreateOptions<LpOptions>();
                var consoleLoggerOptions = context.GetOrCreateOptions<ConsoleLogOutputOptions>();
                context.SetOptions(consoleLoggerOptions with
                {
                    FormatterOptions = consoleLoggerOptions.FormatterOptions with
                    {
                        EnableColor = lpOptions.ColorConsole,
                    },
                });

                SimpleConsole.Instance.EnableColor = lpOptions.ColorConsole; // The console services write to it, also before LpUnit is created.

                var lpBase = context.ServiceProvider.GetRequiredService<LpBase>();
                lpBase.Initialize(context.DataDirectory, lpOptions, true, "merger");

                var netBase = context.ServiceProvider.GetRequiredService<NetBase>();
                netBase.SetOptions(lpOptions.ToNetOptions());
                netBase.AllowUnsafeConnection = true; // betacode
                netBase.NetOptions.EnableServer = true; // betacode
                netBase.DefaultAgreement = netBase.DefaultAgreement with { MaxStreamLength = 100_000_000, }; // betacode

                context.SetOptions(context.GetOrCreateOptions<CrystalOptions>() with
                {
                    DefaultSaveFormat = SaveFormat.Utf8,
                    GlobalDirectory = new LocalDirectoryConfiguration(context.DataDirectory),
                    EnableFilerLogger = false,
                });
            });

            var crystalControlBuilder = CrystalBuilder();

            this.AddBuilder(new NetUnit.Builder());
            this.AddBuilder(crystalControlBuilder);
            this.AddBuilder(new Lp.Logging.LpLogger.Builder());
        }

        #endregion

        /// <summary>
        /// Joins the arguments of <c>Main</c> into a command line for <see cref="UnitBuilder{TProduct}.Build(string)"/>, so that other options can be appended as text.<br/>
        /// The shell has already removed the quotes, so a value that the parser would split or change is enclosed in quotes again.
        /// </summary>
        /// <param name="args">The arguments. One that starts with <c>-</c> is an option name, unless a digit or <c>.</c> follows, or it contains whitespace or a double quote.</param>
        /// <returns>The command line. A newline in a value is read as a space.</returns>
        public static string JoinArguments(string[] args)
        {
            var sb = new StringBuilder();
            foreach (var x in args)
            {
                if (sb.Length > 0)
                {
                    sb.Append(' ');
                }

                var separators = SimpleParserHelper.IsOptionName(x) ? "\"" : "\"',|{}";
                if (x.Length > 0 && !x.Any(y => char.IsWhiteSpace(y) || separators.Contains(y)))
                {
                    sb.Append(x);
                    continue;
                }

                var quote = x.EndsWith('\\') ? "\"\"\"" : "\""; // A backslash escapes a single quotation mark that follows it, but not three.
                sb.Append(quote);
                for (var i = 0; i < x.Length; i++)
                {
                    if (x[i] == '"' || (x[i] == '\'' && i > 0 && x[i - 1] == '\\'))
                    {// The parser reads \" and \' as a quote.
                        sb.Append('\\');
                    }

                    sb.Append(x[i]);
                }

                sb.Append(quote);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Builds the unit with command-line arguments. The elements are joined with spaces and parsed again, so a value that contains a space, a quote or a separator such as <c>,</c> or <c>|</c> is cut, and the options after it can be lost.<br/>
        /// <c>Build(JoinArguments(args))</c> keeps each element exact (see <see cref="JoinArguments(string[])"/>).
        /// </summary>
        /// <param name="args">The arguments. A value must be quoted as on a command line.</param>
        /// <returns>The product, which runs the unit.</returns>
        public override Product Build(string[] args)
            => base.Build(args);

        private static void ConfigureRelay(IUnitConfigurationContext context)
        {
            var options = context.GetOrCreateOptions<LpOptions>();
            if (SignaturePublicKey.TryParse(options.CertificateRelayPublicKey, out _, out _))
            {// CertificateRelayControl
                context.AddSingleton<IRelayControl, CertificateRelayControl>();
            }
        }

        /// <summary>
        /// Writes the errors in the arguments and the environment variables to the console, followed by a list of the options.<br/>
        /// <see cref="SimpleParser.TryParseOptions{TOptions}(string, out TOptions, TOptions)"/> ignores invalid values without a message.
        /// </summary>
        /// <param name="args">The command line. Unknown options are accepted, because they may belong to another unit.</param>
        private static void ReportInvalidOptions(string args)
        {
            var parser = new SimpleParser([typeof(OptionsCommand)], SimpleParserOptions.Standard with { DisplayUsage = false, });
            var optionSet = parser.NameToCommand[OptionsCommand.Name].OptionSet;
            if (!optionSet.Parse(SimpleParserHelper.SplitArguments(args), 0, true))
            {// SimpleParser.Parse() is not used, because the help would contain the command line and its secrets.
                parser.ShowHelp(OptionsCommand.Name);
            }
        }

        private static CrystalUnit.Builder CrystalBuilder()
        {
            return new CrystalUnit.Builder()
                .ConfigureCrystal(context =>
                {
                    var defaultStorage = new SimpleStorageConfiguration(new GlobalDirectoryConfiguration("Storage"))
                    {
                        // NumberOfHistoryFiles = 0,
                    };

                    context.AddCrystal<LpSettings>(new()
                    {
                        NumberOfHistoryFiles = 0,
                        FileConfiguration = new GlobalFileConfiguration(LpSettings.Filename),
                        RequiredForLoading = true,
                    });

                    context.AddCrystal<Credentials>(new()
                    {
                        // SaveFormat = SaveFormat.Binary,
                        NumberOfHistoryFiles = 0,
                        FileConfiguration = new GlobalFileConfiguration(),
                    });

                    context.AddCrystal<Mono>(new()
                    {
                        SaveFormat = SaveFormat.Binary,
                        NumberOfHistoryFiles = 0,
                        FileConfiguration = new GlobalFileConfiguration(Mono.Filename),
                    });

                    context.AddCrystal<Netsphere.Stats.NetStats>(new CrystalConfiguration() with
                    {
                        // SaveFormat = SaveFormat.Binary,
                        NumberOfHistoryFiles = 2,
                        FileConfiguration = new GlobalFileConfiguration(Netsphere.Stats.NetStats.Filename),
                    });

                    context.AddCrystal<Netsphere.Misc.NtpCorrection>(new CrystalConfiguration() with
                    {
                        NumberOfHistoryFiles = 0,
                        FileConfiguration = new GlobalFileConfiguration(Netsphere.Misc.NtpCorrection.Filename),
                    });

                    context.AddCrystal<Lp.Services.LpDogma>(new CrystalConfiguration() with
                    {
                        NumberOfHistoryFiles = 0,
                        FileConfiguration = new GlobalFileConfiguration(Lp.Services.LpDogma.Filename),
                    });

                    context.AddCrystal<DomainControl>(new CrystalConfiguration() with
                    {
                        NumberOfHistoryFiles = 2,
                        FileConfiguration = new GlobalFileConfiguration(DomainControl.Filename),
                    });

                    context.AddCrystal<CreditPoint.GoshujinClass>(new CrystalConfiguration() with
                    {
                        SaveFormat = SaveFormat.Binary,
                        NumberOfHistoryFiles = 3,
                        FileConfiguration = new GlobalFileConfiguration("Credits"),
                        StorageConfiguration = defaultStorage,
                    });

                    /*context.AddCrystal<DomainStorage>(new CrystalConfiguration() with
                    {
                        NumberOfHistoryFiles = 2,
                        FileConfiguration = new GlobalFileConfiguration(DomainStorage.Filename),
                    });*/
                });
        }

        private void LoadStrings()
        {// Load strings
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            try
            {
                HashedString.LoadAssembly(null, asm, "Misc.Strings.strings-en.tinyhand");
                HashedString.LoadAssembly("ja", asm, "Misc.Strings.strings-ja.tinyhand");
            }
            catch
            {
            }
        }

        private void LoadLpOptions(IUnitPreConfigurationContext context)
        {
            var args = context.Arguments.RawArguments;
            LpOptions? options = null;

            if (context.Arguments.TryGetOptionValue("loadoptions", out var optionFile))
            {// 1st: Option file
                if (!string.IsNullOrEmpty(optionFile))
                {
                    var originalPath = optionFile;
                    try
                    {
                        var utf8 = File.ReadAllBytes(originalPath);
                        var op = TinyhandSerializer.DeserializeFromUtf8<LpOptions>(utf8);
                        if (op != null)
                        {
                            options = op;
                            SimpleConsole.Instance.WriteLine(HashedString.Get(Hashed.Success.Loaded, originalPath));
                        }
                    }
                    catch
                    {
                        SimpleConsole.Instance.WriteLine(HashedString.Get(Hashed.Error.Load, originalPath));
                    }
                }
            }

            // 2nd: Arguments
            ReportInvalidOptions(args);
            SimpleParser.TryParseOptions<LpOptions>(args, out options, options);

            // Set data directory
            var dataDirectory = options?.DataDirectory;
            if (string.IsNullOrEmpty(dataDirectory))
            {
                dataDirectory = "Local";
            }

            if (!Path.IsPathRooted(dataDirectory))
            {
                dataDirectory = Path.Combine(Directory.GetCurrentDirectory(), dataDirectory);
            }

            context.DataDirectory = dataDirectory;

            if (options is not null)
            {
                context.SetOptions(options);
            }
        }

        [SimpleCommand(Name)]
        private class OptionsCommand : ISimpleCommand<LpOptions>
        {// Only for ReportInvalidOptions().
            public const string Name = "options";

            public Task Execute(LpOptions options, string[] args, CancellationToken cancellationToken)
                => Task.CompletedTask;
        }
    }

    #region Product

    /// <summary>
    /// Runs a built unit: loads the vault and the persistent data, starts the services, processes the console input, and saves the data at the end.
    /// </summary>
    public class Product : UnitProduct
    {
        public Product(UnitContext context)
            : base(context)
        {
            TinyhandSerializer.ServiceProvider = context.ServiceProvider;
        }

        /// <summary>
        /// Gets the <see cref="Lp.LpUnit"/> instance, or <see langword="null"/> until the vault and CrystalData have been loaded.<br/>
        /// Use this instead of resolving <see cref="Lp.LpUnit"/> from the service provider, which throws an exception while CrystalData is not prepared.
        /// </summary>
        public LpUnit? LpUnit { get; private set; }

        public async Task Run(LpOptions options)
        {
            LpUnit lpUnit;
            try
            {
                // Set this before the first input (vault password), so that a termination request also ends the pending input.
                this.Context.ServiceProvider.GetRequiredService<SimpleConsole>().ExecutionGroup = this.Context.ExecutionRoot;

                // This part is a bit complicated: VaultControl, ConsoleUserInterfaceService, and CrystalData end up with a circular dependency, so loading of LpSettings is deferred.

                // CrystalControl
                var crystalControl = this.Context.ServiceProvider.GetRequiredService<CrystalControl>();

                // Vault
                var vaultControl = this.Context.ServiceProvider.GetRequiredService<VaultControl>();
                await vaultControl.LoadAsync();
                ((StorageKeyVault)this.Context.ServiceProvider.GetRequiredService<IStorageKey>()).VaultControl = vaultControl;

                // Load
                var result = await crystalControl.PrepareAndLoad();
                if (result != CrystalResult.Success)
                {
                    this.GetLogWriter(LogLevel.Fatal)?.Write(Hashed.Error.LoadData, result);
                    throw new PanicException();
                }

                this.Context.ServiceProvider.GetRequiredService<ConsoleUserInterfaceService>().Load(crystalControl);

                lpUnit = this.Context.ServiceProvider.GetRequiredService<LpUnit>();
            }
            catch (Exception e)
            {// Canceled or failed: LpUnit and CrystalData are not available, so terminate without saving.
                this.LogException(e);
                this.Context.ExecutionRoot.RequestTermination();
                await this.Context.ServiceProvider.GetRequiredService<LogUnit>().FlushAndTerminateAsync();
                this.Context.ExecutionRoot.RequestTermination(TerminationOptions.IncludeIndependent); // Otherwise, waiting for the independent cores (e.g., CrystalData) never completes.
                return;
            }

            this.LpUnit = lpUnit;
            try
            {
                // Start
                lpUnit.LogUnit.RootLogService.GetWriter<DefaultLogSource>()?.Write($"Lp ({Arc.VersionHelper.VersionString})");
                lpUnit.ReportInvalidPublicKeys();

                // Prepare
                await lpUnit.PrepareMaster(this.Context);
                await lpUnit.PrepareMerger(this.Context);
                await lpUnit.PrepareRelay(this.Context);
                await lpUnit.PrepareLinker(this.Context);
                await lpUnit.PreparePeer(this.Context);
                await lpUnit.DomainControl.Prepare(this.Context); // Since the Merger must be prepared first, process DomainControl last.

                if (lpUnit.ExecutionRoot.IsTerminated)
                {
                    throw new PanicException();
                }

                // Vault -> NodeKey
                await lpUnit.LoadKeyVault_NodeKey();

                // Create optional instances
                this.Context.CreateInstances();

                // Prepare
                await this.Context.SendPrepareAsync();

                // Save the new keys before the units load and use them, because the process may end without the normal shutdown.
                await lpUnit.SaveVault();
            }
            catch (Exception e)
            {
                this.LogException(e);
                await lpUnit.Save(this.Context);
                await lpUnit.Terminate(true);
                return;
            }

            try
            {// Load
                await lpUnit.LoadAsync(this.Context);
            }
            catch (Exception e)
            {
                this.LogException(e);
                await lpUnit.AbortAsync();
                await lpUnit.Terminate(true);
                return;
            }

            try
            {// Start, Main loop
                await lpUnit.Start(this.Context);

                await lpUnit.Main();

                await this.Context.SendStopAsync();
                await lpUnit.TerminateAsync(this.Context);
                await lpUnit.Save(this.Context);
                await lpUnit.Terminate(false);
            }
            catch (Exception e)
            {
                this.LogException(e);
                await lpUnit.TerminateAsync(this.Context);
                await lpUnit.Save(this.Context);
                await lpUnit.Terminate(true);
                return;
            }
        }

        private LogWriter? GetLogWriter(LogLevel logLevel)
            => this.Context.ServiceProvider.GetRequiredService<LogUnit>().RootLogService.GetWriter<DefaultLogSource>(logLevel);

        private void LogException(Exception exception)
        {
            if (exception is PanicException ||
                (exception is OperationCanceledException && this.Context.ExecutionRoot.IsTerminated))
            {// The cause has already been reported, or the user requested the termination.
                return;
            }

            this.GetLogWriter(LogLevel.Fatal)?.Write(Hashed.Error.Unexpected, exception);
        }
    }

    #endregion

    public LpUnit(UnitContext context, ExecutionRoot executionRoot, ExecutionStack executionStack, LogUnit logUnit, ILogger<LpUnit> logger, IUserInterfaceService userInterfaceService, SimpleConsole simpleConsole, LpBase lpBase, BigMachine bigMachine, NetUnit netsphere, CrystalControl crystalControl, VaultControl vault, AuthorityControl authorityControl, DomainControl domainControl, LpSettings settings, Merger merger, RelayMerger relayMerger, Linker linker, LpService lpService)
    {
        this.ExecutionRoot = executionRoot;
        this.ExecutionStack = executionStack;
        this.LogUnit = logUnit;
        this.logger = logger;
        this.UserInterfaceService = userInterfaceService;
        this.LpBase = lpBase;
        this.BigMachine = bigMachine; // Warning: Can't call BigMachine.TryCreate() in a constructor.
        this.NetUnit = netsphere;
        this.CrystalControl = crystalControl;
        this.VaultControl = vault;
        this.AuthorityControl = authorityControl;
        this.DomainControl = domainControl;
        this.LpBase.Settings = settings;
        this.Merger = merger;
        this.RelayMerger = relayMerger;
        this.Linker = linker;
        this.lpService = lpService;

        this.simpleConsole = simpleConsole;
        this.simpleConsole.ExecutionGroup = this.ExecutionRoot;
        this.simpleConsole.KeyInputHook = (ref keyInfo) =>
        {
            if (keyInfo.Modifiers == ConsoleModifiers.Control)
            {
                if (keyInfo.Key == ConsoleKey.Q)
                {// Ctrl+Q
                    this.ExecutionStack.LastCore?.SendSignal(ExecutionSignal.Cancel);
                    /*if (this.ExecutionStack.CancelTop())
                    {
                        this.UserInterfaceService.WriteLineError("Canceled");
                    }*/

                    return KeyInputHookResult.Handled;
                }
            }

            return KeyInputHookResult.NotHandled;
        };

        ((IBigMachine)this.BigMachine).SetExceptionHandler(x =>
        {// An exception of a state method ends the machine for good, so the reason must be in the log. The default handler writes only to the console.
            if (x.Exception is OperationCanceledException && this.BigMachine.CancellationToken.IsCancellationRequested)
            {// The machine has been stopped.
                return;
            }

            this.LogUnit.RootLogService.GetWriter<DefaultLogSource>(LogLevel.Error)?.Write(Hashed.Error.Unexpected, x);
        });

        if (this.LpBase.Options.TestFeatures)
        {
            NetAddress.SkipValidation = true;
            this.NetUnit.Services.EnableNetService<IRemoteBenchHost>();
        }

        if (this.LpBase.RemotePublicKey.IsValid)
        {
            this.NetUnit.Services.EnableNetService<IRemoteUserInterfaceSender>();
        }

        SubcommandParserOptions = CreateParserOptions(context.ServiceProvider);
        this.subcommandParser = new SimpleParser(context.SubcommandTypes, SubcommandParserOptions);
    }

    public static SimpleParserOptions SubcommandParserOptions { get; private set; } = default!;

    public LogUnit LogUnit { get; }

    public ExecutionRoot ExecutionRoot { get; }

    public ExecutionStack ExecutionStack { get; }

    public IUserInterfaceService UserInterfaceService { get; }

    public LpBase LpBase { get; }

    public BigMachine BigMachine { get; }

    public NetUnit NetUnit { get; }

    public Merger Merger { get; }

    public RelayMerger RelayMerger { get; }

    public Linker Linker { get; }

    public CrystalControl CrystalControl { get; }

    public VaultControl VaultControl { get; }

    public AuthorityControl AuthorityControl { get; }

    public DomainControl DomainControl { get; }

    private readonly ILogger logger;
    private readonly SimpleParser subcommandParser;
    private readonly SimpleConsole simpleConsole;
    private readonly LpService lpService;
    private SeedKey? storedNodeKey; // The node key that has been read from the vault or added to it.

    public async Task PreparePeer(UnitContext context)
    {
        this.NetUnit.Services.EnableNetService<IBasalService>();

        if (!string.IsNullOrEmpty(this.LpBase.Options.RelayPeerPrivault))
        {// RelayPeerPrivault is valid
            var privault = this.LpBase.Options.RelayPeerPrivault;
            if (!SeedKey.TryParse(privault, out var seedKey))
            {// 1st: Tries to parse as SignaturePrivateKey, 2nd : Tries to get from Vault.
                if (!this.VaultControl.Root.TryGetObject<SeedKey>(privault, out seedKey, out _))
                {
                    seedKey = this.CreateSeedKey(nameof(LpOptions.RelayPeerPrivault), privault);
                }
            }
        }

        if (!string.IsNullOrEmpty(this.LpBase.Options.ContentPeerPrivault))
        {// ContentPeerPrivault is valid
            var privault = this.LpBase.Options.ContentPeerPrivault;
            if (!SeedKey.TryParse(privault, out var seedKey))
            {// 1st: Tries to parse as SignaturePrivateKey, 2nd : Tries to get from Vault.
                if (!this.VaultControl.Root.TryGetObject<SeedKey>(privault, out seedKey, out _))
                {
                    seedKey = this.CreateSeedKey(nameof(LpOptions.ContentPeerPrivault), privault);
                }
            }
        }

        if (!string.IsNullOrEmpty(this.LpBase.Options.CreditPeer))
        {// Credit peer
            // this.BigMachine.DomainMachine.GetOrCreate(DomainMachineKind.CreditPeer, this.LpBase.Options.CreditPeer);
        }
    }

    public async Task PrepareRelay(UnitContext context)
    {
        if (context.ServiceProvider.GetService<IRelayControl>() is CertificateRelayControl certificateRelayControl)
        {
            if (SignaturePublicKey.TryParse(this.LpBase.Options.CertificateRelayPublicKey, out var relayPublicKey, out _))
            {
                certificateRelayControl.SetCertificatePublicKey(relayPublicKey);
                this.LogUnit.RootLogService.GetWriter<CertificateRelayControl>()?.Write($"Active: {relayPublicKey.ToString()}");
            }
        }
    }

    public async Task PrepareMaster(UnitContext context)
    {
        // LpOptions.ToNetOptions() has already derived the codes, unless the master key was set after the unit had been built.
        if (!this.LpBase.Options.PrepareMasterKey())
        {
            this.logger?.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidMasterKey);
        }
    }

    public async Task PrepareMerger(UnitContext context)
    {
        var crystalControl = context.ServiceProvider.GetRequiredService<CrystalControl>();

        var code = this.LpBase.Options.MergerCode;
        if (!string.IsNullOrEmpty(code))
        {// Enable merger
            var seedKey = await this.lpService.GetSeedKeyForStartup(code);
            seedKey ??= this.CreateSeedKey(nameof(LpOptions.MergerCode), code);

            context.ServiceProvider.GetRequiredService<Merger>().Initialize(crystalControl, seedKey);
            this.NetUnit.Services.EnableNetService<IMergerService>();
            this.NetUnit.Services.EnableNetService<LpDogmaNetService>();

            if (this.LpBase.RemotePublicKey.IsValid)
            {
                this.NetUnit.Services.EnableNetService<IMergerAdministration>();
            }
        }

        if (!string.IsNullOrEmpty(this.LpBase.Options.RelayMergerCode))
        {// RelayMergerCode is valid
            var relayMergerCode = this.LpBase.Options.RelayMergerCode;
            var seedKey = await this.lpService.GetSeedKeyForStartup(relayMergerCode);
            seedKey ??= this.CreateSeedKey(nameof(LpOptions.RelayMergerCode), relayMergerCode);

            context.ServiceProvider.GetRequiredService<RelayMerger>().Initialize(crystalControl, seedKey);
            this.NetUnit.Services.EnableNetService<IRelayMergerService>();
            this.NetUnit.Services.EnableNetService<LpDogmaNetService>();
        }
    }

    public async Task PrepareLinker(UnitContext context)
    {
        var crystalControl = context.ServiceProvider.GetRequiredService<CrystalControl>();
        if (!string.IsNullOrEmpty(this.LpBase.Options.LinkerCode))
        {// LinkerCode is valid
            var seedKey = await this.lpService.GetSeedKeyForStartup(this.LpBase.Options.LinkerCode).ConfigureAwait(false);
            /*if (!SeedKey.TryParse(code, out var privateKey))
            {// 1st: Tries to parse as SignaturePrivateKey, 2nd : Tries to get from Vault.
                if (!this.VaultControl.Root.TryGetObject<SeedKey>(code, out privateKey, out _))
                {
                    await this.UserInterfaceService.Notify(LogLevel.Error, Hashed.Linker.NoPrivateKey, code);
                    privateKey = SeedKey.New(KeyOrientation.Signature);
                    this.VaultControl.Root.AddObject(code, privateKey);
                }
            }*/

            if (seedKey is not null)
            {
                context.ServiceProvider.GetRequiredService<Linker>().Initialize(crystalControl, seedKey);
            }

            // this.NetUnit.Services.Register<IMergerClient, MergerClientAgent>();
            // this.NetUnit.Services.Register<IMergerRemote, MergerRemoteAgent>();
        }
    }

    public async Task LoadAsync(UnitContext context)
    {
        await context.SendLoadAsync();
    }

    public async Task AbortAsync()
    {
        // await this.CrystalControl.SaveAllAndTerminate();
    }

    public async Task Save(UnitContext context)
    {
        await this.LogFailure(async () => Directory.CreateDirectory(this.LpBase.DataDirectory));

        // Vault
        await this.SaveVault();

        await this.LogFailure(() => context.SendSaveAsync());

        await this.LogFailure(() => this.CrystalControl.StoreAndRip());
    }

    public async Task Start(UnitContext context)
    {
        await context.SendStartAsync();

        context.ServiceProvider.GetRequiredService<ClockHand>().SendSignal(ExecutionSignal.Start);
        this.BigMachine.Start();
        this.RunMachines(); // Start machines after context.SendStartAsync (some machines require NetTerminal).

        this.UserInterfaceService.WriteLine();
        var logger = this.LogUnit.RootLogService.GetWriter<DefaultLogSource>(LogLevel.Information);
        this.LogInformation(logger);

        logger?.Write("Press Ctrl+C to exit, Ctrl+Q to cancel the task");
        logger?.Write("Running");
    }

    public void LogInformation(LogWriter? logWriter)
    {
        logWriter?.Write($"Utc: {Mics.GetUtcNow().MicsToDateTimeString()}");
        this.LpBase.LogInformation(logWriter);
    }

    public async Task<bool> TryTerminate(bool forceTerminate = false)
    {
        if (forceTerminate)
        {// Force termination
            this.ExecutionRoot.RequestTermination();
            return true;
        }

        if (!this.LpBase.Options.ConfirmExit)
        {// No confirmation
            this.ExecutionRoot.RequestTermination();
            return true;
        }

        var result = await this.UserInterfaceService.ReadYesNo(false, Hashed.Dialog.ConfirmExit);
        if (result == InputResultKind.No ||
            result == InputResultKind.Canceled)
        {
            return false;
        }

        this.ExecutionRoot.RequestTermination();
        return true;
    }

    public Task Subcommand(string subcommand, CancellationToken cancellationToken)
    {
        if (subcommand == SimpleParser.HelpName)
        {
            this.subcommandParser.ShowHelp();
            return Task.CompletedTask;
        }
        else if (subcommand == "h")
        {
            this.subcommandParser.ShowCommandList();
            return Task.CompletedTask;
        }

        if (!this.subcommandParser.Parse(subcommand))
        {
            if (this.subcommandParser.HelpCommandName != string.Empty)
            {
                this.subcommandParser.ShowHelp();
                return Task.CompletedTask;
            }
            else
            {
                this.UserInterfaceService.WriteLine("Invalid subcommand.");
                return Task.CompletedTask;
            }
        }

        return this.subcommandParser.Execute(cancellationToken);
        // return Task.Run(() => this.subcommandParser.Execute(cancellationToken));
    }

    /// <summary>
    /// Creates the parser options of every console: the main loop, a nested command, and a remote user.
    /// </summary>
    /// <param name="serviceProvider">The service provider that creates the commands. The parser writes to its console.</param>
    /// <returns>The parser options.</returns>
    internal static SimpleParserOptions CreateParserOptions(IServiceProvider serviceProvider)
        => SimpleParserOptions.Standard with
        {
            ServiceProvider = serviceProvider,
            RequireCommandName = true,
            RejectUnknownOptionNames = true,
            DisplayUsage = false,
            DisplayCommandListAsHelp = true,
            GenerateAliases = true,
            ReadCommandFromEnvironment = false, // Otherwise, a variable named Command replaces an unknown or empty command.
        };

    private async Task Main()
    {
        var defaultComparison = StringComparison.InvariantCultureIgnoreCase;
        var options = new ReadLineOptions()
        {
            Prompt = LpConstants.PromptString,
            MultilineDelimiter = LpConstants.MultilineIndeitifierString,
            ContinuationPrompt = LpConstants.MultilinePromptString,
            /*KeyInputHook = (ref keyInfo) =>
            {
                if (keyInfo.Modifiers == ConsoleModifiers.Control &&
                keyInfo.Key == ConsoleKey.C)
                {// Ctrl+C
                    _ = this.TryTerminate();
                    return KeyInputHookResult.Handled;
                }

                return KeyInputHookResult.NotHandled;
            },*/
        };

        using (var executionCore = this.ExecutionStack.PushNew(this.ExecutionRoot, (scope, signal) =>
        {
            if (signal == ExecutionSignal.Terminate)
            {
                _ = this.TryTerminate();
            }
        }))
        {
            while (!executionCore.IsTerminated)
            {
                var inputResult = await this.simpleConsole.ReadLineAsync(options, executionCore.CancellationToken).ConfigureAwait(false);
                if (inputResult.Kind == InputResultKind.Terminated)
                {
                    return;
                }
                else if (inputResult.Kind == InputResultKind.Canceled)
                {
                    continue;
                }

                if (string.Equals(inputResult.Text, "exit", defaultComparison))
                {// Exit
                    if (await this.TryTerminate(false))
                    {// Terminate
                        return;
                    }
                }
                else
                {// Subcommand
                    var canceled = false;
                    using (var context2 = this.ExecutionStack.PushNew(executionCore, (x, signal) =>
                    {
                        if (signal == ExecutionSignal.Cancel)
                        {
                            canceled = true;
                            x.RequestTermination();
                            this.UserInterfaceService.WriteLineError("Canceled");
                        }
                    }))
                    {
                        try
                        {
                            await this.Subcommand(inputResult.Text, context2.CancellationToken);
                        }
                        catch (OperationCanceledException) when (context2.IsTerminated)
                        {// Canceled by the user, or terminated
                        }
                        catch (Exception e)
                        {
                            this.UserInterfaceService.WriteLine(e.ToString());
                        }

                        if (context2.IsTerminated && !canceled)
                        {// The application is being terminated. A command is terminated before the console, so IsTerminated of the console may still be false.
                            return;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Logs the names of the options whose public key cannot be parsed. These keys have been ignored without a message, because the log is not available while the unit is built.
    /// </summary>
    private void ReportInvalidPublicKeys()
    {
        Report(NetConstants.RemotePublicKeyName, this.LpBase.Options.RemotePublicKey);
        Report(LpOptions.CertificateRelayPublicKeyName, this.LpBase.Options.CertificateRelayPublicKey);

        void Report(string optionName, string publicKey)
        {
            if (!string.IsNullOrEmpty(publicKey) && !SignaturePublicKey.TryParse(publicKey, out _, out _))
            {// Do not write the value: it may be a private key that was entered by mistake.
                this.logger.GetWriter(LogLevel.Error)?.Write(Hashed.Error.InvalidPublicKey, optionName);
            }
        }
    }

    private void RunMachines()
    {
        _ = this.BigMachine.NtpMachine.GetOrCreate().RunAsync();
        // _ = this.BigMachine.NetStatsMachine.GetOrCreate().RunAsync();
        // _ = this.BigMachine.NodeControlMachine.GetOrCreate().RunAsync();//
        this.BigMachine.LpControlMachine.GetOrCreate(); // .RunAsync();
        this.BigMachine.LpDogmaMachine.GetOrCreate(); // .RunAsync();

        if (!string.IsNullOrEmpty(this.LpBase.Options.RelayPeerPrivault))
        {
            this.BigMachine.RelayPeerMachine.GetOrCreate();
        }
    }

    /// <summary>
    /// Creates the key of a merger or a peer for which no key exists, and adds it to the vault.
    /// </summary>
    /// <param name="optionName">The name of the option that specifies the code.</param>
    /// <param name="code">The code, which becomes the name of the key.</param>
    /// <returns>The new key.</returns>
    /// <exception cref="PanicException">The code is an invalid private key, or it names another item of the vault.</exception>
    private SeedKey CreateSeedKey(string optionName, string code)
    {
        if (code.AsSpan().Contains(SeedKeyHelper.PrivateKeyBracket, StringComparison.Ordinal))
        {// A mistyped private key is almost the correct secret. Neither show it nor use it as a name. One of the two brackets may be the mistake.
            this.UserInterfaceService.WriteLineError(Hashed.Error.Parse, optionName);
            throw new PanicException();
        }

        var seedKey = SeedKey.NewSignature();
        if (!this.VaultControl.Root.TryAddObject(code, seedKey, out _))
        {// The item is not a readable key. Do not replace it.
            this.UserInterfaceService.WriteLineError(Hashed.Vault.NoRestore, code);
            throw new PanicException();
        }

        this.UserInterfaceService.WriteLineWarning(Hashed.Merger.NoPrivateKey, code);
        return seedKey;
    }

    private async Task LoadKeyVault_NodeKey()
    {
        if (this.NetUnit.NetBase.IsValidNodeKey)
        {
            return;
        }

        if (!this.VaultControl.Root.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var key, out var result) &&
            result == VaultResult.NotFound)
        {// Failure
            if (!this.VaultControl.NewlyCreated)
            {
                this.UserInterfaceService.WriteLineError(Hashed.Vault.NoData, NetConstants.NodeSecretKeyName);
            }

            return;
        }

        if (key is null || !this.NetUnit.NetBase.SetNodeSeedKey(key))
        {// The item is not a readable key. Do not replace it.
            this.UserInterfaceService.WriteLineError(Hashed.Vault.NoRestore, NetConstants.NodeSecretKeyName);
            throw new PanicException();
        }

        this.storedNodeKey = key;
    }

    /// <summary>
    /// Saves the vault. A node key that is new, or was specified by an option, is added first, unless the vault already holds it.<br/>
    /// Each key is added only once, because the user may replace or remove it in the vault afterwards.
    /// </summary>
    private async Task SaveVault()
    {
        if (this.NetUnit.NetBase.IsValidNodeKey &&
            !ReferenceEquals(this.NetUnit.NetBase.NodeSeedKey, this.storedNodeKey))
        {// The node key is not yet loaded if startup fails early; storing null would erase the saved key.
            this.storedNodeKey = this.NetUnit.NetBase.NodeSeedKey;
            if (!this.VaultControl.Root.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var key, out _) ||
                !key.Equals(this.storedNodeKey))
            {// With a master key, each start derives the same key. Adding it again would encrypt and replace the vault.
                this.VaultControl.Root.AddObject(NetConstants.NodeSecretKeyName, this.storedNodeKey);
            }
        }

        await this.VaultControl.SaveAsync(); // Creates the directory, and logs a failure.
    }

    private async Task TerminateAsync(UnitContext context)
    {
        this.LogUnit.RootLogService.GetWriter<DefaultLogSource>()?.Write("Termination process initiated");

        await this.LogFailure(this.StopMachines); // The machines use the units and change the data, so stop them before both are finished.
        await this.LogFailure(() => context.SendTerminateAsync());
    }

    /// <summary>
    /// Executes a step of the shutdown. If it fails, the exception is logged and the shutdown continues, so that the other data is saved and the process ends.
    /// </summary>
    /// <param name="step">The step.</param>
    private async Task LogFailure(Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception e)
        {
            this.LogUnit.RootLogService.GetWriter<DefaultLogSource>(LogLevel.Error)?.Write(Hashed.Error.Unexpected, e);
        }
    }

    private async Task StopMachines()
    {
        if (!await this.BigMachine.StopAsync(LpParameters.MachineStopTimeout))
        {
            this.LogUnit.RootLogService.GetWriter<DefaultLogSource>(LogLevel.Warning)?.Write(Hashed.Error.MachineNotStopped);
        }
    }

    private async Task Terminate(bool abort)
    {
        this.ExecutionRoot.RequestTermination();
        await this.ExecutionRoot.WaitForTerminationAsync().ConfigureAwait(false);

        this.LogUnit.RootLogService.GetWriter<DefaultLogSource>()?.Write(abort ? "Aborted" : "Terminated");
        await this.LogUnit.FlushAndTerminateAsync().ConfigureAwait(false); // Write logs added after Terminate().
        this.ExecutionRoot.RequestTermination(TerminationOptions.IncludeIndependent); // CrystalData only ends by itself if the data has been saved successfully.
    }
}
