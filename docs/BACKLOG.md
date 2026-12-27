# Backlog

Known issues that are not fixed yet. Collected from the review reports in [reviews](reviews) and compared with the code on 2026-12-27.

- **Needs decision**: do not fix these without the owner's decision. The fix would define a specification, or change a data format or a network contract.
- **Ready**: the correct behavior is clear. These can be started without a decision.
- Before reporting an issue, check that it is not listed here. Give a new issue the next number that is not used in either file.
- When an item is resolved, move it to [BACKLOG-DONE.md](BACKLOG-DONE.md) in the same unit of work, so that this file contains only open items.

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
| B18 | Remote console: a canceled `ReadLine` or `ReadPassword` returns an empty string as a success, and a canceled or failed `ReadYesNo` call returns the default value `Success` (Yes). Only `interactive-test` asks a Yes/No question remotely at present. | The network contract for canceled and failed input. |
| B19 | Singleton services (`LpService`, `AuthorityControl`) ask for a password and report errors on the server console even when the command is remote. | Which console asks for a password. |
| B29 | If `MergerCode` names an authority and its password is not entered at startup, `LpUnit.PrepareMerger` creates a new key, saves it in the vault under the same name and starts the merger with it. | Whether the merger stays disabled (as the linker does), or the startup ends. |

# Ready

| ID | Issue |
| --- | --- |
| B28 | Not tested: the stored domains in `DomainControl.Prepare`, `DomainServiceAgent`, `DomainRadiant`, and the node exchange of `NodeControlMachine`. The latter only accepts nodes with both an IPv4 and an IPv6 address, which the loopback client of `LpNetworkFixture` does not have. |
