# Commands

Run from the repository root. The .NET 11 SDK is required.

```powershell
# Build
dotnet build Lp.slnx -c Release

# Verify before landing on main: build without warnings, all tests, start and stop of LpConsole
./scripts/Test-Landing.ps1

# Test (all)
dotnet test --project xUnitTest/xUnitTest.csproj -c Release

# Test (one class)
dotnet test --project xUnitTest/xUnitTest.csproj -c Release --filter-class "*VaultControlTest"

# Run with a disposable data directory; exits after 10 seconds
dotnet run --project LpConsole --no-launch-profile -- -DataDirectory artifacts/run -VaultPass test -Lifespan 10
```

- Without `-VaultPass`, the program asks for the vault password. Ctrl+C exits. Options are defined in `Lp/Misc/Lp/LpOptions.cs`.
- Keep `--no-launch-profile`: the local `launchSettings.json` may contain real keys. Options such as `MasterKey` are also read from environment variables and `lpargs`; clear them for tests.
- Never run against a real data directory or vault, and never write real keys or passwords to files, logs or command lines.
- `artifacts/` is ignored by Git; use it for temporary output. `Test-Landing.ps1` writes the output of each step to `artifacts/landing`.
- CI also treats warnings as errors.

# Structure

| Path | Contents |
| --- | --- |
| `Lp` | The library. `LpUnit.cs` configures the services and controls startup and shutdown. |
| `Lp/T3cs` | The value model: `Base` (primitives, identities, proofs, evidence, linkages), `Credit`, `Credential`, `Domain`, `Fee`. |
| `Lp/Merger`, `Lp/Linker`, `Lp/Relay` | The roles of a node, and their network services. |
| `Lp/Services` | Vault, Authority, MasterKey, Seedphrase, LpDogma and the user interface. |
| `Lp/Machines` | Periodic background work (BigMachines). |
| `Lp/NetServices` | General network services: basal, remote console, remote benchmark. |
| `Lp/SubCommands` | Console commands. |
| `Lp/Misc` | Options, constants, logging, helpers and strings. |
| `Lp/Obsolete` | Old code. Do not extend it. |
| `LpConsole` | The console application. |
| `scripts` | `Test-Landing.ps1` (verification before landing) and `Measure-Coverage.ps1`. |
| `xUnitTest`, `Benchmark`, `Playground` | Unit tests, benchmarks and experiments. |
| `docs` | This guide, the [specification](SPEC.md), the [backlog](BACKLOG.md) of known issues, the [resolved items](BACKLOG-DONE.md), and past review reports in [reviews](reviews). |

Lp is built on libraries by the same author: Arc.Unit (dependency injection, lifecycle, logging), Arc.Threading (execution and termination), Tinyhand (serialization), ValueLink (linked collections, integrity), CrystalData (persistence), Netsphere (network, keys), BigMachines (state machines), SimpleCommandLine and SimplePrompt (console). Tinyhand, ValueLink, BigMachines and Netsphere generate code at build time; `partial` types depend on it.

To check how a library behaves:

- API documentation: `~/.nuget/packages/<library>/<version>/lib/<framework>/<library>.xml`. The versions are in `Lp/Lp.csproj`.
- Source: `https://github.com/archi-Doc/<library>`. On the owner's machine it is checked out at `../../archi-Doc/<library>`, relative to the main checkout. The checkout can differ from the package version; the exact commit is in the `.nuspec` file of the package.
- Generated code: it is not written to files, and any `Lp/Generated` directory is outdated. To read the current code, run the command below and look in `artifacts/generated`.

```powershell
dotnet build Lp/Lp.csproj -c Release --no-incremental -p:EmitCompilerGeneratedFiles=true -p:CompilerGeneratedFilesOutputPath=../artifacts/generated
```

# Tests

| Class | Use it for |
| --- | --- |
| `LpFixture` | Services that depend on the persistent data. The network is inactive and the machines do not run; a test can run a machine with `RunAsync()`. |
| `LpNetworkFixture` | Network services. A second node connects to the unit through the loopback address, with ports assigned by the operating system. |
| `TestUnit` | A unit with other options or services, for example to run the whole startup and shutdown (`ProductRunTest`). It never reads the environment variables of the developer. |
| `ScriptedUserInterfaceService`, `TestConsole` | Input and output: the first answers the prompts of a command, the second is a console without a terminal. |

A test class that builds a unit needs `[Collection(LpFixtureCollection.Name)]`, because a unit sets process-wide states. The fixtures are class fixtures (`IClassFixture<LpFixture>`), so each class has its own vault and data.

# Startup and Shutdown

`LpUnit.Product.Run()` performs these steps in order:

1. Load the vault (`VaultControl`), which may ask for a password.
2. Load the persistent data (`CrystalControl.PrepareAndLoad`).
3. Create `LpUnit`, prepare the master key, merger, relay, linker, peer, domains and units, then save the vault with the new keys.
4. Load the units, start the services and machines, and run the console loop.
5. Stop the machines and the units, save the vault and data, and terminate.

- Do not resolve `LpUnit`, or any service that depends on persistent data, before step 2 completes; CrystalData throws an exception. Use `Product.LpUnit`, which is `null` until then.
- `ExecutionRoot.RequestTermination()` does not stop independent groups (logging, CrystalData). An early exit must terminate them too, or the process never ends.
