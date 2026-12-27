# Coach implementation guide

Read [the product plan](coach.md) first. These are proposed implementation decisions for this repository. Existing paths below are relative to `WitseeCompanion.Web/` unless otherwise indicated. New names are suggestions.

**First assignment: implement phase 1 only, steps 1–5 below.** Stop after a user can prepare, preview, copy and download a single session review and save personal defaults. Leave dashboard exports, provider calls, credentials, saved responses and automation for separate assignments. Do not scaffold unused future tables, jobs, provider interfaces or disabled controls.

## Phase 1

### 1. Save personal defaults

- Add a Coach section to `Pages/Settings/Index.cshtml` linking to a dedicated `Pages/Settings/Coach.cshtml` and PageModel. Follow the existing Balls page pattern and keep unrelated forms independent. Show **Coaching method — Copy and paste** with a short explanation. Add a method selector only when a second method works.
- Add `Data/CoachPreference.cs`, its DbSet and one-to-one Identity mapping in `Data/CompanionDbContext.cs`. Follow `Data/MeasurementPreference.cs` and `Measurements/MeasurementPreferences.cs` for the user key and persistence. Register a scoped preference service in `Program.cs`. Read missing rows as defaults without inserting on GET. Save atomically. Add explicit cleanup in `Accounts/AccountAdministration.ClearDataAsync` and verify account removal cascades.
- Store the fields below. Validate on the server for both preferences and one-time edits. Reject invalid values with field errors. Only bind the fields the user may edit. Derive the owner from `UserManager<IdentityUser>.GetUserId(User)` every time.
- Use one built-in prompt from [the plan](coach.md#built-in-session-review-prompt). Store a null override for the default so fixes reach existing users. **Restore default prompt** resets just the prompt. No template language or arbitrary data placeholders.

| Field | Default | Validation and use |
| --- | --- | --- |
| PreferredChat | Any | Allow Any, ChatGPT or Gemini. Map to fixed HTTPS home pages. Any shows no shortcut. |
| PreviousSessionCount | 5 | Integer 0–20. Zero omits recent history. Baseline is independent. |
| IncludeBaseline, CompareBalls | Both true | Independent checkboxes. Turning off ball comparison also removes throw ball labels. |
| Handedness, DeliveryStyle, Experience | Empty | Optional plain text, 80 characters each. |
| Goals | Empty | Optional plain text, 1,000 characters. |
| CustomPrompt | Null | Plain text, 8,000 characters maximum. Normalize line endings to LF. |

Use a separate **Include my bowler profile** checkbox in each review, initially unchecked. A one-time exclusion must not erase the saved profile. Make it clear that text typed into a custom prompt remains part of that prompt.

#### Database migration

Use the .NET SDK from `global.json` and an installed `dotnet-ef` matching the Web project's EF Core version. The repository tool manifest currently only restores GitVersion. From the repository root in a development shell with disposable storage:

```powershell
dotnet ef migrations add AddCoachPreferences --project WitseeCompanion.Web --startup-project WitseeCompanion.Web --output-dir Data/Migrations -- --environment Development
dotnet ef migrations has-pending-model-changes --project WitseeCompanion.Web --startup-project WitseeCompanion.Web -- --environment Development
```

Review the migration, designer and snapshot. Ensure the ID sorts after the latest existing migration. Expect just the new preference table and user relationship. Never edit a shipped migration. Startup already runs `MigrateAsync`. Check both a clean database and an upgrade from the previous schema using temporary data.

### 2. Assemble authorized input

Create a scoped service under `Coach/` with a single preparation operation accepting the authenticated user ID, source ID, session ID, validated review options and cancellation token. Return a prepared review containing prompt text, JSON text, combined message and preview counts. Do not store mutable state across requests.

1. Link from `Pages/Sessions/Details.cshtml` using the resolved `overview.Summary.SourceId` and `overview.Summary.Id`. Require a nonempty source on the new route. Load with `Sessions/SessionBrowser.FindAsync` on every preparation. Return 404 for unknown or inaccessible records. Never accept posted throws, account IDs or precomputed averages.
2. Use the resulting `SessionOverview`. Its throws already merge summary and calculation payloads and sort by throw number then ID. Preserve that order even with gaps. Include partial sessions with a visible warning and a JSON flag. For zero throws, show an empty state and a back link. For throws with no usable metrics, explain the limitation before copying.
3. Use `SessionSummary.Date` (CreatedAt, falling back to EndedAt). Compare instants, preserve offsets in output. If the reviewed date is missing, omit both historical comparisons with an explanation. Exclude undated and equal-time candidates. Never guess order from IDs alone.
4. In `Archive/ArchiveStore.cs` add a source-filtered summary query using the existing summary projection. Restrict by user and source in SQL. From strictly earlier candidates, select the newest N by descending date then descending session ID. Output oldest to newest. Apply `Sessions/BaselinePreferences.ReadExcludedAsync` only to the baseline, using `BaselineSessionKey`. Baseline covers **all** eligible earlier sessions, independent of N. An excluded session can still appear in recent history.
5. Read measurements for the union of these sets once per batch. Filter by user, source and requested session IDs before projecting just summary and calculation JSON. Reuse the store's existing merge logic. Accumulate session summaries and discard throw lists between batches. Skip history queries when both comparisons are disabled. Avoid loading trajectories, photos, other sources or one query per session. Do not use the home `ReadBaselineAsync` result directly. It can include multiple sources and later sessions, and the baseline-only measurement query excludes throws needed for recent history.
6. Read the user's units via `Measurements/MeasurementPreferences.ReadAsync`. Keep database calls sequential on the scoped DbContext. Pass cancellation through. Never trigger a sync to complete missing data.

### 3. Build and verify the export

Use typed export records and an explicit allowlist. Never serialize an EF entity, Witsee DTO, page model or the full preferences object. Keep statistics pure so tests can exercise them without a browser.

- Start with the numeric keys in `Sessions/ThrowColumns.Defaults` (release speed, RPM, axis rotation, axis tilt), plus `approach-time` when available. Freeze these keys explicitly for version 1, independent of the user's visible columns. List labels and units once. This deliberately compact first set can grow after reviewing actual export sizes.
- Use `ThrowColumn.ReadMeasurement` and `GetDisplayUnit(units).Convert`. Label RPM explicitly. For future distance metrics, use decimal feet with `ft` when applicable. Never parse display strings. Use finite numeric values, null for missing row values and zero for measured zero. Omit metrics absent from the entire selected scope.
- Calculate from unrounded values. Use `Measurements/MeasurementAverage.Calculate` as in `Sessions/BaselineDashboard.cs`. Round final output numbers to two decimal places. For each current metric give valid count, mean, min, max and population standard deviation (square root of mean squared deviation). With one reading, omit deviation or use null. With none, report count zero and null statistics.
- For at least three throws use the first and last floor(throw count / 3) **positions**, then filter missing readings within each group. Report counts and means. Group balls using `BallKey.FromThrow` with `LibraryKeysByCatalogId` from the overview. Assign A, B, … in first-use order. Unknown equipment stays null. Never treat unknowns as one known ball. Compare within the current session only. Show the label mapping locally so the user can interpret feedback.
- Recent history and baseline each average valid **session means** per metric, equally weighted. Include contributing session counts. Deltas are current mean minus reference mean in the same unit. No reference means no delta. Report partial inputs. Do not include prior raw throws.
- Emit compact camelCase JSON with numeric values independent of server culture. Keep dictionary metric keys unchanged. Use `schemaVersion: 1`. Avoid serializing default-value omissions that drop zero or false. Use stable ordering and no generated timestamp in the payload.

#### Worked example

A synthetic review with one available metric, no profile, ball grouping off and two prior sessions. Each history row's metric shows valid readings and mean. The baseline excludes the second session. The recent mean is 350 RPM even though the first session had many more readings. Indentation is for documentation only.

```json
{
  "schemaVersion": 1,
  "metrics": {"release-rpm": {"label": "Release RPM", "unit": "rpm"}},
  "current": {
    "date": "2026-12-20T18:00:00-06:00",
    "partial": false,
    "throwCount": 3,
    "throws": [
      {"number": 1, "release-rpm": 360},
      {"number": 2, "release-rpm": null},
      {"number": 3, "release-rpm": 400}
    ],
    "stats": {"release-rpm": {"n": 2, "mean": 380, "min": 360, "max": 400, "sd": 20}},
    "firstThird": {"release-rpm": {"n": 1, "mean": 360}},
    "lastThird": {"release-rpm": {"n": 1, "mean": 400}}
  },
  "history": [
    {"date": "2026-12-01T18:00:00-06:00", "partial": false, "throwCount": 40, "stats": {"release-rpm": {"n": 40, "mean": 300}}},
    {"date": "2026-12-10T18:00:00-06:00", "partial": false, "throwCount": 2, "stats": {"release-rpm": {"n": 2, "mean": 400}}}
  ],
  "recent": {"release-rpm": {"sessions": 2, "mean": 350, "delta": 30}},
  "baseline": {"sessionCount": 1, "partial": false, "stats": {"release-rpm": {"sessions": 1, "mean": 300, "delta": 80}}}
}
```

Optional fields are top-level `profile`, row-level `ball` and `current.balls` keyed by label with throw count and metric summaries. Omit disabled sections. Summaries-only mode omits `current.throws` and retains statistics. Explain missing comparisons in the UI. Preserve the schema for both download and clipboard.

### 4. Deliver the exact preview

- Create `Pages/Sessions/Coach.cshtml` and its PageModel at `/Sessions/{id:long:min(1)}/Coach` with `sourceId` in the query. Follow the authentication and no-store response pattern in `Pages/Sessions/Details.cshtml.cs`. Include a back link with both keys. Keep the session page fast by preparing only when Coach opens.
- GET prepares the defaults. An antiforgery-protected POST refreshes the preview with one-time edits. Keep personal text out of query strings, cookies, TempData and logs. Use separate named handlers for preview and explicit **Save as defaults**. The latter saves only reusable options. Do not save an edited prompt on ordinary preview or copy.
- Compose one string from trimmed prompt, a blank line, an opening three-backtick fence marked `json`, LF, serialized JSON, LF and the closing fence. Use Razor-encoded read-only textareas for the combined message and the separate prompt and JSON values. Never inject raw user content into scripts or HTML. Display actual session counts, included sections, partial warnings and message size. If inputs change, disable copy and download until the preview is refreshed.
- Use a small local `wwwroot/js/coach.js` script loaded only on this page. On a user click call `navigator.clipboard.writeText` with the prepared textarea value immediately. Announce success only after it resolves. On denial or insecure HTTP, focus and select the text with manual copy instructions. Keep the preview selectable even without JavaScript. Make any external chat shortcut a separate link with `rel="noopener noreferrer"`. Never open it automatically.
- Download the exact JSON textarea value using a UTF-8 `application/json` Blob and revoke the object URL after initiating download. Use a safe filename such as `coach-2026-12-20.json` or `coach-session.json`. No second archive read between preview and download. Offer a summaries-only checkbox and lower history counts without automatic truncation.
- Reuse existing styles in `wwwroot/css/site.css`. Use visible labels, keyboard-accessible controls, a live status region and wrapping text on narrow screens. Add a short usage section in the Web README covering copy, download, privacy and free chat limits.

### 5. Verify and stop

Use the smallest set of tests that catches meaningful failures. Extend existing coverage where practical. Use the partial `LocalAccountTests` fixture in `WitseeCompanion.Tests/` with `AccountApp`, `CreateClient` and `ReadFormTokenAsync`. See `LocalAccountTests.Baseline.cs` and `LocalAccountTests.Sessions.cs` for archive setup. Use synthetic values only.

| Check | Evidence |
| --- | --- |
| Calculation and serialization | Parse the prepared JSON. Check unequal session sizes, missing versus zero, unit conversion and delta sign. Verify the example arithmetic above. |
| Archive ownership and history | Seed colliding session IDs, another source, a later session and an excluded earlier one. Verify unauthorized lookup fails and no foreign or future measurements enter either comparison. Include a unique private marker in an excluded field and check it never appears. |
| Preferences | Exercise a real form POST with antiforgery. A one-time change must not persist. Saved settings must survive sign-in, stay user-specific and reset on clear-data. |
| Browser smoke check | Check a first session, an incomplete session and a populated review on desktop and phone widths. Compare pasted JSON with the downloaded file. Deny clipboard permission and try manual copying. Confirm no outbound AI requests. |

Run from the repository root:

```powershell
dotnet build WitseeCompanion.slnx --configuration Release -warnaserror
dotnet test WitseeCompanion.slnx --configuration Release
git diff --check
```

Report changed files, migration name, automated results, manual checks performed and remaining limitations. Do not claim unperformed browser checks. No live Witsee account, AI credential or running Hermes instance should be necessary.

## Later assignments

Take these separately after the first release. Reuse the same preparation code and keep copy available with every method.

### Dashboard and full data export

1. Add a dashboard action scoped to one chosen archive source. Support selected session IDs, a date range, baseline selections and all sessions. Resolve the full selection server-side across pagination. Recheck ownership of every requested ID. Use the date in each saved offset for inclusive calendar ranges and report undated exclusions.
2. For progression reviews, send one ordered summary per session, with overall trends and valid counts. Avoid repeatedly nesting each session's comparison history. Preview the scope and size before including raw throws.
3. Define a separate, versioned full export contract for session, throw, calculation and optional visualization data. Explicitly document fields included and excluded. Stream large downloads with cancellation, no caching and bounded memory. Exclude credentials, account internals and unrelated users. Do not promise restore support. Test with multiple pages and deleted records.

### Phase 2 — Connected AI

1. **Configuration.** Add the per-user method selector, initially defaulting existing accounts to Copy and paste. Keep a saved connection separate from the active method. Allow disconnecting and deleting credentials. Selecting a provider must never send a review. If an endpoint changes, clear its credential and require setup again.
2. **Server policy.** Prefer named administrator-approved endpoints with fixed base URLs and allowed models. Users select a destination and supply their own credentials. Validate any custom URL against that policy on the server. Reject userinfo, query strings, fragments, unapproved hosts, ports or paths and redirects. Use HTTPS with normal certificate validation. Allow private destinations only when explicitly configured by the operator. Document connectivity from the Companion process, including separate LXCs. Never ship a particular user's host or key.
3. **Credentials.** Follow `Accounts/WitseeCredentialService.cs` for Data Protection, with distinct purposes for Coach, owner and connection. Store only protected secrets. Never render a saved key back into a form. Use per-request authorization on a dedicated HTTP client. Avoid shared mutable auth headers, cookies and sensitive diagnostics. Recheck the approved destination for both test and send.
4. **First adapter.** Start with a non-streaming OpenAI-compatible chat completion. For Hermes, preserve the configured base path including any profile prefix and append `chat/completions` to the `/v1/` base exactly once. Use the selected model and prepared message. Read the final assistant text. Verify against the [Hermes API documentation](https://hermesagent.com/docs/user-guide/features/api-server) at implementation time. Do not enable tools or shared memory in Companion. Recommend a restricted agent profile. Add other presets and Gemini only after verifying each provider's API behavior.
5. **Test and send.** Use an authenticated metadata check where supported. State exactly what was verified. Require explicit confirmation for a billable test. On review POST, rebuild from authorized data and validated options. Compare a digest of the prepared message and destination with the preview. If either changed, show a fresh preview for approval. Never forward a browser-supplied JSON payload. Disable duplicate submits, bound time and response size, propagate cancellation and never retry a possibly billed request automatically.
6. **Failure cases.** Show actionable messages for missing configuration, authentication failure, quota exhaustion, timeout and malformed output. Never echo raw upstream errors or secrets. Keep the prepared review available to copy. Use a fake HTTP handler to verify destination policy, per-user credentials, request shape, stale previews and failure recovery. Render responses as encoded text until safe Markdown rendering exists.

### Phase 3 — Saved reviews

- Introduce a review table with an immutable review ID, user/source/session relationship matching the existing archived session key, creation time in UTC, origin (pasted or connected), provider/model label when known, prompt and schema versions, input revision and bounded response text. Do not persist raw requests by default. Keep distinct revisions on regeneration.
- A pasted response may have unknown provenance. Only associate it with a prepared revision when the user explicitly identifies that review. Mark unverifiable inputs as unknown. For generated reviews, track contributing session keys and revisions separately so changes can invalidate comparisons.
- Route paste, view, regeneration and deletion through the same ownership checks. Encode plain text by default. For Markdown, disable raw HTML, embedded remote resources and unsafe link schemes. Treat past feedback as untrusted content and include it only by explicit selection.
- Delete reviews with their target session. For changed throws or removed comparison history, flag affected reviews as outdated and explain that stored text may still mention the old readings. Provide a way to remove affected feedback. Clear all related data on account cleanup. Test cross-user access, regeneration history, deletion and unsafe pasted content.

### Phase 4 — Automation and conversations

- Gate automation on an active connected method, explicit consent, a working connection and configured spending or request limits. On enablement, show which future sessions qualify. Never process the entire existing archive implicitly.
- Follow `Archive/ArchiveSyncWorker.cs` for durable work scheduling. Use a separate queue and worker so provider latency cannot block import. Enqueue only after committed changes. Wait for complete, stable session data. Persist a unique work key per owner, source, session and meaningful measurement revision. Sync timestamps alone must not create work.
- Recheck ownership, consent, method, destination, revision and limits immediately before sending. Cancel pending work on disable, method change, deletion or disconnect. A switch back requires fresh consent. Explain that an already sent request cannot be recalled. Do not save late results for deleted records. Surface ambiguous timeouts for manual review instead of automatically resending.
- Test duplicate syncs, changed measurements, restart recovery and consent revocation with fake time and a fake provider. Keep follow-up conversations scoped to owner, archive source and review. Defer persistent provider memory until isolation, retention and deletion behavior have been verified.
