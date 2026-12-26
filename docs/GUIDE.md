# Commands

Run from the repository root. The .NET 11 SDK is required.

```powershell
# Build
dotnet build Lp.slnx -c Release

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
- `artifacts/` is ignored by Git; use it for temporary output.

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
| `xUnitTest`, `Benchmark`, `Playground` | Unit tests, benchmarks and experiments. |
| `docs` | This guide, the [specification](SPEC.md) and review reports. The latest `code-review-*.md` lists known issues that wait for a decision. |

Lp is built on libraries by the same author: Arc.Unit (dependency injection, lifecycle, logging), Arc.Threading (execution and termination), Tinyhand (serialization), ValueLink (linked collections, integrity), CrystalData (persistence), Netsphere (network, keys), BigMachines (state machines), SimpleCommandLine and SimplePrompt (console). Tinyhand, ValueLink, BigMachines and Netsphere generate code at build time; `partial` types depend on it.

# Startup and Shutdown

`LpUnit.Product.Run()` performs these steps in order:

1. Load the vault (`VaultControl`), which may ask for a password.
2. Load the persistent data (`CrystalControl.PrepareAndLoad`).
3. Create `LpUnit`, then prepare the master key, merger, relay, linker, peer and domains.
4. Start the services and machines, and run the console loop.
5. Stop, save the vault and data, and terminate.

- Do not resolve `LpUnit`, or any service that depends on persistent data, before step 2 completes; CrystalData throws an exception. Use `Product.LpUnit`, which is `null` until then.
- `ExecutionRoot.RequestTermination()` does not stop independent groups (logging, CrystalData). An early exit must terminate them too, or the process never ends.
