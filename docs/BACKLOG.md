# Backlog

Known issues that are not fixed yet. Collected from the review reports in [reviews](reviews) and compared with the code on 2026-12-27.

- **Needs decision**: do not fix these without the owner's decision. The fix would define a specification, or change a data format or a network contract.
- **Ready**: the correct behavior is clear. These can be started without a decision.
- Before reporting an issue, check that it is not listed here. Add new issues with the next free number; do not reuse numbers.
- Remove an item in the same unit of work that resolves it. Git keeps the history.

# Needs decision

## Covered by SPEC

The question is described in [SPEC.md](SPEC.md); this table only records the effect on the code.

| ID | SPEC | Issue |
| --- | --- | --- |
| B1 | 2.6 | The `CreditInformation` constructor discards its arguments. |
| B2 | 3.4 | `CertificateProof.Validate` does not validate the `MergedProof` that it contains. |
| B3 | 3.5 | `MergeableEvidence.Integrality` always rejects an update. |
| B4 | 3.6 | `TestLinkageProof`, which always validates, is registered in the production `Proof` union. |
| B5 | 4.5 | After `StripProof`, `ContractableEvidence.BaseProof` falls back to the proof of the other side, so verification fails if the two sides have different mergers. |
| B6 | 4.5 | `ContractableEvidence.IsPrimary` is not covered by the signature. With an empty or identifier-only contract, a signature copied from one side can be accepted for the other. |
| B7 | 4.7 | `EvolLinkage.Proof1` and `Proof2` cast to `LinkProof`, so an `EvolProof` throws an exception. |

## Credentials, credits and keys

| ID | Issue | To decide |
| --- | --- | --- |
| B8 | `CredentialProof` does not override `TryGetCredit`, so `CredentialNodes.TryAdd` always returns `false` and `AddCredentialEvidence` always returns `InvalidData`. `UnderlyingCredit` is never read. | How a credential is authorized, and whether `UnderlyingCredit` is that credit. |
| B9 | The keys of `CredentialProof` start from `ProofWithSigner.ReservedKeyCount`, but its base is `ProofWithPublicKey`. One key number is unused; this is harmless. | Whether to change the stored format. |
| B10 | `CryptoKey.decrypted` is included in normal serialization, and a received value is trusted as the decrypted result. This path is not used yet. | Whether it can be serialized at all. |
| B11 | `Merger.CreateCredit(CreateCreditParams)` returns a credit whose merger key is generated and discarded, so nobody holds it. Unfinished. | The procedure to create a credit on request. |
| B12 | `DomainData.DetermineRole` assigns `Root`, but never returns to another role. Unfinished. | The transitions between domain roles. |
| B13 | `Authority.GetSeedKey()` and `GetSeedKey(Credit.Default)` share a cache entry but derive different keys; the first call wins. No current caller passes a credit without mergers. | Whether a credit without mergers is rejected or has its own key. |

## Persistence, secrets and remote console

| ID | Issue | To decide |
| --- | --- | --- |
| B14 | `RequiredForLoading` has no effect on the configurations of Merger, RelayMerger and Linker, which are created after loading. A broken file is replaced by default values and overwritten by the next save. | Whether `Initialize` may become asynchronous (API change). |
| B15 | Remote command lines are written to the logs of both nodes. They can contain a private key (`-code`). | What to mask, and whether the log is an audit record. |
| B16 | `export options` writes `VaultPass`, `MasterKey` and the derived private keys as plain text. | Whether to exclude, encrypt or confirm them. |
| B17 | `DomainAssignment.ToString()` includes `Code`, which can be a private key. | Whether the text form is for display or for storage. |
| B18 | Remote console: a canceled `ReadLine` or `ReadPassword` returns an empty string as a success, and a failed `ReadYesNo` call returns the default value `Success` (Yes). | The network contract for canceled and failed input. |
| B19 | Singleton services (`LpService`, `AuthorityControl`) ask for a password on the server console even when the command is remote. | Which console asks for a password. |

# Ready

| ID | Issue |
| --- | --- |
| B20 | `LpFixture` does not prepare `CrystalControl`, so `DomainControl` and most machines cannot be resolved in unit tests. Fix this first: it makes B21 and many other changes testable. It needs an isolated data directory. |
| B21 | There are no tests for network connections, `RobustConnection`, `RemoteBenchControl`, `DomainControl` or the machines. |
| B22 | All tests in the `LpFixture` collection share one vault, and its state accumulates. |
| B23 | `LpUnit.Product.Run` catches startup exceptions without logging them. |
| B24 | BigMachines keep running while the data is saved at shutdown. |
| B25 | `AuthorityControl.GetAuthority` and the `ReadYesNo`/`ReadPassword` extension methods do not accept a `CancellationToken`, so the input remains after Ctrl+Q. |
| B26 | `ExportSubcommandOptions.Execute` catches every exception without reporting it, so a failed export looks like nothing happened. |
| B27 | `Identifier.GetStringLength()` (Netsphere) returns more than the actual length, so `CodeAndCredit.TryFormat` and similar methods can reject a sufficient buffer. Fix it in the library, not here. |
