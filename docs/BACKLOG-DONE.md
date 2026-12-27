# Resolved backlog items

Items moved from [BACKLOG.md](BACKLOG.md), newest first. Keep each entry to one row; the commit has the details.

| ID | Date | Issue | Result |
| --- | --- | --- | --- |
| B30 | 2026-12-27 | `OwnerData` had no `[TinyhandObject]` since 51f787ca, so an owner could not be added to an `EquityCredit` or saved. | The attribute is restored as it was before (`Structural = true`). |
| B29 | 2026-12-27 | If the password of the authority in `MergerCode` was not entered at startup, a new key was created and used. | The application ends without creating a key for this code. The same applies to `RelayMergerCode`, `LinkerCode` and the domains. `RelayMergerCode` now accepts the name of an authority, as documented, and `Merger` for the key of the merger, as `LinkerCode` does. A key that was created before for another, unknown code is still saved. |
| B28 | 2026-12-27 | `DomainServiceAgent`, `DomainRadiant` and the node exchange of `NodeControlMachine` were not tested. | `DomainServiceTest`, `DomainRadiantTest` and `NodeExchangeTest`. |
| B27 | 2026-12-27 | `CodeAndCredit`, `CryptoOwnership` and `CryptoKey` could reject a sufficient buffer in `TryFormat`. | They no longer compare the buffer with `GetStringLength()`. By its contract that is a sufficient length, not the required one, so the library is correct. |
| B26 | 2026-12-27 | `export options` hid every exception. | The failure is reported. The same applies to the other commands that ended without a message, and to a command that fails or times out on the remote console. |
| B25 | 2026-12-27 | A prompt remained after Ctrl+Q, because the token did not reach it. | All methods that ask for input accept a token, and all commands and machines pass it. |
| B24 | 2026-12-27 | Machines kept running while the data was saved at shutdown. | The machines are stopped before the units are terminated and the data is saved. |
| B23 | 2026-12-27 | Exceptions during startup and shutdown were not logged. | They are logged, except when the cause has already been reported or the user canceled. A failed step of the shutdown no longer prevents the other data from being saved or the process from ending. |
| B22 | 2026-12-27 | The test classes shared one vault, and its state accumulated. | Each test class has its own fixture. |
| B21 | 2026-12-27 | There were no tests for network connections, `RobustConnection`, `RemoteBenchControl` or the behavior of the machines. | `LpNetworkFixture` connects a second node through the loopback address. The rest is B28. |
| B19 | 2026-12-27 | A remote command asked for passwords and reported errors on the server console. | `LpService` and `AuthorityControl` are scoped services, so they use the console of the user who runs the command. |
| B18 | 2026-12-27 | A canceled prompt on the remote console arrived as an empty text or as "Yes". | The reason is transferred (`RemoteInputResult`), and a lost connection counts as terminated. Both nodes need this version. |
| B20 | 2026-12-27 | `LpFixture` did not prepare `CrystalControl`, so `DomainControl` and most machines could not be resolved in unit tests. | The fixture loads the persistent data in a new temporary directory and deletes it afterwards. It no longer uses the `DataDirectory` environment variable, which could point to real data. |
