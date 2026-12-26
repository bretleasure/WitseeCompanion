# How the archive works

Witsee Companion runs as a single ASP.NET Core process with a SQLite database. The Razor Pages UI reads the local archive. Only token verification and the sync worker need a connection to Witsee.

## Project layout

| Project | Responsibility |
| --- | --- |
| [WitseeApi](../WitseeApi) | Refit client, response models, cursor pagination, and request validation |
| [WitseeCompanion.Api](../WitseeCompanion.Api/README.md) | .NET service library for reading summaries, throws, calculations, and visualizations |
| [WitseeCompanion.Web](../WitseeCompanion.Web/README.md) | Razor Pages, Identity, account settings, background sync, and EF Core migrations |
| [WitseeCompanion.Tests](../WitseeCompanion.Tests) | HTTP client tests and integration tests that run the web host against temporary SQLite databases |

## From a token to a session

1. [WitseeCredentialService](../WitseeCompanion.Web/Accounts/WitseeCredentialService.cs) checks a candidate token with a single session-list request before replacing a working credential. ASP.NET Core Data Protection protects the saved token with a purpose scoped to the local user.
2. [ArchiveSyncWorker](../WitseeCompanion.Web/Archive/ArchiveSyncWorker.cs) picks up manual requests and periodic imports from SQLite. The in-memory channel wakes the worker. The database keeps queued work across restarts.
3. [ArchiveImporter](../WitseeCompanion.Web/Archive/ArchiveImporter.cs) follows session cursors and saves each discovered session before requesting details. If a continuation request fails, the importer can save earlier pages and mark the import partial. It refreshes changed summaries, retries incomplete records, and checks for local deletions before writing. A manual recheck also refreshes unchanged sessions.
4. [ArchiveStore](../WitseeCompanion.Web/Archive/ArchiveStore.cs) reads the fields a page needs. For example, the baseline uses throw summaries and calculations without loading trajectory samples.

## Data ownership

An archived session belongs to a local user and an archive source. Token replacement reuses the current source by default. Removing a token disconnects the account and keeps its history. Reconnecting defaults to the most recently synced source. A user switching Witsee accounts can choose a separate archive when saving the new token. Two sources can contain the same Witsee session ID, so queries include both the user and source IDs.

Sync never infers a deletion from a missing upstream record. An explicit local deletion removes the payload and stores a marker for that source. A session marker covers all its throws. See [ArchiveDeletions](../WitseeCompanion.Web/Archive/ArchiveDeletions.cs).

## Missing measurements

An omitted value and a measured zero have different meanings. For example, `ReportedReleaseRpm` is null when Witsee omits the reading and zero when it reports zero RPM. The DTOs use `ShouldSerialize` methods to preserve this distinction. [ArchiveJson](../WitseeCompanion.Web/Archive/ArchiveJson.cs) merges new fields into a saved record so a sparse response can update one measurement without erasing the others.

When refreshing a throw, Companion applies the fields reported in the new summary over the previous calculation. The new calculation then takes precedence for fields it reports. Merging preserves timestamp offsets so the server's time zone does not change the displayed session date.
