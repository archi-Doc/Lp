# Startup and Shutdown

`LpUnit.Product.Run()` performs these steps in order:

1. Load the vault (`VaultControl`), which may ask for a password.
2. Load the persistent data (`CrystalControl.PrepareAndLoad`).
3. Create `LpUnit`, then prepare the master key, merger, relay, linker, peer and domains.
4. Start the services and machines, and run the console loop.
5. Stop, save the vault and data, and terminate.

- Do not resolve `LpUnit`, or any service that depends on persistent data, before step 2 completes; CrystalData throws an exception. Use `Product.LpUnit`, which is `null` until then.
- `ExecutionRoot.RequestTermination()` does not stop independent groups (logging, CrystalData). An early exit must terminate them too, or the process never ends.

# Terms

## Value

| Term | Meaning | Text form |
| --- | --- | --- |
| Point | An amount (`long`), from 0 to 10^18. | `123` |
| Credit | A kind of value: an identifier and the 1 to 3 mergers that manage it. | `@Identifier/Merger1+Merger2` |
| Value | An owner's points in a credit. | `Owner#Point@Identifier/Mergers` |
| Identity | The definition from which an identifier is derived. `CreditIdentity` holds the source, originator and mergers of a credit. | |
| Originator | The public key that created a credit. | |
| Owner | The public key that holds points in a credit. | |
| EquityCredit, FullCredit | The stored state of a credit, including its owners. | |

## Proofs and linkages

A transaction between credits is built in this order: Proof → Evidence → Linkage.

| Term | Meaning |
| --- | --- |
| Proof | A signed statement with a signing time and a validity period. The type determines who signs it: owner, merger or the Lp key. |
| ContractableProof | A proof that names a linker, so that it can be linked to another proof (`LinkProof`, `EvolProof`). |
| MergeableProof | A proof that is processed inside one credit. |
| Contract | One side of a linkage: a proof with its partial and total points. The proof can be replaced by its hash (`StripProof`) to hide it from the other side. |
| Evidence | A proof with the signatures of all mergers of its credit. |
| Linkage | Two contracts joined into one: signed by the mergers of both sides, then by the linker. |
| Evol | The conversion of a value in one credit into a value in another (`EvolProof`, `EvolLinkage`). |

## Roles

| Term | Meaning |
| --- | --- |
| Merger | A node that manages credits and signs evidence for them. |
| RelayMerger | A merger for credits used by network relays. |
| Linker | A node that signs linkages between credits. |
| Peer | A node that uses or distributes credits without managing them. |
| Credentials | The proofs that show which mergers and linkers are recognized, with their current state. |
| Domain | A group of nodes that shares information about a credit. The roles are Root, Peer and User. |
| LpDogma | The initial settings applied by the holder of the Lp key. |

## Keys

| Term | Meaning |
| --- | --- |
| SeedKey | A private key. Signature keys and encryption keys are separate. |
| Vault | The password-encrypted store of secrets. Vaults can be nested. |
| Authority | A secret seed stored in the vault. It derives a different key for each credit, and its lifecycle determines when the password is required again. |
| MasterKey | A 64-byte secret that derives the node, merger, relay merger and linker keys. |
| Code | A string that specifies a key: a private key, or the name of an authority or vault entry. |
| Mics | Time in microseconds. |

Several parts are unfinished, including evol processing, linkage services and domain roles. Do not assume that a type which exists is in use; check its callers.
