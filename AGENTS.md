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

# Verification

- Run the related tests while working, and all tests before finishing. Documentation changes need no build.
- A defect fix adds a regression test that fails before the fix and passes after it. If a test is not possible, say so and describe how the fix was checked.
- Never weaken a test to make it pass.
- `LpFixture` loads the persistent data in a temporary directory, so services that depend on it (`DomainControl`, the machines) can be resolved in unit tests. It does not start the unit: the network is inactive and the machines do not run. Check startup, shutdown and console input by running `LpConsole`.
- Report what was verified and what was not.

# Agents

- Assign each unit’s first review to a new agent who took no part in its design or implementation. Where possible, return fixes and re-reviews to the original implementers and reviewers.
- After the first round, work only on the difference. Never start over or repeat a check on unchanged inputs. Check the whole unit once, before landing.
- After a second rejection, stop patching the symptom and look for the cause one level up. After a third rejection, put the unit on hold, ask the owner for a decision and continue with other work.
- Present one proposal to the owner. Choose the best approach, show what changes with a short program, explain the cost and ask whether you may proceed. Do not offer a list of options.
- You may change SPEC without prior approval to resolve an ambiguity or implement an approved feature. Always ask first if the change would reject a currently accepted, valid program. Independent review remains mandatory.

# Documents

| Document | Question it answers | Decided by | Updated when |
| --- | --- | --- | --- |
| `AGENTS.md` | How to work | Owner | The policy changes |
| [docs/GUIDE.md](docs/GUIDE.md) | Where things are, and how to build, test and run | AI may update it | The structure or a command changes |
| [docs/SPEC.md](docs/SPEC.md) | What is correct | Owner | A specification is decided |

Read GUIDE before building, testing or running the program, and SPEC before changing the value model.
