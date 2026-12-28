# Coach implementation guide

Read [the product plan](coach.md) first. These are proposed implementation decisions for this repository. Existing paths below are relative to `WitseeCompanion.Web/` unless otherwise indicated. New names are suggestions.

**First assignment: implement phase 1 only, steps 1–6 below.** Stop after a user can prepare, preview, copy and download a single session review and save personal defaults, personal notes and pasted feedback. Verify that later reviews can use earlier feedback. Leave dashboard exports, provider calls, credentials, revision history and automation for separate assignments. Do not scaffold unused future tables, jobs, provider interfaces or disabled controls.

## Phase 1

### 1. Save personal defaults

- Add a Coach section to `Pages/Settings/Index.cshtml` linking to a dedicated `Pages/Settings/Coach.cshtml` and PageModel. Follow the existing Balls page pattern and keep unrelated forms independent. Show **Coaching method — Copy and paste** with a short explanation. Add a method selector only when a second method works.
- Add `Data/CoachPreference.cs`, its DbSet and one-to-one Identity mapping in `Data/CompanionDbContext.cs`. Follow `Data/MeasurementPreference.cs` and `Measurements/MeasurementPreferences.cs` for the user key and persistence. Register a scoped preference service in `Program.cs`. Read missing rows as defaults without inserting on GET. Save atomically. Add explicit cleanup in `Accounts/AccountAdministration.ClearDataAsync` and verify account removal cascades.
- Store the fields below. Validate Settings changes on the server and reject invalid values with field errors. Only bind the fields the user may edit. Derive the owner from `UserManager<IdentityUser>.GetUserId(User)` every time.
- Use one built-in prompt from [the plan](coach.md#built-in-session-review-prompt). Store a null override for the default so fixes reach existing users. **Restore default prompt** resets just the editable instructions. After resolving the override, append the fixed [feedback format](coach.md#feedback-format) once to the effective prompt for both combined and prompt-only copies. Never save that suffix into the override. No template language or arbitrary data placeholders.

| Field | Default | Validation and use |
| --- | --- | --- |
| Enabled | False | Save the checkbox on change on the main Settings page. Show the link to Coach defaults and the session Coach section when enabled. Preserve saved text when switched off. |
| IncludeProfile | False | Share the previously saved profile in reviews. |
| SummariesOnly | False | Omit individual throws and keep summary statistics. |
| PreferredChat | Any | Allow Any, ChatGPT or Gemini. Map to fixed HTTPS home pages. Any shows no shortcut. |
| PreviousSessionCount | 5 | Integer 0–20. Zero omits recent history. Controls previous measurements and their notes. Baseline and previous feedback are independent. |
| IncludeBaseline, CompareBalls | Both true | Independent checkboxes. Turning off ball comparison also removes throw ball labels. |
| Handedness, DeliveryStyle, Experience | Empty | Optional plain text, 80 characters each. |
| Goals | Empty | Optional plain text, 1,000 characters. |
| IncludeCurrentNotes, IncludePreviousNotes | True, false | Independent sharing controls. Only saved notes are eligible. |
| IncludePreviousFeedback, PreviousReviewCount | True, 3 | Count 0–10. Disabled or zero means no past feedback. |
| CustomPrompt | Null | Plain text, 8,000 characters maximum. Normalize line endings to LF. |

Use an **Include my bowler profile in reviews** checkbox in Settings, initially unchecked. Provide handedness and bowler type dropdowns and preserve existing saved values. Make it clear that text typed into a custom prompt remains part of that prompt.

### 2. Store and display notes and feedback

- Add a Coach section below the throws table in `Pages/Sessions/Details.cshtml` for users who have enabled Coach. Show personal notes first, followed by feedback, with their edit actions. Reuse a feedback partial for saved and previewed content. Load only this session's two records on Details. Keep the text actions available even when there are no throws to analyze.
- Add `SessionNote` and `CoachReview` to `Data/` and map both in `CompanionDbContext`. Use required composite foreign keys to `ArchivedSession` on (UserId, SourceId, SessionId), with database cascade deletion. Use those keys as the note primary key. Give each review a stable ID and a unique index on the session triple. This supports one review now and revision rows later. Keep records separate from imported payloads so re-sync cannot overwrite them.
- Notes store plain text up to 4,000 characters. Reviews store original Markdown up to 20,000 characters, origin (Pasted initially), optional provider label up to 80 characters and creation time in UTC. Never infer the provider from a shortcut. Both records need a UTC modification time and an application-managed concurrency token. Normalize newlines, reject empty or oversized saves with clear field errors and never silently truncate. No raw prompt or export snapshots.
- Add a scoped store under `Coach/`. Scope every read and mutation to the authenticated owner, source and session. Validate the parent before saving. Use separate antiforgery-protected forms and named handlers for each edit, preview and delete. Never bind database entities or accept an origin from the browser. Redirect to the session after successful writes. Reject stale updates or deletes and duplicate creates without overwriting the other edit. Preserve unsaved input on validation errors.
- **Paste feedback** opens a textarea for ordinary paste. Never read the clipboard automatically. Preview without saving, accept arbitrary headings or plain text and confirm replacement of an existing review. Edit the original text, copy the original Markdown and confirm deletion separately. Notes and feedback must never overwrite one another.
- Render notes as Razor-encoded text with line breaks. For feedback use a small safe Markdown subset (headings, paragraphs, bullets, emphasis). Render only allowlisted elements, encode content and keep links and images inert. Never render raw HTML, load embedded resources or pass unsanitized output to `Html.Raw`. Use the same renderer for preview and saved reviews. Heading recognition is never a save requirement.
- Verify `Archive/ArchiveDeletions.DeleteAsync` cascades on session deletion, including bulk SQL deletes. A throw deletion retains texts. Ensure clear-data and account removal erase notes, reviews and preferences. Text already quoted in another review remains until edited or deleted there.

#### Database migration

Use the .NET SDK from `global.json` and an installed `dotnet-ef` matching the Web project's EF Core version. The repository tool manifest currently only restores GitVersion. From the repository root in a development shell with disposable storage:

```powershell
dotnet ef migrations add AddCoachFoundation --project WitseeCompanion.Web --startup-project WitseeCompanion.Web --output-dir Data/Migrations -- --environment Development
dotnet ef migrations has-pending-model-changes --project WitseeCompanion.Web --startup-project WitseeCompanion.Web -- --environment Development
```

Review the migration, designer and snapshot. Ensure the ID sorts after the latest existing migration. Expect only preferences, notes, reviews, their indexes and relationships. Never edit a shipped migration. Startup already runs `MigrateAsync`. Check both a clean database and an upgrade from the previous schema using temporary data.

### 3. Assemble authorized input

Create a scoped service under `Coach/` with a single preparation operation accepting the authenticated user ID, source ID, session ID, validated review options and cancellation token. Return a prepared review containing prompt text, JSON text, combined message and preview counts. Do not store mutable state across requests.

1. Link from `Pages/Sessions/Details.cshtml` using the resolved `overview.Summary.SourceId` and `overview.Summary.Id`. Require a nonempty source on the new route. Load with `Sessions/SessionBrowser.FindAsync` on every preparation. Return 404 for unknown or inaccessible records. Never accept posted throws, account IDs or precomputed averages.
2. Use the resulting `SessionOverview`. Its throws already merge summary and calculation payloads and sort by throw number then ID. Preserve that order even with gaps. Include partial sessions with a visible warning and a JSON flag. For zero throws, show an empty state and a back link. For throws with no usable metrics, explain the limitation before copying.
3. Use `SessionSummary.Date` (CreatedAt, falling back to EndedAt). Compare instants, preserve offsets in output. If the reviewed date is missing, omit both historical comparisons with an explanation. Exclude undated and equal-time candidates. Never guess order from IDs alone.
4. In `Archive/ArchiveStore.cs` add a source-filtered summary query using the existing summary projection. Restrict by user and source in SQL. From strictly earlier candidates, select the newest N by descending date then descending session ID. Output oldest to newest. Apply `Sessions/BaselinePreferences.ReadExcludedAsync` only to the baseline, using `BaselineSessionKey`. Baseline covers **all** eligible earlier sessions, independent of N. An excluded session can still appear in recent history.
5. Read measurements for the union of these sets once per batch. Filter by user, source and requested session IDs before projecting just summary and calculation JSON. Reuse the store's existing merge logic. Accumulate session summaries and discard throw lists between batches. Skip historical measurement reads when both measurement comparisons are disabled. Earlier feedback may still require session dates. Avoid loading trajectories, photos, other sources or one query per session. Do not use the home `ReadBaselineAsync` result directly. It can include multiple sources and later sessions, and the baseline-only measurement query excludes throws needed for recent history.
6. Read the user's units via `Measurements/MeasurementPreferences.ReadAsync`. Keep database calls sequential on the scoped DbContext. Pass cancellation through. Never trigger a sync to complete missing data.
7. Fetch selected text with scoped batch queries. Current notes work even without a session date. For earlier notes reuse the recent measurement set. For earlier feedback use the same strict date cutoff and tie-break, filtering to sessions with saved reviews **before** taking the newest requested count. Send those reviews oldest first, even if some fall outside the measurement window. Exclude the target review, other sources and undated comparisons. Use session dates, never review edit times, for progression. Do not infer which data informed a pasted review.
8. Display actual context dates, counts and text in the preview. Apply saved sharing options from Settings. A summaries-only export removes raw throws and keeps the selected text. Warn that old feedback can quote private notes.

### 4. Build and verify the export

Use typed export records and an explicit allowlist. Never serialize an EF entity, Witsee DTO, page model or the full preferences object. Keep statistics pure so tests can exercise them without a browser.

- Start with the numeric keys in `Sessions/ThrowColumns.Defaults` (release speed, RPM, axis rotation, axis tilt), plus `approach-time` when available. Freeze these keys explicitly for version 1, independent of the user's visible columns. List labels and units once. This deliberately compact first set can grow after reviewing actual export sizes.
- Use `ThrowColumn.ReadMeasurement` and `GetDisplayUnit(units).Convert`. Label RPM explicitly. For future distance metrics, use decimal feet with `ft` when applicable. Never parse display strings. Use finite numeric values, null for missing row values and zero for measured zero. Omit metrics absent from the entire selected scope.
- Calculate from unrounded values. Use `Measurements/MeasurementAverage.Calculate` as in `Sessions/BaselineDashboard.cs`. Round final output numbers to two decimal places. For each current metric give valid count, mean, min, max and population standard deviation (square root of mean squared deviation). With one reading, omit deviation or use null. With none, report count zero and null statistics.
- For at least three throws use the first and last floor(throw count / 3) **positions**, then filter missing readings within each group. Report counts and means. Group balls using `BallKey.FromThrow` with `LibraryKeysByCatalogId` from the overview. Assign A, B, … in first-use order. Unknown equipment stays null. Never treat unknowns as one known ball. Compare within the current session only. Show the label mapping locally so the user can interpret feedback.
- Recent history and baseline each average valid **session means** per metric, equally weighted. Include contributing session counts. Deltas are current mean minus reference mean in the same unit. No reference means no delta. Report partial inputs. Do not include prior raw throws.
- Emit compact camelCase JSON with numeric values independent of server culture. Keep dictionary metric keys unchanged. Use `schemaVersion: 1`. Avoid serializing default-value omissions that drop zero or false. Use stable ordering and no generated timestamp in the payload.

#### Optional coaching context

Add `current.notes` and `history[i].notes` only when selected and present. Add a separate top-level `previousFeedback` array of dated Markdown strings. Omit the array if empty or disabled. Serialize free text as JSON string values with normal escaping. Never concatenate notes or past answers into the instruction block. The following fragment illustrates the additional fields.

```json
{
  "current": {"notes": "Practiced a shorter approach."},
  "history": [{"date": "2026-12-10T18:00:00-06:00", "notes": "First practice after a break."}],
  "previousFeedback": [
    {"sessionDate": "2026-12-10T18:00:00-06:00", "markdown": "## Next Session Goals\nKeep release speed consistent."}
  ]
}
```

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

Optional fields are top-level `profile`, row-level `ball` and `current.balls` keyed by label with the saved name when available, throw count and metric summaries. Include the ball mapping even for one ball. Omit disabled sections. Summaries-only mode omits `current.throws` and retains statistics. Preserve the schema for both download and clipboard.

### 5. Deliver the exact preview

- Create `Pages/Sessions/Coach.cshtml` and its PageModel at `/Sessions/{id:long:min(1)}/Coach` with `sourceId` in the query. Follow the authentication and no-store response pattern in `Pages/Sessions/Details.cshtml.cs`. Include a back link with both keys. Keep the session page fast by preparing only when Coach opens.
- GET prepares a read-only preview from saved Settings. Keep personal text out of query strings, cookies, TempData and logs. Save reusable options through the antiforgery-protected Settings form.
- Compose one string from the effective prompt including the fixed formatting instructions, a blank line, an opening three-backtick fence marked `json`, LF, serialized JSON, LF and the closing fence. Use Razor-encoded read-only textareas for the combined message and the separate prompt and JSON values. Never inject raw user content into scripts or HTML. Display actual session counts, included sections, partial warnings and message size.
- Use the local `wwwroot/js/coach.js` script for the session and preview pages. **Get AI analysis** starts a clipboard write on the click, using the message from the authorized, no-store preparation handler. Open the configured chat after the clipboard write succeeds. Keep the prompt and data out of the chat URL. On denial or unsupported clipboard access, open the selectable preview for manual copying. The preview also offers explicit copy and chat controls.
- Download the exact JSON textarea value using a UTF-8 `application/json` Blob and revoke the object URL after initiating download. Use a safe filename such as `coach-2026-12-20.json` or `coach-session.json`. No second archive read between preview and download. Offer a summaries-only checkbox and lower history counts without automatic truncation.
- Reuse existing styles in `wwwroot/css/site.css`. Use visible labels, keyboard-accessible controls, a live status region and wrapping text on narrow screens. Add a short usage section in the Web README covering notes, paste and save, historical sharing defaults, copy, download, privacy and free chat limits.

### 6. Verify and stop

Use the smallest set of tests that catches meaningful failures. Extend existing coverage where practical. Use the partial `LocalAccountTests` fixture in `WitseeCompanion.Tests/` with `AccountApp`, `CreateClient` and `ReadFormTokenAsync`. See `LocalAccountTests.Baseline.cs` and `LocalAccountTests.Sessions.cs` for archive setup. Use synthetic values only.

| Check | Evidence |
| --- | --- |
| Calculation and serialization | Parse the prepared JSON. Check unequal session sizes, missing versus zero, unit conversion and delta sign. Verify the example arithmetic above. |
| Archive ownership and history | Seed colliding session IDs, another source, a later session and an excluded earlier one. Verify unauthorized lookup fails and no foreign or future measurements enter either comparison. Include a unique private marker in an excluded field and check it never appears. |
| Preferences | Exercise a real Settings form POST with antiforgery. Verify opt-in visibility and direct route access, and confirm settings survive sign-in, stay user-specific and reset on clear-data. |
| Session text and safety | Save notes and paste feedback, reload, then edit or delete one independently. Include unexpected headings, raw HTML and an external image. Verify inert rendering, original text recovery, ownership checks and session cleanup. |
| Context selection | Review a later session with feedback outside the measurement window. Verify the count, cutoff, independent opt-outs, absence of current feedback and a single formatting suffix with a custom prompt. |
| Browser smoke check | Check a first session, an incomplete session and a populated review on desktop and phone widths. Compare pasted JSON with the downloaded file. Deny clipboard permission and try manual copying. Paste plain text and Markdown, reload the saved review and check it appears in the next session's preview. Confirm no outbound AI requests. |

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
6. **Failure cases.** Show actionable messages for missing configuration, authentication failure, quota exhaustion, timeout and malformed output. Never echo raw upstream errors or secrets. Keep the prepared review available to copy. Use a fake HTTP handler to verify destination policy, per-user credentials, request shape, stale previews and failure recovery. Reuse the phase 1 Markdown renderer.
7. **Save the result.** Extend the existing review store with Connected origin, provider and model labels, prompt and schema version and an input revision identifier. Use the same feedback area, edit and delete actions as pasted reviews. Confirm replacement before sending. Recheck ownership and concurrency after the call. Never overwrite a newer edit or erase feedback on failure. Preserve manual paste and all saved text when switching providers.

### Phase 3 — Revision history and progression

- Add immutable revision records under the existing review ID. Preserve the current text during migration. Snapshot edits and regenerations transactionally. Restoring creates a new active version. Select just one active answer per session for context. Cascade deletion to all versions.
- Track contributing session keys and revisions for verifiable inputs. Flag changed or removed measurements. Mark pasted inputs as unknown unless explicitly linked. Stored text can mention old readings. Explain this and support deleting affected reviews.
- Build progression reports from dated goals, active feedback and later measurements. Test version restoration, exclusion of superseded text, changes to source data and account cleanup.

### Phase 4 — Automation and conversations

- Gate automation on an active connected method, explicit consent, a working connection and configured spending or request limits. Require separate explicit consent to send notes, profile or prior feedback automatically. Start with those fields excluded from background requests. On enablement, show which future sessions qualify. Never process the entire existing archive implicitly.
- Follow `Archive/ArchiveSyncWorker.cs` for durable work scheduling. Use a separate queue and worker so provider latency cannot block import. Enqueue only after committed changes. Wait for complete, stable session data. Persist a unique work key per owner, source, session and meaningful measurement revision. Sync timestamps alone must not create work.
- Recheck ownership, consent, method, destination, revision and limits immediately before sending. Cancel pending work on disable, method change, deletion or disconnect. A switch back requires fresh consent. Explain that an already sent request cannot be recalled. Do not save late results for deleted records. Surface ambiguous timeouts for manual review instead of automatically resending.
- Test duplicate syncs, changed measurements, restart recovery and consent revocation with fake time and a fake provider. Keep follow-up conversations scoped to owner, archive source and review. Defer persistent provider memory until isolation, retention and deletion behavior have been verified.
