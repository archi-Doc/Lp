# Backlog

Known issues that are not fixed yet. The rules for this file are in [AGENTS.md](../AGENTS.md#backlog); resolved items are in [BACKLOG-DONE.md](BACKLOG-DONE.md).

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
| B7 | 4.7 | `EvolLinkage.Proof1` and `Proof2` cast to `LinkProof`, so an `EvolProof` throws an exception. A hidden `Proof1` (`StripProof`) has the same effect: a collection that contains the linkage cannot be loaded. |
| B31 | 4.1, 4.5 | `Linkage.ValidateAndVerify` does not verify the signatures of the proofs in the linkage, so a linkage with a forged proof is accepted if the mergers and the linker signed it. |
| B32 | 4.2, 4.5 | After `StripProof`, no signature covers `Partial` and `Total` of the hidden side, or which side is empty. They can be changed in a signed linkage. A fix changes the signed bytes. |
| B33 | 2.7 | `TransferFee.CalculateFee` calculates with `double`: a fee can exceed the amount, and an overflow returns the minimum fee. |

## Credentials, credits and keys

| ID | Issue | To decide |
| --- | --- | --- |
| B8 | `CredentialProof` does not override `TryGetCredit`, so `CredentialNodes.TryAdd` always returns `false` and `AddCredentialEvidence` always returns `InvalidData`. `UnderlyingCredit` is never read. | How a credential is authorized, and whether `UnderlyingCredit` is that credit. |
| B9 | The keys of `CredentialProof` start from `ProofWithSigner.ReservedKeyCount`, but its base is `ProofWithPublicKey`. One key number is unused; this is harmless. | Whether to change the stored format. |
| B10 | `CryptoKey.decrypted` is included in normal serialization, and a received value is trusted as the decrypted result. This path is not used yet. | Whether it can be serialized at all. |
| B11 | `Merger.CreateCredit(CreateCreditParams)` returns a credit whose merger key is generated and discarded, so nobody holds it. Unfinished. | The procedure to create a credit on request. |
| B12 | `DomainData.DetermineRole` assigns `Root`, but never returns to another role. Unfinished. | The transitions between domain roles. |
| B13 | `Authority.GetSeedKey()` and `GetSeedKey(Credit.Default)` share a cache entry but derive different keys; the first call wins. No current caller passes a credit without mergers. | Whether a credit without mergers is rejected or has its own key. |
| B34 | `DomainControl` accepts a certificate with a wrong signature at startup and from the stored data; only `add-domain` verifies it. | Whether such a domain is rejected. |

## Persistence and secrets

| ID | Issue | To decide |
| --- | --- | --- |
| B14 | `RequiredForLoading` has no effect on the configurations of Merger, RelayMerger and Linker, which are created after loading. A broken file is replaced by default values and overwritten by the next save. | Whether `Initialize` may become asynchronous (API change). |
| B15 | Remote command lines are written to the logs of both nodes. They can contain a private key (`-code`). | What to mask, and whether the log is an audit record. |
| B16 | `export options` writes `VaultPass`, `MasterKey` and the derived private keys as plain text. | Whether to exclude, encrypt or confirm them. |
| B17 | `DomainAssignment.ToString()` includes `Code`, which can be a private key. | Whether the text form is for display or for storage. |
| B35 | A start with `NodeSecretKey` or `MasterKey` replaces the node key in the vault, so the original identity of the node is lost. | Whether the options import a key or apply only to this run. |
| B36 | A seed phrase in another case, or with an invisible character, gives another key without a warning. A `MasterKey` with one wrong character does the same, because it has no checksum. | Reject, normalize or warn. Keys created in this way must remain reachable. |
| B37 | `remotebench` sends the remote private key to every registered runner except the first. With `-Test`, any node can register, and can raise the limits of its connection. | Who may register, and which key a runner gets. |
| B38 | Two processes that share one vault (`VaultPath`) lose no key, but the vault holds only the keys of the last one; the others are in a preserved file. | Whether the versions are merged. |
| B39 | An option file that cannot be read is only reported, and the node starts with default options and new keys. | Whether the start ends. |

## Commands

| ID | Issue | To decide |
| --- | --- | --- |
| B40 | A prompt of a batch command takes the following lines of the batch as its answer, so those commands are lost. | Whether a batch is a list of commands or of input lines. |
| B41 | `new-authority -seconds 100` without `-lifetime duration` creates an authority that does not expire. `-lifetime counter` has no effect. | What the combinations mean, or whether they are rejected. |
| B42 | A failed start and a refused second instance end with exit code 0. | Which cases are failures. |
| B43 | The Japanese strings are never shown, because nothing selects the culture. | How the language is selected. |

## Others

| ID | Issue | To decide |
| --- | --- | --- |
| B44 | CrystalData deletes a stored file without history (for example `Settings.tinyhand`) that cannot be read, before the user has answered whether to continue. All settings are lost after a typing error. | Fix it in CrystalData: rename the file, or delete it after the answer. |
| B45 | Minor questions, public members without an effect, and limits of the libraries. They are listed in [the review of 2026-12-28](reviews/code-review-2026-12-28.md#判断が必要な点). | Each one when its area is worked on. |

# Ready

None.
