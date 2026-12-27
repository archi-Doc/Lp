// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using Arc;
using Arc.Threading;
using Arc.Unit;
using BigMachines;
using CrystalData;
using CrystalData.UserInterface;
using Lp;
using Lp.Data;
using Lp.Net;
using Lp.NetServices;
using Lp.Services;
using Lp.T3cs;
using Lp.T3cs.Domain;
using Microsoft.Extensions.DependencyInjection;
using Netsphere;
using Netsphere.Crypto;
using Netsphere.Misc;
using SimpleCommandLine;
using SimplePrompt;
using Tinyhand;
using Xunit;
using xUnitTest.Lp;

namespace xUnitTest;

/// <summary>
/// Tests <see cref="LpUnit.Product"/> by running the whole startup and shutdown: the keys in the vault, the order of the steps, and the end of the process after a failure.
/// </summary>
[Collection(LpFixtureCollection.Name)]
public sealed class ProductRunTest : IDisposable
{// Runs the whole startup and shutdown of the application.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private LpOptions options = new() { DataDirectory = TestUnit.NewDataDirectory(), VaultPass = "test", Lifespan = 1, }; // Without the lifespan, a unit that has started waits for the console input.

    public void Dispose()
        => Directory.Delete(this.options.DataDirectory, true);

    [Fact]
    public async Task AnExceptionDuringTheStartupIsLogged()
    {
        await this.Run(context => AddUnit<PrepareFailureUnit>(context));

        var log = this.ReadLog();
        Assert.Contains(nameof(PrepareFailureUnit), log); // The stack trace
        Assert.Contains("The reason of the failure", log);
        Assert.Contains("Aborted", log);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Merger", typeof(IMergerService), typeof(LpDogmaNetService))]
    [InlineData("RelayMerger", typeof(IRelayMergerService), typeof(LpDogmaNetService))]
    [InlineData("Remote", typeof(IRemoteUserInterfaceSender))]
    [InlineData("Merger Remote", typeof(IMergerService), typeof(LpDogmaNetService), typeof(IRemoteUserInterfaceSender), typeof(IMergerAdministration))]
    [InlineData("Test", typeof(IRemoteBenchHost))]
    public async Task ANodeOffersOnlyTheServicesOfItsOptions(string options, params Type[] expected)
    {
        using var localAddresses = new LocalAddressScope(); // Restores the setting that the test features change.
        this.options = this.options with
        {
            MergerCode = options.StartsWith("Merger") ? "my-merger" : string.Empty,
            RelayMergerCode = options == "RelayMerger" ? "my-relay" : string.Empty,
            RemotePublicKey = options.Contains("Remote") ? SeedKey.NewSignature().GetSignaturePublicKey().ToString() : string.Empty,
            TestFeatures = options.Contains("Test"),
        };

        var context = await this.Prepare(new ScriptedUserInterfaceService());
        var services = context.ServiceProvider.GetRequiredService<NetUnit>().Services;
        var enabled = new List<Type>();
        Add<IBasalService>();
        Add<IMergerService>();
        Add<IRelayMergerService>();
        Add<LpDogmaNetService>();
        Add<IMergerAdministration>();
        Add<IRemoteUserInterfaceSender>();
        Add<IRemoteUserInterfaceReceiver>();
        Add<IRemoteBenchHost>();
        Add<IDomainService>();
        Assert.Equivalent(expected.Append(typeof(IBasalService)).Append(typeof(IDomainService)), enabled, true); // Every node has the last two.

        void Add<TService>()
            where TService : class, INetService
        {
            if (services.DisableService<TService>())
            {
                enabled.Add(typeof(TService));
            }
        }
    }

    [Theory]
    [InlineData(NetConstants.RemotePublicKeyName, true)]
    [InlineData(LpOptions.CertificateRelayPublicKeyName, true)]
    [InlineData(NetConstants.RemotePublicKeyName, false)]
    [InlineData(LpOptions.CertificateRelayPublicKeyName, false)]
    public async Task AnInvalidPublicKeyOfAnOptionIsLogged(string optionName, bool invalid)
    {
        this.DisableNtp();
        var key = invalid ? "(s:broken)" : "(*)"; // The latter is the text of an empty key.
        this.options = optionName == NetConstants.RemotePublicKeyName ? this.options with { RemotePublicKey = key, } : this.options with { CertificateRelayPublicKey = key, };
        await this.Run(context => { });

        var log = this.ReadLog();
        Assert.Equal(invalid, log.Contains(HashedString.Get(Hashed.Error.InvalidPublicKey, optionName)));
        Assert.Equal(invalid, log.Contains(optionName));
        Assert.DoesNotContain("(s:broken)", log);
        Assert.EndsWith("Terminated", log.TrimEnd());
    }

    [Fact]
    public async Task AFailureOfTheLpUnitItselfIsLogged()
    {
        await this.Run(context => context.Services.AddSingleton<LpUnit>(x => throw new InvalidOperationException("The reason of the failure")));
        Assert.Contains("The reason of the failure", this.ReadLog());
    }

    [Fact]
    public async Task TheApplicationDoesNotStartWithoutItsStoredData()
    {
        this.DisableNtp();
        await this.Run(_ => { });
        var path = Assert.Single(Directory.GetFiles(this.options.DataDirectory, LpSettings.Filename));
        File.Delete(path);

        VaultReaderUnit.Vault = default;
        var query = new RefusingQuery();
        await this.Run(context =>
        {
            context.Services.AddSingleton<ICrystalDataQuery>(query);
            AddUnit<VaultReaderUnit>(context);
        });

        Assert.Equal(CrystalResult.NotFound, query.Result);
        Assert.Contains(HashedString.Get(Hashed.Error.LoadData, CrystalResult.NotFound), this.ReadLog());
        Assert.Null(VaultReaderUnit.Vault); // The units have not been loaded.
        Assert.False(File.Exists(path)); // The data has not been replaced, so the user can still restore it.
    }

    [Fact]
    public async Task ATerminationRequestDuringThePreparationEndsTheStartup()
    {
        VaultReaderUnit.Vault = default;
        this.options = this.options with { MergerCode = "my-merger", };
        var context = await this.Run(context =>
        {
            AddUnit<VaultReaderUnit>(context);
            context.Services.AddSingleton<Merger>(x =>
            {// Is needed by LpUnit, so the preparation has not started.
                x.GetRequiredService<ExecutionRoot>().RequestTermination();
                return ActivatorUtilities.CreateInstance<Merger>(x);
            });
        });

        Assert.Null(VaultReaderUnit.Vault); // The units have not been loaded.
        Assert.EndsWith("Aborted", this.ReadLog().TrimEnd());
        Assert.True((await LoadVault(context)).Root.Contains("my-merger")); // The new key has been announced, so it is saved.
    }

    [Fact]
    public async Task TheDataIsSavedAfterAFailureOfTheStart()
    {
        this.DisableNtp();
        await this.Run(context => AddUnit<StartFailureUnit>(context));

        Assert.True(StartFailureUnit.HasSaved);
        var log = this.ReadLog();
        Assert.Contains("The reason of the failure", log);
        Assert.EndsWith("Aborted", log.TrimEnd());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheUserConfirmsTheEndOfTheApplication(bool signal)
    {// Either the command "exit" or Ctrl+C
        this.DisableNtp();
        this.options = this.options with { Lifespan = 0, ConfirmExit = true, };
        await using var console = new TestConsole();
        var product = this.Build(context => context.Services.AddSingleton<SimpleConsole>(console.Console));
        var run = this.Run(product);

        await Exit("n");
        console.EnterLine("no-such-command"); // The application continues.
        await Polling.WaitFor(() => console.Output.Contains("Invalid subcommand."));
        Assert.False(product.Context.ExecutionRoot.IsTerminated);

        await Exit("y");
        await run;
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());

        async Task Exit(string answer)
        {
            if (signal)
            {
                await Polling.WaitFor(() => console.Console.IsReadLineInProgress);
                product.Context.ServiceProvider.GetRequiredService<ExecutionStack>().LastCore!.SendSignal(ExecutionSignal.Terminate);
            }
            else
            {
                console.EnterLine("EXIT");
            }

            var question = $"{HashedString.Get(Hashed.Dialog.ConfirmExit)} {ConsoleUserInterfaceService.YesOrNoSuffix}{answer}";
            console.EnterLine(answer);
            await Polling.WaitFor(() => console.Output.Contains(question));
        }
    }

    [Fact]
    public async Task ACommandThatFailsOrIsCanceledDoesNotEndTheApplication()
    {
        this.DisableNtp();
        this.options = this.options with { Lifespan = 0, };
        await using var console = new TestConsole();
        var product = this.Build(context =>
        {
            context.Services.AddSingleton<SimpleConsole>(console.Console);
            context.AddSubcommand(typeof(FailingCommand));
            context.AddSubcommand(typeof(WaitingCommand));
        });

        var run = this.Run(product);
        var numberOfRuns = WaitingCommand.NumberOfRuns;
        console.EnterLine("failing-command");
        await Polling.WaitFor(() => console.Output.Contains("The reason of the failure"));

        for (var i = 1; i <= 2; i++)
        {
            console.EnterLine("waiting-command");
            await Polling.WaitFor(() => WaitingCommand.NumberOfRuns == numberOfRuns + i);
            foreach (var (key, control) in new[] { (ConsoleKey.W, true), (ConsoleKey.Q, false), })
            {
                var keyInfo = new ConsoleKeyInfo(default, key, false, false, control);
                Assert.Equal(KeyInputHookResult.NotHandled, console.Console.KeyInputHook!(ref keyInfo));
            }

            Assert.Equal(i, console.Output.Split("Canceled").Length);
            console.Press(ConsoleKey.Q, true);
            await Polling.WaitFor(() => console.Output.Split("Canceled").Length == i + 1);
        }

        console.EnterLine("exit");
        await run;
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());
        Assert.DoesNotContain(nameof(OperationCanceledException), console.Output);
    }

    [Fact]
    public async Task ATerminatedApplicationDoesNotExecuteTheNextCommand()
    {
        this.DisableNtp();
        this.options = this.options with { Lifespan = 0, };
        await using var console = new TestConsole();
        var product = this.Build(context =>
        {
            context.Services.AddSingleton<SimpleConsole>(console.Console);
            context.AddSubcommand(typeof(WaitingCommand));
        });

        var run = this.Run(product);
        var numberOfRuns = WaitingCommand.NumberOfRuns;
        console.EnterLine("waiting-command", "unknown-command", "exit");
        await Polling.WaitFor(() => WaitingCommand.NumberOfRuns == numberOfRuns + 1);
        await product.Context.ServiceProvider.GetRequiredService<ExecutionStack>().TerminateSession(() => run.IsCompleted);
        await run;
        Assert.DoesNotContain("Invalid subcommand.", console.Output);
    }

    [Fact]
    public async Task TheUserCanFindTheCommands()
    {
        this.DisableNtp();
        this.options = this.options with { Lifespan = 0, };
        await using var console = new TestConsole();
        var run = this.Run(this.Build(context => context.Services.AddSingleton<SimpleConsole>(console.Console)));
        foreach (var (line, expected) in new[] { ("h", "list-authority"), ("help", "add-certificate-relay"), ("unknown-command", "Invalid subcommand."), })
        {
            var length = console.Output.Length;
            console.EnterLine(line);
            await Polling.WaitFor(() => console.Output.AsSpan(length).Contains(expected, StringComparison.Ordinal));
        }

        console.EnterLine("exit");
        await run;
    }

    [Theory]
    [InlineData("Merger")]
    [InlineData("RelayMerger")]
    [InlineData("Linker")]
    [InlineData("Domain")]
    [InlineData("StoredDomain")]
    public async Task TheApplicationEndsIfThePasswordOfAKeyIsNotEntered(string user)
    {
        const string Code = "locked";
        this.DisableNtp();
        await this.Run(context => AddUnit<AuthorityUnit>(context)); // Saves the authority in the vault.

        this.options = user switch
        {
            "Merger" => this.options with { MergerCode = Code, },
            "RelayMerger" => this.options with { RelayMergerCode = Code, },
            "Linker" => this.options with { LinkerCode = Code, },
            _ => this.options with { Domain = TestDomain.Create("test", SeedKey.NewSignature(), Code).ToString(), },
        };

        if (user == "StoredDomain")
        {// The password is entered once, and the domain is saved.
            var first = new ScriptedUserInterfaceService("pass");
            await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => first));
            Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());
            this.options = this.options with { Domain = string.Empty, };
        }

        var ui = new ScriptedUserInterfaceService(); // Terminates the password prompt.
        var context = await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => ui));
        Assert.Equal(1, ui.PasswordRequests);
        Assert.Contains(HashedString.Get(Hashed.Authority.NotAvailable, Code), ui.Lines);
        Assert.EndsWith("Aborted", this.ReadLog().TrimEnd());

        var vault = context.ServiceProvider.GetRequiredService<VaultControl>().Root;
        Assert.Equal([AuthorityControl.VaultPrefix + Code], vault.GetNames().Where(x => x.Contains(Code))); // No new key has been created.
    }

    [Fact]
    public async Task ADomainWithAnIncompleteCertificateDoesNotPreventTheStartup()
    {// At present. It is not decided whether an invalid domain of the option stops the startup.
        this.DisableNtp();
        this.options = this.options with { Domain = "{Name=\"incomplete\", CertificateProof={SignedMics=1, ValiditySeconds=60, NetNode=null}}", };
        await this.Run(_ => { });
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());

        this.options = this.options with { Domain = string.Empty, }; // The domain has not been saved.
        await this.Run(_ => { });
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());
        Assert.DoesNotContain("Aborted", this.ReadLog());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheKeysAreDerivedFromTheMasterKey(bool setAfterTheBuild)
    {
        var masterKey = MasterKey.New();
        this.options.MasterKey = setAfterTheBuild ? string.Empty : masterKey.ConvertToString();
        var product = this.Build(context => AddUnit<CanceledUnit>(context));
        var options = product.Context.ServiceProvider.GetRequiredService<LpBase>().Options;
        Assert.Equal(setAfterTheBuild, string.IsNullOrEmpty(options.MergerCode));
        options.MasterKey = masterKey.ConvertToString();
        await this.Run(product);

        Assert.Equal(SeedKeyOf(MasterKey.Kind.Node).UnsafeToString(), options.NodeSecretKey);
        Assert.Equal(SeedKeyOf(MasterKey.Kind.Merger), product.Context.ServiceProvider.GetRequiredService<Merger>().SeedKey);
        Assert.Equal(SeedKeyOf(MasterKey.Kind.RelayMerger), product.Context.ServiceProvider.GetRequiredService<RelayMerger>().SeedKey);
        Assert.Equal(SeedKeyOf(MasterKey.Kind.Linker), product.Context.ServiceProvider.GetRequiredService<Linker>().SeedKey);
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.InvalidMasterKey), this.ReadLog());

        SeedKey SeedKeyOf(MasterKey.Kind kind) => masterKey.CreateSeedKey(kind).SeedKey;
    }

    [Fact]
    public async Task AnInvalidMasterKeyIsReported()
    {
        this.options.MasterKey = "invalid";
        await this.Run(context => AddUnit<CanceledUnit>(context));
        Assert.Contains(HashedString.Get(Hashed.Error.InvalidMasterKey), this.ReadLog());
    }

    [Fact]
    public async Task ANewKeyIsAnnouncedOnce()
    {
        this.options = this.options with { MergerCode = "my-merger", RelayMergerCode = "my-relay", };
        string[] names = ["my-merger", "my-relay", this.options.RelayPeerPrivault, this.options.ContentPeerPrivault];

        var ui = new ScriptedUserInterfaceService();
        await this.Prepare(ui);
        Assert.Equal(names.Select(x => HashedString.Get(Hashed.Merger.NoPrivateKey, x)), ui.Lines.Where(x => names.Any(x.Contains)));

        ui = new ScriptedUserInterfaceService();
        await this.Prepare(ui);
        Assert.DoesNotContain(ui.Lines, x => names.Any(x.Contains));
    }

    [Theory]
    [InlineData(nameof(LpOptions.MergerCode))]
    [InlineData(nameof(LpOptions.RelayMergerCode))]
    [InlineData(nameof(LpOptions.RelayPeerPrivault))]
    [InlineData(nameof(LpOptions.ContentPeerPrivault))]
    public async Task ANewKeyDoesNotReplaceAnotherItem(string option)
    {
        const string Authority = AuthorityControl.VaultPrefix + "locked";
        this.DisableNtp();
        var context = await this.Run(context =>
        {
            AddUnit<AuthorityUnit>(context);
            AddUnit<CanceledUnit>(context);
        });

        var vaultControl = await LoadVault(context);
        vaultControl.Root.AddByteArray("important", [1, 2, 3]);
        await vaultControl.SaveAsync();

        foreach (var name in new[] { "important", Authority, })
        {
            this.SetCode(option, name);
            var ui = new ScriptedUserInterfaceService();
            context = await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => ui));
            Assert.EndsWith("Aborted", this.ReadLog().TrimEnd());
            Assert.Contains(HashedString.Get(Hashed.Vault.NoRestore, name), ui.Lines);
        }

        var vault = (await LoadVault(context)).Root;
        Assert.True(vault.TryGetByteArray("important", out var data, out _));
        Assert.Equal(new byte[] { 1, 2, 3, }, data);
        Assert.True(vault.TryGetVault(Authority, "pass", out _, out _));
    }

    [Theory]
    [InlineData(nameof(LpOptions.MergerCode), " !!!")] // SeedKey.TryParse ignores the space.
    [InlineData(nameof(LpOptions.RelayMergerCode), "!!")]
    [InlineData(nameof(LpOptions.RelayPeerPrivault), "1!!")]
    [InlineData(nameof(LpOptions.ContentPeerPrivault), "")]
    public async Task AMistypedPrivateKeyIsNotUsedAsAName(string option, string openBracket)
    {
        var text = SeedKey.NewSignature().UnsafeToString();
        var mistyped = $"{openBracket}{text[3..10]}{(text[10] == 'A' ? 'B' : 'A')}{text[11..]}";
        Assert.False(SeedKey.TryParse(mistyped, out _));
        this.SetCode(option, mistyped);
        this.DisableNtp();
        var ui = new ScriptedUserInterfaceService();
        var context = await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => ui));

        var log = this.ReadLog();
        Assert.EndsWith("Aborted", log.TrimEnd());
        Assert.Contains(HashedString.Get(Hashed.Error.Parse, option), ui.Lines);
        Assert.DoesNotContain(mistyped.Trim(), log);
        Assert.DoesNotContain(ui.Lines, x => x.Contains(mistyped.Trim()));
        Assert.DoesNotContain((await LoadVault(context)).Root.GetNames(), x => x.Contains(mistyped.Trim()));
    }

    [Fact]
    public async Task TheKeysAreSavedBeforeTheServicesStart()
    {
        VaultReaderUnit.Vault = default;
        this.options = this.options with { MergerCode = "my-merger", };
        var context = await this.Run(context => AddUnit<VaultReaderUnit>(context));

        Assert.NotNull(VaultReaderUnit.Vault);
        Assert.True(VaultReaderUnit.Vault.TryGetObject<SeedKey>("my-merger", out var mergerKey, out _));
        Assert.Equal(context.ServiceProvider.GetRequiredService<Merger>().SeedKey, mergerKey);
        Assert.True(VaultReaderUnit.Vault.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var nodeKey, out _));
        Assert.Equal(context.ServiceProvider.GetRequiredService<NetBase>().NodeSeedKey, nodeKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANodeKeyReplacedByTheUserIsKept(bool specified)
    {
        this.DisableNtp();
        await this.Prepare(new ScriptedUserInterfaceService()); // Creates the node key.
        if (specified)
        {
            this.options.NodeSecretKey = SeedKey.NewEncryption().UnsafeToString();
        }

        NodeKeyUnit.NewKey = SeedKey.NewEncryption();
        var context = await this.Run(context => AddUnit<NodeKeyUnit>(context));
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());
        Assert.True((await LoadVault(context)).Root.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var nodeKey, out _));
        Assert.Equal(NodeKeyUnit.NewKey, nodeKey);
    }

    [Fact]
    public async Task ASpecifiedNodeKeyIsSaved()
    {// At present. It is not decided whether the key of an option may replace the stored key.
        await this.Prepare(new ScriptedUserInterfaceService()); // Creates another node key.
        var seedKey = SeedKey.NewEncryption();
        this.options.NodeSecretKey = seedKey.UnsafeToString();
        await this.Prepare(new ScriptedUserInterfaceService());

        this.options = this.options with { NodeSecretKey = string.Empty, };
        var context = await this.Prepare(new ScriptedUserInterfaceService());
        Assert.Equal(seedKey, context.ServiceProvider.GetRequiredService<NetBase>().NodeSeedKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANodeKeyThatIsAlreadySavedDoesNotChangeTheVault(bool derived)
    {// The salt is random, so the file is only equal if it has not been written again.
        this.DisableNtp();
        this.options = derived
            ? this.options with { MasterKey = MasterKey.New().ConvertToString(), }
            : this.options with { NodeSecretKey = SeedKey.NewEncryption().UnsafeToString(), };
        var vaultPath = Path.Combine(this.options.DataDirectory, VaultControl.Filename);
        await this.Prepare(new ScriptedUserInterfaceService());
        var vault = await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken);

        var context = await this.Run(context => { });
        Assert.EndsWith("Terminated", this.ReadLog().TrimEnd());
        Assert.Equal(vault, await File.ReadAllBytesAsync(vaultPath, TestContext.Current.CancellationToken));
        Assert.True((await LoadVault(context)).Root.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var nodeKey, out _));
        Assert.Equal(context.ServiceProvider.GetRequiredService<NetBase>().NodeSeedKey, nodeKey);
    }

    [Fact]
    public async Task AMissingNodeKeyIsReportedAndCreatedAgain()
    {
        var message = HashedString.Get(Hashed.Vault.NoData, NetConstants.NodeSecretKeyName);
        var ui = new ScriptedUserInterfaceService();
        var vaultControl = await LoadVault(await this.Prepare(ui));
        Assert.DoesNotContain(message, ui.Lines); // A new vault never has a key.
        Assert.True(vaultControl.Root.Remove(NetConstants.NodeSecretKeyName));
        await vaultControl.SaveAsync();

        ui = new ScriptedUserInterfaceService();
        var context = await this.Prepare(ui);
        Assert.Contains(message, ui.Lines);
        Assert.True((await LoadVault(context)).Root.TryGetObject<SeedKey>(NetConstants.NodeSecretKeyName, out var nodeKey, out _));
        Assert.Equal(context.ServiceProvider.GetRequiredService<NetBase>().NodeSeedKey, nodeKey);
    }

    [Fact]
    public async Task AnUnreadableNodeKeyIsNotReplaced()
    {
        this.DisableNtp();
        var vaultControl = await LoadVault(await this.Prepare(new ScriptedUserInterfaceService()));
        vaultControl.Root.AddByteArray(NetConstants.NodeSecretKeyName, [1, 2, 3]);
        await vaultControl.SaveAsync();

        var ui = new ScriptedUserInterfaceService();
        var context = await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => ui));
        Assert.EndsWith("Aborted", this.ReadLog().TrimEnd());
        Assert.Contains(HashedString.Get(Hashed.Vault.NoRestore, NetConstants.NodeSecretKeyName), ui.Lines);
        Assert.True((await LoadVault(context)).Root.TryGetByteArray(NetConstants.NodeSecretKeyName, out var data, out _));
        Assert.Equal(new byte[] { 1, 2, 3, }, data);
    }

    [Theory]
    [InlineData(nameof(IUnitPersistable.LoadAsync))]
    [InlineData(nameof(IUnitPersistable.SaveAsync))]
    public async Task TheProcessEndsAfterAFailureOfTheData(string method)
    {// Run() also checks that the independent groups (e.g. CrystalData) have terminated.
        this.DisableNtp();
        PersistenceFailureUnit.Method = method;
        await this.Run(context => AddUnit<PersistenceFailureUnit>(context));

        var log = this.ReadLog();
        Assert.Contains("The reason of the failure", log);
        Assert.Contains(method == nameof(IUnitPersistable.LoadAsync) ? "Aborted" : "Terminated", log);
        Assert.Equal(method == nameof(IUnitPersistable.SaveAsync), File.Exists(Path.Combine(this.options.DataDirectory, "CrystalData.Supplement.Rip"))); // The other data is saved.
    }

    [Fact]
    public async Task TheMachinesHaveStoppedWhenTheDataIsSaved()
    {
        this.DisableNtp();
        await this.Run(context =>
        {
            context.AddTransient<SlowMachine>();
            AddUnit<SlowMachineUnit>(context);
        });

        Assert.Equal(1, SlowMachineUnit.CompletedRunsWhenSaving);
        var log = this.ReadLog();
        Assert.Contains("Terminated", log);
        Assert.DoesNotContain(HashedString.Get(Hashed.Error.MachineNotStopped), log);
        Assert.DoesNotContain($" {nameof(NtpCorrection)}]", log); // No access to the NTP servers
    }

    [Fact]
    public async Task TheDataIsSavedAlthoughAMachineDoesNotStop()
    {// The machine only ends when the data is saved, so a shutdown that waits for it does not end.
        this.DisableNtp();
        await this.Run(context => AddUnit<StuckMachineUnit>(context)); // Ends after the lifespan.

        Assert.True(StuckMachineUnit.HasSaved);
        var log = this.ReadLog();
        Assert.Contains(HashedString.Get(Hashed.Error.MachineNotStopped), log);
        Assert.EndsWith("Terminated", log.TrimEnd());
    }

    [Fact]
    public async Task TheCreditsOfTheMergersAreKept()
    {
        this.DisableNtp();
        this.options = this.options with { MergerCode = "my-merger", RelayMergerCode = "my-relay-merger", };
        var context = await this.Run(context => AddUnit<CreditUnit>(context));
        Assert.Equal([(T3csResult.Success, true, true), (T3csResult.Success, true, true)], context.ServiceProvider.GetRequiredService<CreditUnit>().Results);

        context = await this.Run(context => AddUnit<CreditUnit>(context));
        Assert.Equal([(T3csResult.AlreadyExists, false, true), (T3csResult.AlreadyExists, false, true)], context.ServiceProvider.GetRequiredService<CreditUnit>().Results);

        // A request that arrives after the data has been saved does not create a credit.
        var merger = context.ServiceProvider.GetRequiredService<Merger>();
        var creditIdentity = new CreditIdentity(default, merger.PublicKey, [merger.PublicKey]);
        Assert.Equal(T3csResult.UnknownError, await merger.CreateCredit(creditIdentity));
        Assert.Equal((null, false), await merger.GetOrCreateCredit(creditIdentity));
    }

    [Fact]
    public async Task TheMachineOfADomainIsCreatedAfterItsData()
    {// A machine that runs before the data exists terminates, and the domain has no machine.
        this.DisableNtp();
        var seedKey = SeedKey.NewSignature();
        this.options = this.options with { Domain = TestDomain.Create("test", seedKey, seedKey.UnsafeToString()).ToString(), };
        var numberOfDomains = new List<int>();
        await this.Run(context => context.Services.AddTransient<DomainMachine>(x =>
        {
            numberOfDomains.Add(x.GetRequiredService<DomainControl>().DomainDataArray.Length);
            return ActivatorUtilities.CreateInstance<DomainMachine>(x);
        }));

        Assert.Equal([1], numberOfDomains);
    }

    [Fact]
    public async Task ACanceledStartupIsNotReportedAsAnError()
    {
        this.options.VaultPass = string.Empty;
        await this.Run(context => context.Services.AddScoped<IUserInterfaceService>(x => new ScriptedUserInterfaceService())); // Terminates the password prompt.
        Assert.Empty(this.ReadLog());
    }

    private static void AddUnit<TUnit>(IUnitConfigurationContext context)
        where TUnit : UnitBase
    {
        context.AddSingleton<TUnit>();
        context.RegisterInstanceCreation<TUnit>();
    }

    private static async Task<VaultControl> LoadVault(UnitContext context)
    {// Reads the file, as the next start does.
        var vaultControl = ActivatorUtilities.CreateInstance<VaultControl>(context.ServiceProvider);
        await vaultControl.LoadAsync();
        Assert.False(vaultControl.NewlyCreated);
        return vaultControl;
    }

    private LpUnit.Product Build(Action<IUnitConfigurationContext> configure)
        => TestUnit.CreateBuilder(this.options).Configure(configure).Build();

    private Task<UnitContext> Run(Action<IUnitConfigurationContext> configure)
        => this.Run(this.Build(configure));

    private void SetCode(string option, string code)
        => this.options = option switch
        {
            nameof(LpOptions.MergerCode) => this.options with { MergerCode = code, },
            nameof(LpOptions.RelayMergerCode) => this.options with { RelayMergerCode = code, },
            nameof(LpOptions.RelayPeerPrivault) => this.options with { RelayPeerPrivault = code, },
            nameof(LpOptions.ContentPeerPrivault) => this.options with { ContentPeerPrivault = code, },
            _ => throw new ArgumentOutOfRangeException(nameof(option)),
        };

    private Task<UnitContext> Prepare(IUserInterfaceService userInterfaceService)
        => this.Run(context =>
        {
            context.Services.AddScoped<IUserInterfaceService>(x => userInterfaceService);
            AddUnit<CanceledUnit>(context);
        });

    private async Task<UnitContext> Run(LpUnit.Product product)
    {
        await product.Run(this.options).WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.True(await product.Context.ExecutionRoot.WaitForTerminationAsync(Timeout, TerminationOptions.IncludeIndependent, TestContext.Current.CancellationToken));
        return product.Context;
    }

    private void DisableNtp()
    {// NtpMachine does not access the servers if the clock has been corrected recently: LastCorrectedMics, timeoffsets, their count, and the mean offset.
        Directory.CreateDirectory(this.options.DataDirectory);
        File.WriteAllText(Path.Combine(this.options.DataDirectory, NtpCorrection.Filename), $"{Mics.GetUtcNow()}, null, 1, 0");
    }

    private string ReadLog()
        => TestUnit.ReadLog(this.options.DataDirectory);

    private class PrepareFailureUnit : UnitBase, IUnitPreparable
    {
        public PrepareFailureUnit(UnitContext context)
            : base(context)
        {
        }

        async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The reason of the failure");
    }

    private class CanceledUnit : UnitBase, IUnitPreparable
    {// Ends the startup after the keys have been prepared. The vault is saved.
        public CanceledUnit(UnitContext context)
            : base(context)
        {
        }

        async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => throw new PanicException();
    }

    [SimpleCommand("failing-command")]
    private class FailingCommand : ISimpleCommand
    {
        async Task ISimpleCommand.Execute(string[] args, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The reason of the failure");
    }

    [SimpleCommand("waiting-command")]
    private class WaitingCommand : ISimpleCommand
    {// Runs until it is canceled.
        public static int NumberOfRuns { get; private set; }

        async Task ISimpleCommand.Execute(string[] args, CancellationToken cancellationToken)
        {
            NumberOfRuns++;
            await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
        }
    }

    private class RefusingQuery : ICrystalDataQuery
    {// The user refuses to continue without the data.
        public CrystalResult? Result { get; private set; }

        async Task<AbortOrContinue> ICrystalDataQuery.FailedToLoad(FileConfiguration configuration, CrystalResult result)
        {
            this.Result = result;
            return AbortOrContinue.Abort;
        }

        async Task<YesOrNo> ICrystalDataQuery.LoadBackup(string path)
            => YesOrNo.No;
    }

    private class StartFailureUnit : UnitBase, IUnitExecutable, IUnitPersistable
    {
        public StartFailureUnit(UnitContext context)
            : base(context)
        {
        }

        public static bool HasSaved { get; private set; }

        async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => throw new InvalidOperationException("The reason of the failure");

        async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => HasSaved = true;
    }

    private class AuthorityUnit : UnitBase, IUnitPreparable
    {
        private readonly AuthorityControl authorityControl;

        public AuthorityUnit(UnitContext context, AuthorityControl authorityControl)
            : base(context)
        {
            this.authorityControl = authorityControl;
        }

        async Task IUnitPreparable.PrepareAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => this.authorityControl.NewAuthority("locked", "pass", new Authority(new byte[32], AuthorityLifecycle.Duration, Mics.FromMinutes(10)));
    }

    private class VaultReaderUnit : UnitBase, IUnitPersistable
    {// Reads the vault file when the other units load their data, which is before they start, and then ends the startup.
        public VaultReaderUnit(UnitContext context)
            : base(context)
        {
        }

        public static Vault? Vault { get; set; }

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            Vault = (await LoadVault(unitContext)).Root;
            throw new PanicException();
        }

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }
    }

    private class NodeKeyUnit : UnitBase, IUnitPersistable
    {// Replaces the node key as remove-vault and new-vault do, while the unit is running.
        private readonly VaultControl vaultControl;

        public NodeKeyUnit(UnitContext context, VaultControl vaultControl)
            : base(context)
        {
            this.vaultControl = vaultControl;
        }

        public static SeedKey NewKey { get; set; } = SeedKey.Invalid;

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            Assert.True(this.vaultControl.Root.Remove(NetConstants.NodeSecretKeyName));
            Assert.True(this.vaultControl.Root.TryAddObject(NetConstants.NodeSecretKeyName, NewKey, out _));
        }

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }
    }

    private class CreditUnit : UnitBase, IUnitExecutable
    {// Creates a credit of each kind if it does not exist, and then terminates the application.
        private static readonly SignaturePublicKey Owner = SeedKey.NewSignature().GetSignaturePublicKey();

        private readonly ExecutionRoot root;
        private readonly Merger[] mergers;

        public CreditUnit(UnitContext context, ExecutionRoot root, Merger merger, RelayMerger relayMerger)
            : base(context)
        {
            this.root = root;
            this.mergers = [merger, relayMerger];
        }

        public List<(T3csResult EquityCredit, bool FullCreditCreated, bool OwnerFound)> Results { get; } = new();

        async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            foreach (var x in this.mergers)
            {
                var creditIdentity = new CreditIdentity(default, Owner, [x.PublicKey]);
                var result = await x.CreateCredit(creditIdentity);
                Assert.Equal(creditIdentity, (await x.GetEquityCredit(creditIdentity.ToCredit()!))?.CreditIdentity);

                var (fullCredit, created) = await x.GetOrCreateCredit(creditIdentity);
                if (created)
                {
                    TestCredit.SetOwner(fullCredit!, Owner);
                }

                this.Results.Add((result, created, (await fullCredit!.Owners.TryGet())?.TryGet(Owner) is not null));
            }

            this.root.RequestTermination();
        }

        async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }
    }

    private class PersistenceFailureUnit : UnitBase, IUnitPersistable
    {
        public PersistenceFailureUnit(UnitContext context)
            : base(context)
        {
        }

        public static string Method { get; set; } = string.Empty;

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => Fail(nameof(IUnitPersistable.LoadAsync));

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => Fail(nameof(IUnitPersistable.SaveAsync));

        private static void Fail(string method)
        {
            if (method == Method)
            {
                throw new InvalidOperationException("The reason of the failure");
            }
        }
    }

    private class SlowMachineUnit : UnitBase, IUnitExecutable, IUnitPersistable
    {
        private readonly BigMachine bigMachine;

        public SlowMachineUnit(UnitContext context, BigMachine bigMachine)
            : base(context)
        {
            this.bigMachine = bigMachine;
        }

        public static int CompletedRunsWhenSaving { get; private set; } = -1;

        async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            _ = this.bigMachine.ManualControl.GetOrCreate<SlowMachine>().RunAsync();
            await SlowMachine.Started.WaitAsync(Timeout, cancellationToken);
        }

        async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
            => CompletedRunsWhenSaving = SlowMachine.CompletedRuns;
    }

    private class StuckMachineUnit : UnitBase, IUnitExecutable, IUnitPersistable
    {
        private readonly BigMachine bigMachine;

        public StuckMachineUnit(UnitContext context, BigMachine bigMachine)
            : base(context)
        {
            this.bigMachine = bigMachine;
        }

        public static bool HasSaved { get; private set; }

        async Task IUnitExecutable.StartAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            _ = this.bigMachine.ManualControl.GetOrCreate<StuckMachine>().RunAsync();
            await StuckMachine.Started.WaitAsync(Timeout, cancellationToken);
        }

        async Task IUnitExecutable.StopAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitExecutable.TerminateAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.LoadAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
        }

        async Task IUnitPersistable.SaveAsync(UnitContext unitContext, CancellationToken cancellationToken)
        {
            HasSaved = true;
            StuckMachine.End();
        }
    }
}

/// <summary>
/// A machine that ignores the request to stop until <see cref="End"/> is called. Used by <see cref="ProductRunTest"/>.
/// </summary>
[MachineObject]
public partial class StuckMachine : Machine
{// Ignores the request to stop until End() is called.
    private static readonly TaskCompletionSource StartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly TaskCompletionSource EndSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Task Started => StartedSource.Task;

    public static void End()
        => EndSource.TrySetResult();

    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
    {
        StartedSource.TrySetResult();
        await EndSource.Task;
        return StateResult.Terminate;
    }
}

/// <summary>
/// Terminates the application, and needs one more second to finish its own work. Used by <see cref="ProductRunTest"/>.<br/>
/// <see cref="Started"/> is completed only once in the process, and <see cref="CompletedRuns"/> counts all runs in it.
/// </summary>
[MachineObject(UseServiceProvider = true)]
public partial class SlowMachine : Machine
{// Terminates the application, but needs some time to finish its own work.
    private static readonly TaskCompletionSource StartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly ExecutionRoot root;

    public SlowMachine(ExecutionRoot root)
    {
        this.root = root;
    }

    public static Task Started => StartedSource.Task;

    public static int CompletedRuns { get; private set; }

    [StateMethod(0)]
    protected async Task<StateResult> Initial(StateParameter parameter)
    {
        StartedSource.TrySetResult();
        await Task.Delay(500, CancellationToken.None); // The application is starting.
        this.root.RequestTermination();
        await Task.Delay(1_000, CancellationToken.None);
        CompletedRuns++;
        return StateResult.Terminate;
    }
}
