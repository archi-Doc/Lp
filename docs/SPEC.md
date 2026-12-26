# Status

Every item has one of these statuses. Only the owner sets **Decided**.

| Status | Meaning |
| --- | --- |
| Decided | The specification. Code that differs is wrong. |
| Open | Not decided. "Current behavior" describes the code and is not a specification. |
| Planned | Decided, but not implemented yet. |

This is a draft: every item is Open, and the terms in chapter 1 were derived from the code.

# 1. Terms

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

# 2. Credit and Value

| ID | Item | Status | Current behavior | To decide |
| --- | --- | --- | --- | --- |
| 2.1 | Mergers of a credit | Open | 1 to 3. | Whether mergers can be replaced after creation. Whether duplicates are allowed; validation does not check them. |
| 2.2 | Identifier of a credit | Open | Derived from `CreditIdentity`: source, originator and mergers. | What the source identifier represents. |
| 2.3 | Range of points | Open | 0 to 10^18, for one owner. | The limit for a whole credit. Whether negative points are needed. |
| 2.4 | Issue of points | Open | | Who can issue points, when, and how many. |
| 2.5 | Transfer of points | Open | `TransferProof` names the recipient. | The procedure, its confirmation, and the prevention of double spending. |
| 2.6 | Credit color | Open | `CreditColor` is defined, but its settings are not enforced, and the `CreditInformation` constructor discards it. | The meaning of `Openness`, `Evol`, `Rule`, `MaxOwners` and `CutoffPoint`. |
| 2.7 | Fees | Open | Fee types exist, but no fee is charged. | The types of fees, who pays and who receives them. |

# 3. Proof and Evidence

| ID | Item | Status | Current behavior | To decide |
| --- | --- | --- | --- | --- |
| 3.1 | Signer of each proof | Open | Defined by each type: the owner, a merger, the Lp key or a specified key. | A table of all proof types with their signers and purposes. |
| 3.2 | Validity of a proof | Open | Up to 30 days by default; 1 day for `CredentialProof`, `MergerProof` and `PeerProof`. | Whether a proof can be revoked before it expires. |
| 3.3 | Signatures of evidence | Open | All mergers must sign. Each signature also covers the signatures of the preceding mergers. | What a merger must check before it signs. What happens when a merger is unavailable. |
| 3.4 | Proofs inside a proof | Open | `CertificateProof` does not validate the `MergedProof` that it contains. | Whether the inner proof must be verified, and by whom. |
| 3.5 | Update of evidence | Open | `MergeableEvidence` is identified by its signing time, and a replacement needs a later signing time. Both cannot hold, so it is never replaced. | Whether evidence can be replaced, and what identifies it. |
| 3.6 | Test proofs | Open | `TestLinkageProof` is registered with the production proofs. | Whether to remove or reject it in production. |

# 4. Linkage

| ID | Item | Status | Current behavior | To decide |
| --- | --- | --- | --- | --- |
| 4.1 | Conditions of a linkage | Open | Both sides have the same contracts, link time and expiration. All mergers of both sides sign, then the linker signs. | What the linker must check before it signs. |
| 4.2 | Partial and total points | Open | Signed and stored, but not used in any check. | Their meaning and relationship. |
| 4.3 | Atomicity | Open | | How both sides are applied together, and what happens if one side fails. |
| 4.4 | Expiration | Open | `ExpirationMics` is signed, but never checked against the current time. | The effect of expiration on a completed linkage. |
| 4.5 | Hidden proofs | Open | `StripProof` replaces a proof with its hash. Verification can then fail when the two sides have different mergers. | What each party can see, and how a stripped linkage is verified. |
| 4.6 | Types of linkage | Open | `LinkLinkage`, `EvolLinkage`, `MergeableLinkage` and `AccountableLinkage` exist. The first two allow one linkage per linker key in a collection. | The purpose of each type, and what identifies a linkage. |
| 4.7 | Evol | Open | `EvolProof` describes a source value and a destination value. `EvolLinkage` cannot hold an `EvolProof` yet. | The rules of conversion, including the rate and who approves it. |
