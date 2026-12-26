# Language

- Write documentation, code, comments and commit messages in concise, clear English.
- Design documents may be written in any language.
- Text shown to users goes in `Lp/Misc/Strings/strings-en.tinyhand` and `strings-ja.tinyhand`, not in code. Update both files together.

# Coding Rules

- **Fix causes, not symptoms.** Before fixing a defect, look for every path that shares the same decision, and fix them together in the component that owns it. A second fix for a related symptom means the cause was missed.
- **Signs of a symptom fix** (stop and analyze again): a special case for one form; a `bool` or optional parameter that steers a function; a second copy of a rule; a chain of fallbacks; a catch-all or silent default that hides a failure.
- **Share by meaning.** Share code when the meaning and the contract are the same. Code that only looks similar stays separate.
- **Separate commits.** Commit a restructuring that keeps behavior first, then the behavior change. Remove what a change makes redundant in the same unit of work.
- **Keep commented-out code** unless its removal is requested. It records designs in progress.
- **Follow the existing style.** `.editorconfig` and StyleCop define it; builds should have no warnings. Use `this.`, file-scoped namespaces, `#region FieldAndProperty`, and a short comment after an opening brace where it explains the branch (`{// Canceled`).
- **Never invent a specification.** If the intended behavior is unclear or contradictory, report it and ask.

Ask for approval before changing any of the following, and explain the effect on compatibility:

- Serialized data: `[Key]` numbers, `[TinyhandUnion]` numbers, signature `Level`s, file names.
- Signing, verification, key derivation and encryption.
- Network service interfaces (`INetService`) and their messages.
- `LpConstants`, which must never change.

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

# Verification

- Run the related tests while working, and all tests before finishing. Documentation changes need no build.
- A defect fix adds a regression test that fails before the fix and passes after it. If a test is not possible, say so and describe how the fix was checked.
- Never weaken a test to make it pass.
- `LpFixture` does not prepare `CrystalControl`, so `DomainControl` and most machines cannot be resolved in unit tests. Check startup, shutdown and console input by running `LpConsole`.
- Report what was verified and what was not.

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
| `docs` | [ARCHITECTURE](docs/ARCHITECTURE.md) and review reports. The latest `code-review-*.md` lists known issues that wait for a decision. |

Lp is built on libraries by the same author: Arc.Unit (dependency injection, lifecycle, logging), Arc.Threading (execution and termination), Tinyhand (serialization), ValueLink (linked collections, integrity), CrystalData (persistence), Netsphere (network, keys), BigMachines (state machines), SimpleCommandLine and SimplePrompt (console). Tinyhand, ValueLink, BigMachines and Netsphere generate code at build time; `partial` types depend on it.

Read [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) before changing startup, shutdown or the value model. It describes the startup order and the terms (Credit, Proof, Linkage, Merger, Vault and others).
