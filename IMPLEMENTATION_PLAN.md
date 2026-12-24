# Witsee Companion web app implementation plan

Use this file to track implementation. Check off each task after its acceptance criteria pass, and record its commit SHA. Keep one implementation task per commit. Use the existing commit description convention to explain the problem, resulting behavior, and important changes.

## Proposed first release

- Add `WitseeCompanion.Web` to the .NET 10 solution as an ASP.NET Core Razor Pages app. Use responsive, server-rendered pages for desktop and mobile browsers. The web host calls `WitseeCompanionService` through dependency injection. Keep UI, account management, and credential storage in the web host so future iOS and Android clients can use an authenticated backend built on the same service.
- Use ASP.NET Core Identity and EF Core with SQLite for a single-instance self-hosted deployment. A fresh instance prompts the operator to create a local admin using a username and password. Local admin sign-in remains available after OpenID Connect is configured. Any compatible OIDC provider can supply sign-in for regular users. Pocket ID is the documented example.
- Give every account an immutable local user ID. Store the user's protected Witsee token against that ID. Store a validated OIDC issuer and subject as a unique external login mapped to the same local account. Linking the local admin to an OIDC identity keeps the existing account, role, and Witsee token.
- Ship a card-based baseline and progression dashboard, session cards with ball photos, configurable throw tables, and throw details with top and side trajectories. Store each user's baseline inclusion choices in Companion. Support removal of sessions and individual throws. Native apps and their backend API are future work. The first release supports one OIDC issuer at a time, with OIDC configuration changes taking effect after an operator restart.
- Keep a durable copy of each account's imported Witsee sessions, throws, calculations, and available visualization data in SQLite. Import from Witsee through a one-way sync and serve the bowling UI from the local archive. Keep imported history when records disappear upstream, a token is removed, or Witsee is unavailable. Users can delete Companion's own copies.
- Support direct installation on an unprivileged Debian Proxmox LXC as the primary self-hosting target. Offer Docker Compose as another Linux deployment option.

Read more about the framework choices in [ASP.NET Core Identity](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity?view=aspnetcore-10.0) and [Pocket ID client settings](https://pocket-id.org/docs/guides/clients).

## Repository starting point

- `WitseeApi` registers the Refit client. `WitseeAccessTokenHandler` reads a shared bearer token from `WitseeSettings`, which is populated from configuration. The Refit interface currently defines GET operations only. Session DTOs contain ball IDs, and throw DTOs can include a ball name. The current session DTO has no ball image.
- `WitseeCompanion.Api` is a class library. `WitseeCompanionService` creates its own service provider, reads settings files itself, and expands every session with its throws and every throw with its visualization.
- The existing tests use real Witsee requests, including fixed upstream IDs. Keep these as opt-in integration checks and use controlled responses for regressions that need to run without credentials.

## Implementation tasks

### 1. Add the web host and persistent storage

- [x] Complete. Commit `a9fc91b4204c17809ef452c376b5be3254654192`.
- **Depends on** Nothing.
- **Deliverable** Add `WitseeCompanion.Web` to `WitseeCompanion.slnx`. Set up a responsive shared layout and a minimal landing page. Add the SQLite Identity context and initial EF Core migration. Configure a writable data directory outside the web root and a documented migration path for an empty database and subsequent upgrades.
- **Secret storage foundation** Configure ASP.NET Core Data Protection with a stable application name and a persistent key ring in a restricted directory. For production self-hosting, protect the key ring with a certificate supplied separately by the host. Provide development defaults for local runs. Keep the database, key ring, and certificate material out of source control.
- **Done when** The solution builds, the web project starts without OIDC or a Witsee token, and the database and key ring survive a restart. [ASP.NET Core Data Protection configuration](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0)

### 2. Add first-run setup and local admin sign-in

- [x] Complete. Commit `8ae08cc9b2f6ff4b2c3124be38bc23f1675b381c`.
- **Depends on** Task 1.
- **Deliverable** Send first-time visitors to setup. Use Identity to create the initial admin with a username and hashed password. Claim a singleton setup record and create the admin and role membership in one database transaction, so concurrent requests can create only one initial admin and a failed attempt can be retried. Disable setup after the first successful submission.
- **Access rules** Add local sign-in and sign-out. Require authentication by default and an application-owned admin role for admin pages. Expose only the setup and sign-in routes needed for access. Apply antiforgery to state-changing forms, secure production cookies, sign-in and setup throttling, and local-only return URLs. Keep local admin credentials usable independently of the OIDC provider.
- **Done when** A fresh instance can be set up and used without an identity provider. Two simultaneous setup submissions produce one admin. Setup stays closed after restart, and authorization checks cover anonymous access to authenticated pages and admin access with a seeded standard account.

### 3. Move Witsee authentication to individual operations

- [x] Complete. Commit `22ecda440ccc8ed8cf104610c706775fba2dda6c`.
- **Depends on** Nothing. The web integration lands in Task 4.
- **Deliverable** Make `WitseeCompanionService` accept its dependencies through its constructor. Remove its private service provider and settings-file loading, and migrate the existing test fixture from the parameterless constructor. Remove `WitseeApiToken` from runtime settings and replace the shared-token handler with explicit per-request Refit authorization. Keep the Witsee base URL as trusted host configuration and preserve existing serialization and retries.
- **Request flow** Let the host resolve one token per operation and pass it explicitly to the service methods, including any nested requests. Put the bearer header on the individual Refit request. Propagate cancellation, stop before sending if no credential is available, and constrain authenticated traffic to the trusted HTTPS Witsee origin. Redact authorization data and disable automatic redirects for the Witsee client.
- **Compatibility** Preserve the existing fully expanded session result for callers that use it. Migrate the repository's callers in the same commit and document the constructor and credential-input change. Supply live test credentials explicitly from an untracked test secret or environment variable.
- **Done when** Parallel operations with different tokens keep the correct bearer header on every request, including nested calls, and a missing token produces no upstream request. A fake transport verifies these cases without a live secret. [Refit per-call authorization](https://reactiveui.net/documentation/refit/requests/headers/) · [HttpClientFactory handler scopes](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#message-handler-scopes-in-ihttpclientfactory)

### 4. Add per-user Witsee token settings

- [x] Complete. Commit `b746a90dcac48e839ed4f8378e9b5f3b95473109`.
- **Depends on** Tasks 2 and 3.
- **Deliverable** Add an authenticated Settings page to add, verify, replace, or remove a Witsee token. Store one credential record per local user ID, including ciphertext and an updated timestamp. Protect the token with a dedicated Data Protection purpose and bind the protected value to its owner. Derive the owner from the signed-in account on the server. Credential ownership checks apply to admins and standard users alike.
- **Request flow** Read and decrypt the user's token on the server and pass it to `WitseeCompanionService` when needed. The page shows only whether a token is saved. Validate a candidate with a lightweight session-list request before replacing the existing token. Preserve the existing token if validation fails, including during an outage, and make removal explicit. Keep token values out of rendered HTML, cookies, URLs, telemetry, and error output.
- **Done when** A local admin can save, replace, and remove a token without OIDC. The saved token works after restart, a rejected replacement preserves the previous value, and two seeded app accounts can only read or change their own token. A user with a missing or unreadable token can recover through Settings.

### 5. Add responsive session cards and verify Witsee capabilities

- [x] Complete. Commit `a678a1e4bb589629ca0ee55bc2cf6bab7b2e8d82`.
- **Depends on** Task 4.
- **Deliverable** Reuse Task 4's session summaries operation and add a lightweight operation to `WitseeCompanionService` for one session's throws. Show newest sessions as cards with the session name, date, visible throw count, and bowling ball names. Link each card to a simple session summary that Task 6 extends. Use throw metadata when session summaries only have ball IDs. Show all known balls for a multi-ball session and a clear fallback when a ball is unknown.
- **Ball images** Prefer a ball image exposed by the supported integration if available and suitable for display. Otherwise let users attach a photo to a stable ball ID for their own account. Reuse the photo on later cards for that ball. Validate upload size and image format, keep photos account-scoped, and show a placeholder when there is no photo or stable ball identifier.
- **Witsee contract check** Inspect official integration documentation or a sanitized response from an authorized test account. Record whether the integration provides ball details or images and supports session or throw deletion. Use documented routes and explicit permissions for writes. [Witsee mobile app](https://www.witsee.com/mobile-app/)
- **Contract findings** The current client supplies session ball IDs and throw-level ball IDs and names. Witsee documents a ball library and session deletion in its mobile app. Integration endpoints for ball images, session deletion, and throw deletion remain unverified. Companion uses local photo uploads. [Witsee mobile app](https://www.witsee.com/mobile-app/)
- **Done when** A phone and desktop can show single-ball, multi-ball, and unknown-ball sessions as accessible cards, with and without an image. The card list can render from summaries and enrich visible cards as data arrives. Card rendering makes no visualization requests.

### 6. Add session details and customizable throw tables

- [x] Complete. Commit `c71d83f3f12cf0ef59a4119ca03a57bcdf286943`.
- **Depends on** Task 5.
- **Deliverable** Open the session from its card and show its throws in a table. Start with throw number, ball, release speed, release RPM, axis rotation, and axis tilt. Let users select, reorder, and reset columns from the available measurements. Persist the preference per app account so it follows the user across sessions and devices. Link the throw number to a basic detail page that shows the selected throw's metrics after checking session membership. Make the row itself clickable for pointer users.
- **Experience** Keep the throw identifier available on narrow screens and allow the table to scroll horizontally. Show units and clear missing-data cells. Keep column preferences valid as supported metrics change. The baseline panel for this page lands in Task 7 and the full throw detail in Task 8.
- **Done when** A user can customize the defaults on desktop or mobile, reload the table with the same settings, and reset to defaults. Two users retain independent preferences. A direct session link is resolved using the current account's Witsee token.

### 7. Add baseline averages, progression charts, and session inclusion

- [x] Complete. Commit `0bea0367f360440091a56c3a57d202ae2e11d3bd`.
- **Depends on** Tasks 5 and 6.
- **Include in baseline** Add an **Include in baseline** toggle on the session page and save the preference in Companion for the current account and session. Calculate inclusion entirely from that local preference, defaulting to included when the user has made no choice. Keep excluded sessions visible in the session cards and available for review.
- **Home dashboard** Place baseline average cards and progression charts above the session cards. Support every meaningful numeric throw measurement the integration exposes, with a few common metrics visible first and the rest reachable through a metric selector. Exclude visualization samples, identifiers, timestamps, and sample indices from averages. Use a shared metric catalog for names, units, and formatting across both pages.
- **Aggregation** For each metric, compute each eligible session's mean from visible throws with a valid value, then average the per-session means across all eligible, available sessions. Each session contributes equally. Plot session means in chronological order and identify each point by its session. Preserve valid zero values, skip missing or invalid samples, and show when a metric has no samples. Report partial history when upstream limits or failures prevent complete coverage. [Witsee's description of per-session baseline averages](https://www.witsee.com/blog/introducing-personal-baselines/)
- **Session dashboard** Reuse the same average cards and chart component on session detail, scoped to the visible throws in that session. Show its per-metric mean and progression by throw order, even when the session is excluded from the home baseline.
- **Performance** Load the cards independently of the history calculation. Reuse throw summaries for ball metadata and aggregates, and bound concurrent upstream requests. Fetch visualization data only on a throw detail page. Provide readable chart labels and a text or tabular equivalent.
- **Done when** The home averages and chart points reflect changes to the Companion setting. Preferences survive a restart, and two users can make different choices for the same session. The session dashboard still shows excluded sessions' own data. Verify equal weighting with sessions of different sizes, missing values and real zeros, and an empty baseline with no included sessions.

- **Display units follow-up** Settings saves Imperial or Metric per account and defaults to Imperial. Companion calculates averages using Witsee values and applies display conversions in the dashboards, throw table, and throw details. The mappings cover speed, PAP offsets, loft, bounce distance, approach length, swing and release height, and the skid, hook, and roll phases. Imperial lengths use feet and fractional inches. Archived throw samples show timing in seconds and release spin in RPM, so those measurements use the same units in both display systems. [Witsee’s loft and total bounce examples](https://www.witsee.com/blog/loft-and-total-bounce-in-witsee/)

### 8. Add throw details with top and side trajectory views

- [ ] Complete. Commit SHA pending.
- **Depends on** Tasks 5 and 6.
- **Deliverable** Expand the throw detail page to show the throw number, ball, and all available calculations grouped with their units. Use separate on-demand service calls for calculations and visualization. Verify that the throw belongs to the requested session before displaying either.
- **Trajectory** Confirm the orientation and units of Witsee's position samples using documentation or known sample throws. Draw the lateral curve over a schematic lane in the top view. In the side view, show the recorded swing, release, loft, and bounces, with a flat profile once the ball settles on the lane. Use the account's display-unit preference for trajectory distances and any weight data the integration supplies. Keep both plots readable on a phone, with labeled axes, consistent direction of travel, and a brief text summary. Keep the measurements usable when visualization is absent or contains too few valid points.
- **Done when** Opening one throw shows its measurements and both projections where available. A known sample verifies the lateral and vertical axes. Missing visualization and mismatched session/throw IDs are handled without affecting other views.
- **Preview availability** The lane previews are disabled by default while live validation is pending. The host setting `Features__ThrowVisualizationPreviews` enables them for testing.
- **Progress** The throw page loads grouped measurements and renders estimated top and side views using the proposed X lateral, Y vertical, and Z down-lane convention. A controlled sample checks projection and unit conversion. Companion uses raw position units when the samples cannot be matched to Witsee's loft measurement. A live sample is still needed to verify the coordinate orientation, event indices, and source distance scale. [Witsee's explanation of loft](https://www.witsee.com/blog/loft-and-total-bounce-in-witsee/)

### 9. Store and import Witsee history in SQLite

- [x] Complete. Commit `98b6d74d31ddde8c6d9b30c09a19e6a8243b1933`.
- **Depends on** Tasks 1, 3, 4, and the existing paginated read operations. Visualization previews may stay disabled during import.
- **Archive ownership** Store each imported session and throw against the local app account and a stable local Witsee source. Reuse the source when the credential is unchanged. Match a replacement credential to an existing source only when the upstream account identity is verified. Preserve existing sources when credentials are removed or replaced. Use stable upstream IDs within a source for deduplication and verify throw membership.
- **Initial import** Read all accessible session and throw pages through `WitseeCompanionService`. Persist session metadata, throw measurements, and available detailed calculations and visualization samples in their original units. Record which parts were imported so an unavailable calculation or visualization can be retried independently. Import only authorized data the API exposes at the time of the run.
- **Subsequent sync** Fetch new sessions and throws, retry missing details, and refresh records when the API provides a reliable change signal. If the integration supplies no usable change cursor, page through session summaries for discovery and compare them with the archive. Provide a recheck path for edits that the summary cannot detect. Import writes must be idempotent, bounded, and safe to resume after a failure or restart.
- **Retention** Keep archived records when a later response omits them or Witsee returns a missing-record error. Preserve previously imported measurements when a refresh is incomplete. Record last successful sync and partial failures without turning remote absence into local deletion.
- **Done when** An initial import persists a multi-page fixture. A repeat run adds new records without duplicating existing ones. The imported session, throws, and available visualization survive a restart and can still be read from SQLite after those items disappear from upstream responses.

### 10. Browse and refresh the local archive

- [x] Complete. Commit `742f5955a735a2ca581443ebf8ec1bdae057b2bc`.
- **Depends on** Task 9 and the existing browsing, baseline, and throw detail work in Tasks 5–8.
- **Archive-backed UI** Read session cards, ball metadata, throw tables, throw details, progression charts, and baselines from the signed-in account's SQLite archive. Keep existing unit preferences and Companion baseline choices, and preserve matching ball photo associations when migrating to archive-backed views. Leave previews under their current feature setting.
- **Sync controls** Queue an initial import when an account connects a Witsee token and automatic sync is enabled. Show a **Sync now** action and the latest sync status. Run periodic sync separately from page loads so newly recorded throws can be archived before they disappear from Witsee. **Administration → Archive sync** sets one interval for all connected accounts and applies changes without a restart. The default is 60 minutes, and a value of 0 disables automatic sync. Prevent overlapping sync runs for the same source and bound the number of outbound requests. Browse the last imported state during an outage, credential failure, or in-progress sync.
- **Done when** The account can open its archived sessions and throws, see their averages, and access saved visualization data with Witsee unavailable or the token removed. Opening pages makes no Witsee requests. Sync adds new data to subsequent page loads while preserving prior imports. A second account cannot list or open another account's archive.

### 11. Delete archived sessions and throws from Companion

- [x] Complete. Commit `b0c8af23ed913b17035a91dfdd8c72550a531fd4`.
- **Depends on** Tasks 9 and 10.
- **Deliverable** Offer **Delete from Companion** for an archived session or throw. Confirm the named item and explain that deletion removes Companion's stored copy. A session deletion removes its archived throws, calculations, and visualization. A throw deletion updates counts, charts, and averages without renumbering the remaining throws. Preserve the original in Witsee.
- **Prevent re-import** In the same database transaction, store the minimum source and item identifiers needed to skip the deleted record during later imports. Apply a session deletion to all its throws and scope the record to the local owner and source.
- **Authorization and retries** Derive the owner from the signed-in account, verify local membership before deleting a throw, require antiforgery, and keep repeated submissions safe. The action operates against SQLite and works when Witsee is unavailable.
- **Done when** Deleting a local session or throw removes the archived payload and its effect on views, survives restart, and affects only the owner. A later successful sync skips the deleted record even if Witsee still returns it.

### 12. Configure OpenID Connect and sign-in

- [x] Complete. Commit `dedc7fe19dc240fcd7076d02f73c777e406b8f4f`.
- **Depends on** Task 2. Follow the bowling UI tasks in the proposed release order so newly provisioned users can immediately configure and use Witsee.
- **Deliverable** Add an admin-only settings page for the enabled state, provider name, issuer, client ID, client secret, and public base URL. Store the secret with Data Protection under a purpose distinct from Witsee tokens. Prefill the public base URL from the current request when there is no saved or host-configured value. Show the exact callback URL using the public HTTPS base URL, for example `https://companion.example.com/signin-oidc`. Display saved and active status so operators can tell when a restart is pending. Keep local sign-in available by default if the provider is disabled, unreachable, or misconfigured.
- **Provider integration** Use an OIDC confidential client, discovery, and the ASP.NET Core OIDC middleware with authorization code flow and PKCE. Keep issuer, audience, signature, lifetime, state, and nonce validation enabled. Request only claims needed for sign-in and issue the app's own Identity cookie. Constrain discovery and back-channel requests to trusted HTTPS origins, disable redirects, and require explicit host configuration for any additional provider origin. Keep credentials and protocol tokens out of logs and app cookies.
- **Provisioning** Use the validated `(issuer, sub)` pair as the unique external login. Atomically find or create a standard local account on sign-in, including when two callbacks arrive together. The provider controls who may sign in to its client. App roles come from Identity. The verified issuer and subject identify the local account. Document app-session expiry and invalidate affected OIDC sessions when the provider configuration changes.
- **Done when** A non-admin cannot view or modify provider configuration. A provider-neutral OIDC test client can sign in to a standard account using the configured HTTPS callback, and repeat sign-in resolves the same local account. Document Pocket ID as an example provider. With the default password setting, a disabled or failing provider leaves local admin sign-in usable. [Pocket ID discovery and endpoints](https://pocket-id.org/docs/reference/oidc) · [ASP.NET Core OIDC web authentication](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-oidc-web-authentication?view=aspnetcore-10.0)

### 13. Link an OIDC identity to the existing local admin

- [x] Complete. Commit `7aec843af3763717d5624f26c5f46887672559a7`.
- **Depends on** Task 12.
- **Deliverable** From admin account settings, require fresh local password verification and start an explicit OIDC link flow. Bind the short-lived callback state to the current local admin, the active provider configuration, and the link operation. After successful validation, show the returned identity and require confirmation before writing the unique external login mapping. The normal sign-in flow stays separate and never infers a link from matching account claims.
- **Account continuity** Keep the admin's local ID, role, token, and password credential intact. Reject an identity already linked to another account. Document that the admin should start with linking before using normal OIDC sign-in, which provisions a standard account.
- **Password sign-in** Allow an administrator who has signed in with the active provider to disable username and password sign-in for the instance. Preserve the password credential and provide a host-controlled recovery setting. Require password sign-in to be enabled before changing the provider configuration.
- **Done when** The admin can sign in either way and reach the same settings and bowling data. An already-linked identity, stale link, or callback in a different local session fails without changing either account. Disabling passwords hides the form and rejects direct password submissions. The host recovery setting restores the local sign-in path.

### 14. Manage user accounts from Administration

- [x] Complete. Commit `dd4a5d440b8b83855fc8e9ce6e530c786485f690`.
- **Depends on** Tasks 11–13.
- **Deliverable** Add a user list under Administration. Show each account’s sign-in name and role. Let an administrator assign **User** or **Admin** using the app’s Identity roles and preserve independent controls for clearing data and deleting the account.
- **Delete data** Clear the selected account's saved Witsee token, archived history, sync state, local deletion records, ball photos, baseline choices, throw table preferences, display units, and other account-specific Companion data. Stop or invalidate in-progress imports before clearing data. Retain the account, role, and linked sign-in.
- **Delete user** Remove the selected account, its credentials and login links, and its related Companion data. Require confirmation that identifies the target for both delete actions.
- **Access and recovery** Require the administrator role for reads and writes. Apply antiforgery, revoke affected sessions after role changes or account deletion, and protect the last administrator with a local password. When password sign-in is disabled, also keep an administrator linked to the active provider. Clear cached account data after deletion.
- **Done when** An administrator can change another account between User and Admin, clear data while retaining sign-in, or delete an account and its related data. A standard user cannot open or submit these actions. A second account keeps its data and the last local administrator remains usable.

### 15. Package and verify native Proxmox LXC hosting

- [ ] Proxmox guest installation and GitHub release publication pending. Native packaging commit `5a80d373964147c09692f562bf4968b506f5849f`.
- **Automation** Publish versioned Linux x64 packages and a checksum-verified installer with GitHub Actions. Run the installer inside an existing unprivileged Debian 13 LXC to install Companion and its dependencies, save the public hostname, register the systemd service and updater, and serve an HTTP origin on port 5080 for an existing HTTPS proxy or Cloudflare Tunnel. Keep production cookies secure across the HTTP proxy hop and offer direct HTTP sign-in on a private LAN through an explicit setting.
- **Console updates** Run `update` in the guest to install the latest stable GitHub release or a checksummed local release archive. Back up the instance before activation, wait for startup migrations through systemd, and roll back the release and SQLite state if startup fails.
- **Updater verification** Verified a fresh Debian 13 install registers the command. Upgraded a disposable systemd guest using simulated GitHub downloads, applied a pending SQLite migration, and preserved existing data and keys. Verified checksum rejection and automatic restoration of the running release and database after a failed startup.
- **Installer verification** Validated the workflow with actionlint. Installed the release into two disposable Debian 13 guests without Nginx, using the default all-IPv4 bind and an explicit loopback override. Confirmed the updater, verified the secure setup form with simulated Cloudflare headers, and created an administrator over HTTPS through Nginx in a separate container. Verified both the hostname prompt and the unattended flag save the supplied hostname and allow the setup page at that host. Verified first-run setup and secure sign-in through an external HTTPS proxy using the HTTP origin without forwarded scheme headers or a trusted proxy address.
- **Local verification** The Linux x64 package ran under systemd in a disposable Debian 13 container with ASP.NET Core Runtime 10.0.16 and an Nginx HTTPS proxy. Verified first-run setup, the public OIDC callback URL, a fixture session and throw import, and backup restore with saved-token decryption and access to history missing from the current fixture response. Use the [Proxmox acceptance checks](deploy/proxmox/README.md#proxmox-acceptance-checks) on the actual guest.
- **Depends on** Tasks 1–14.
- **Deliverable** Use an unprivileged Debian 13 LXC guest on Proxmox VE as the reference target. Provide Linux publish instructions, a sample `systemd` unit that runs the app as a dedicated non-root user, and a short install and upgrade guide. Install the .NET 10 ASP.NET Core Runtime inside the guest and deploy the app directly as a service. Keep binaries separate from the writable SQLite database and Data Protection key ring. Supply the key-protection certificate through restricted host configuration. Complete first-run setup before making the instance publicly reachable. [Proxmox container documentation](https://github.com/proxmox/pve-docs/blob/master/pct.adoc) · [Install .NET on Debian](https://learn.microsoft.com/en-us/dotnet/core/install/linux-debian) · [Run ASP.NET Core under systemd](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/linux-nginx?view=aspnetcore-10.0)
- **Networking and backups** Put Kestrel behind the operator's HTTPS reverse proxy and document the trusted proxy address and OIDC callback URL. Default to local storage on the guest's root disk for SQLite and the key ring. Document backup and restore of those files and the certificate, including separate backups for anything on host bind mounts. Keep the same application-data paths across upgrades. [Proxmox backup and restore documentation](https://github.com/proxmox/pve-docs/blob/master/vzdump.adoc)
- **Done when** On a fresh unprivileged Proxmox LXC guest, start the service with standard guest settings, create the local admin, configure a Witsee token, and verify the dashboard, session card, and throw views. Enable an OIDC provider behind the HTTPS proxy and verify sign-in and admin linking. Reboot the guest and verify the service starts automatically and saved tokens still work. Restore a backup and verify the imported bowling archive is usable, including a session that is no longer returned by Witsee. Document the tested guest version.

### 16. Package and verify Docker Compose hosting

- [ ] Complete. Commit SHA pending.
- **Depends on** Tasks 1–14.
- **Deliverable** Add a Docker image and a minimal Compose example for one instance. Document the persistent SQLite and key-ring paths, separately mounted certificate and its password, public base URL, and HTTPS reverse proxy. Complete first-run setup before making the instance publicly reachable. Configure forwarded headers to trust the actual proxy. Document OIDC client creation, exact callback registration, client access rules, settings activation by restart, and admin linking. Use Pocket ID as an example.
- **Operations** Document upgrades and EF migrations, backup and restore of the SQLite database and Data Protection keys and certificate, how to disable OIDC using local administrator access, and recovery when a token can no longer be decrypted. Include the transition from `Witsee:WitseeApiToken` to each user's Settings page. Leave sample credentials empty.
- **Done when** On a clean deployment, set up the admin, view the admin's sessions on desktop and mobile, configure an OIDC provider, sign in as another user with a different token, and link the original admin. Recreate the container against the same volumes and verify both accounts retain their settings. Restore a backup and verify that saved credentials and imported bowling history are available. [ASP.NET Core reverse proxy configuration](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

## Future native clients

Keep Witsee-facing logic in the existing service libraries. When native clients are needed, add a small authenticated JSON API over the local archive and reuse the local account, token store, and sync service. Decide the native sign-in and session flow at that point, including how a native client will sign in to a self-hosted instance without an OIDC provider.
