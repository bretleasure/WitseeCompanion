# Witsee Companion service

Register the companion service and its Witsee client with the host's dependency injection container.

```csharp
using WitseeCompanion.Api;

services.AddWitseeCompanion(configuration);
```

Resolve `WitseeCompanionService` from the host or construct it with a `WitseeService` dependency. Pass the current user's Witsee API token to each operation.

```csharp
var sessions = await companionService.GetSessions(accessToken, cancellationToken);
```

Choose the smallest request that returns the data you need.

| Method | Result |
| --- | --- |
| `GetSessionSummaries` / `GetSessionSummaryPage` | First page of sessions, with pagination metadata on the page variant |
| `GetSessionSummaryList` | Session summaries across pages with a `Partial` flag |
| `GetSessionSummary` | Metadata for one session |
| `GetSessionThrows` / `GetSessionThrowList` | Throws across pages, with a `Partial` flag on the list variant |
| `GetSessions` | Sessions across pages, including throws and a separate visualization request per throw |

`GetSessions` expands up to four sessions concurrently and preserves list order. Use `GetSessionSummaryList` and `GetSessionThrowList` when completeness matters. Check `Partial` for a repeated cursor, a shortfall against the reported total, or a failed continuation request. Earlier pages are retained. First-page failures, caller cancellation, and HTTP 401 or 403 responses still propagate to the caller. Methods returning only the items do not expose the `Partial` flag.

The host can override the trusted Witsee URL with `Witsee:BaseUrl`. Use an absolute HTTPS URL. Store the user's token separately and resolve it at the point of use.

## Live integration tests

Set `WITSEE_LIVE_API_TOKEN` in the test process to opt into the tests that contact Witsee. Some checks use fixture IDs that must be accessible to that account. The regular test run uses fake transport for request isolation, retries, and cancellation.
