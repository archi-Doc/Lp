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
- `LpFixture` does not prepare `CrystalControl`, so `DomainControl` and most machines cannot be resolved in unit tests. Check startup, shutdown and console input by running `LpConsole`.
- Report what was verified and what was not.

# Agents

- Assign each new review to a new, independent agent.
- Where possible, give the later fixes, reimplementation and re-reviews to the agents that did the original work.
- Work only on the difference; do not start over. Avoid duplicate and unnecessary work.
- After a reviewer rejects the work twice, do not patch the symptom again: consider whether the root cause can be fixed one level up. After a third rejection, fix the issue if it is minor; if it is blocking, contact the owner and ask for a decision.
- When asking the owner for a decision, do not offer a list of options (A, B, C). Work out the best approach yourself and ask whether you may proceed with it.
- You may change SPEC without asking the owner when the change resolves an ambiguity, or is required to implement a feature that has already been decided.

# Documents

| Document | Question it answers | Decided by | Updated when |
| --- | --- | --- | --- |
| `AGENTS.md` | How to work | Owner | The policy changes |
| [docs/GUIDE.md](docs/GUIDE.md) | Where things are, and how to build, test and run | AI may update it | The structure or a command changes |
| [docs/SPEC.md](docs/SPEC.md) | What is correct | Owner | A specification is decided |

Read GUIDE before building, testing or running the program, and SPEC before changing the value model.
