# Resolved backlog items

Items moved from [BACKLOG.md](BACKLOG.md), newest first. Keep each entry to one row; the commit has the details.

| ID | Date | Issue | Result |
| --- | --- | --- | --- |
| B20 | 2026-12-27 | `LpFixture` did not prepare `CrystalControl`, so `DomainControl` and most machines could not be resolved in unit tests. | The fixture loads the persistent data in a new temporary directory and deletes it afterwards. It no longer uses the `DataDirectory` environment variable, which could point to real data. |
