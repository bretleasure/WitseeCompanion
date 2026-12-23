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

Use `GetSessionSummaryList` to read session summaries across pages and check whether the list is partial. `GetSessionSummaries` and `GetSessionSummaryPage` each make one session-list request. Use `GetSessionSummary` to read a session's metadata and `GetSessionThrows` to read its throws across pages without loading visualization data. Use `GetSessionThrowList` when you also need to know whether the throw list is partial. `GetSessions` also loads each session’s throws and visualizations. Direct calls to `WitseeService` and `IWitseeApi` also take an explicit bearer token and accept a cancellation token.

The host can override the trusted Witsee URL with `Witsee:BaseUrl`. Use an absolute HTTPS URL. Store the user's token separately and resolve it at the point of use.

## Live integration tests

Set `WITSEE_LIVE_API_TOKEN` in the test process to opt into the tests that contact Witsee. Some checks use fixture IDs that must be accessible to that account. The regular test run uses fake transport for request isolation, retries, and cancellation.
