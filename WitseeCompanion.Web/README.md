# Witsee Companion web host

Witsee Companion is an independent project for self-hosting your Witsee bowling archive.

## Run locally

Run the development profile from the solution root.

```sh
dotnet run --project WitseeCompanion.Web
```

Open http://localhost:5152. Development stores the database and key ring in `WitseeCompanion.Web/App_Data`. Keep development data separate from production data. Supply a certificate to encrypt development keys at rest if needed.

### Test OpenID Connect locally

Trust the ASP.NET Core development certificate and use the HTTPS launch profile. [Development certificate documentation](https://learn.microsoft.com/dotnet/core/tools/dotnet-dev-certs)

```sh
dotnet dev-certs https --trust
dotnet run --project WitseeCompanion.Web --launch-profile "WitseeCompanion.Web HTTPS"
```

Open `https://localhost:7152`. Use that address in **Public base URL** and register `https://localhost:7152/signin-oidc` in your OIDC client's callback settings.

## Create the first administrator

Open http://localhost:5152 and choose a username and a password of at least 8 characters. Then sign in with the new account. The first successful submission creates the administrator and closes setup. For self-hosting, complete setup over HTTPS before making the instance publicly reachable.

## Configure OpenID Connect

Companion supports one OIDC issuer using discovery, a confidential client, authorization code flow, PKCE, and client-secret POST authentication. Username and password sign-in is enabled by default.

1. Sign in as the local admin and open **Administration → OpenID Connect settings**. Check **Enable OIDC**. **Public base URL** defaults to the address Companion sees for this request. Set it to the public HTTPS origin, such as `https://companion.example.com`. If a reverse proxy terminates HTTPS and the form shows an internal address, enter the external HTTPS address.
2. Copy **Callback URL for your provider** into your provider’s redirect URI settings. The value updates as you edit the public base URL and ends with `/signin-oidc`.
3. Assign users to the client in your provider. In Companion, enter the exact issuer, client ID, and secret. Set **Provider name** to the label you want on the sign-in button, such as **Pocket ID**. Choose **Save OpenID Connect settings**. Changes apply immediately.
4. Select **Test connection** and sign in at your provider. Companion verifies the saved configuration through the callback and returns you to settings without creating or linking an account.

The OIDC app session lasts up to eight hours. Changes to the issuer, client, secret, or callback configuration invalidate existing OIDC sessions. Turning off OIDC restores password sign-in and keeps the saved registration for later.

### Link the administrator and optionally turn off passwords

1. Sign in with your local administrator username and password. From **Administration → OpenID Connect settings**, choose **Link your administrator account**, review the steps, and select **Continue to linking**.
2. Verify your password, sign in to the provider, and confirm the account shown. Start here before signing in with the provider from the main login page. The main login page creates a standard Companion account for a new provider identity. An identity already linked to a different account cannot be linked to the administrator.
3. Sign out, then use the provider button to sign back into the same administrator account. Your role, Witsee token, and archived data stay with that account.
4. To require provider sign-in for everyone, check **Disable username and password sign-in** in the OIDC settings and save. The setting applies immediately to new sign-ins. Turn off this setting before changing the active provider.

For recovery when the provider is unavailable, set `Oidc__AllowPasswordRecovery=true` in the service environment and restart Companion. Sign in with the existing administrator password and turn off **Disable username and password sign-in** in Administration. Remove the recovery setting from the service environment and restart again.

### Pocket ID example

In Pocket ID, open **Administration → Clients** and create a **Confidential** client. Register Companion’s exact callback URL and grant the intended users or groups access. Copy the values labeled **Issuer**, **Client ID**, and **Client secret** into Companion. Use the issuer rather than the discovery URL. [Pocket ID client setup](https://pocket-id.org/docs/setup/connect-an-app)

For a provider that publishes token or signing-key endpoints on a separate HTTPS origin, explicitly list the trusted origins using `Oidc__TrustedOrigins__0`, `Oidc__TrustedOrigins__1`, and so on. Use exact origins, without paths. Pocket ID can publish separate internal endpoints when configured to do so. [Pocket ID discovery and endpoints](https://pocket-id.org/docs/reference/oidc)

## Manage users

First-run setup is the only built-in way to create an account with a local password. To add users, grant them access to Companion in your OIDC provider. Each new user gets a standard Companion account on their first successful provider sign-in.

Open **Administration → Users** to see Companion account names, sign-in methods, and roles. Save **User** or **Admin** to change a role. The affected user signs in again on their next request. Companion preserves at least one administrator with a local password. When password sign-in is disabled, it also preserves an administrator linked to the active provider.

- **Clear data** removes the user's Witsee token, queued sync, saved sessions and throws, photos, and preferences. The account, role, and linked sign-ins stay available. Adding a Witsee token again can import sessions Witsee still provides.
- **Delete user** removes the account, its linked sign-ins, and its saved Companion data. Its current sessions expire. If the identity provider still grants the user access, their next OIDC sign-in can create a new standard account.

Both actions show the account name for confirmation and affect only Companion.

## Connect your Witsee account

After signing in, open **Settings** and enter your Witsee API token. Companion verifies it with Witsee before saving it. Use **Verify saved token** to check the connection again or **Remove token** to disconnect this account. For self-hosting, use the HTTPS site when entering credentials.

## Import Witsee history

When automatic sync is enabled, saving a Witsee token queues an initial import. Companion checks for updates to connected accounts every 60 minutes by default. Refresh **Settings → Witsee archive** to see the current status, saved counts, and last successful import. Open **Sessions** to browse imported sessions and throws or review your baseline.

An administrator can change the schedule for every connected account under **Administration → Archive sync**. Enter the **Polling interval (minutes)** and select **Save polling interval**. Changes apply without a restart. **Set the interval to `0` to turn off automatic sync.**

To queue a manual import at any interval, including `0`, select **Sync now** in **Settings**. To look for edits the session list may omit, check **Recheck previously imported sessions** before selecting **Sync now**.

Sessions, throws, calculations, and available visualization data are stored in SQLite. The session pages and baseline read the local archive. Imported history stays available when Witsee is offline, a token is removed, or Witsee stops returning a record.

## Browse sessions and add a ball photo

Open a session card to see its date, throw count, and bowling balls. The session header shows each ball's photo or name. The **Throws** table starts with up to ten throws. Use **Show all throws** to expand it. Customize the columns for your account and select a throw number to see its details.

Companion uses ball IDs and names from Witsee to identify each ball. Photos stay on your server.

Use **Settings → Manage bowling balls** to upload, replace, or remove photos for balls in your archive. Upload a JPEG, PNG, or WebP up to 8 MB and 24 megapixels. Companion stores a private thumbnail for your account and reuses it in other sessions with the same ball ID. You can also choose or reset the default icon color.

## Delete archived history

Open a session and select **Delete session**, or open a throw and select **Delete throw**. Check the named item on the confirmation page and select **Delete from Companion**. This removes only the copy stored on your Companion server. Companion skips that item on later imports from the same Witsee source. Deleting a session also removes its archived throws, personal notes, and AI Coach feedback. Deleting an individual throw keeps the other throws, their original numbers, and the session's notes and feedback. The action works with or without a Witsee connection.

When you replace a token, choose **Same account** to continue syncing to your current archive or **Different account** to start a separate archive. Reconnecting to the same account after removing a token resumes the most recently synced archive. Companion stores one token at a time and keeps the saved history from both archives.

## Use AI Coach after practice

Use **Enable AI Coach on my sessions** on the main Settings page. The checkbox saves as soon as you toggle it, and **Manage AI Coach defaults** appears while AI Coach is enabled. With **Copy and paste** active, **Get AI analysis** copies the prompt and data and opens your preferred AI chat. **Any** copies the review for pasting into the chat of your choice. The default review uses up to five earlier sessions, your eligible earlier baseline, the current session's saved notes, and up to three earlier reviews from the same archive. When ball comparisons are enabled, the export includes available ball names. Earlier notes and your bowler profile are opt-in. Check the message before sending, since past feedback can repeat private information.

The preview offers **Copy prompt and data**, **Copy prompt**, and **Download JSON**. If clipboard access is denied, use the preview to copy the text manually. Companion prepares the review locally. You paste and send the message in your chat. Free chats may limit message size or usage. Reduce the history or review count or use **Summaries only** if the message is too large.

Copy the AI's reply and bring it back with **Paste feedback**, then preview and save it. Plain text and Markdown are accepted. Use **Add notes**, **Edit notes**, or **Edit feedback** to edit on the session page. Use **Cancel** to discard a draft. Disabling AI Coach hides the session controls and preserves saved notes and reviews.

### Send a review from Companion

Choose **Connected AI** as your coaching method in **Settings → AI Coach**. If you need a connection, this opens **AI Connections**. Choose a global provider or use **Manage Personal AI Providers** to add one for your account. Select the destination and model, enter your provider credential if required, and save the connection. **Test** checks the saved provider and model using metadata only and shows the result below the buttons.

[![AI Connections showing a selected model, a masked API key, and a successful connection test](../docs/screenshots/ai-connections.png)](../docs/screenshots/ai-connections.png)

**Manage AI Connections** is available from Settings in **Connected AI** mode. **Copy and paste** shows your preferred chat selection. Use **Manage AI Coach defaults** to change and save the review instructions and which data is shared.

In Connected AI mode, select **Get AI analysis** on the session. Companion sends the saved prompt and selected data to the connected provider, then displays a successful response under **AI Coach feedback**. A successful run replaces any saved feedback for that session. A failed run leaves the existing feedback available. Deleting the connection also deletes the saved credential and switches back to **Copy and paste**.

## Review baseline averages and progression

The home baseline gives each included session equal weight. Open a session and use **Include in baseline** to change whether it counts toward your home averages. Each session still shows its own averages and throw-by-throw progression. Use the dropdown above the chart to switch metrics, or expand the values table for the individual data points.

If session details, throws, or calculations are still missing, the dashboard shows a partial import notice. Averages use the measurements saved so far. Missing visualization samples alone do not affect averages or trigger this notice.

## Configure a self-hosted instance

For the GitHub-release installer, native Debian 13 setup, and backup instructions, use the [Proxmox LXC deployment guide](../deploy/proxmox/README.md).

Provide the following through the service's configuration or environment. Use a private, persistent location for the data directory and restrict it to the service account, for example with mode `0700` on Linux or service-account ACLs on Windows. Deploy the certificate separately from the application and the data directory.

| Environment variable | Value |
| --- | --- |
| `Storage__DataDirectory` | Absolute path outside the web root. The service writes `witsee-companion.db` and the `keys` folder here. |
| `Storage__KeyProtectionCertificatePath` | Absolute path to a PKCS#12 certificate file outside the web root. The certificate must include its RSA private key and be readable by the service account. |
| `Storage__KeyProtectionCertificatePassword` | Certificate password, when required. Supply it through the host's secret configuration. |
| `Storage__KeyProtectionCertificatePasswordFile` | Absolute path to a private password file. It takes precedence over the inline certificate password setting. |
| `Hosting__AllowHttp` | Set to `true` to permit direct browser sign-in over HTTP on a private LAN. Production defaults to secure cookies. |
| `Proxy__KnownProxies__0` | Optional trusted proxy address for forwarded client IP reporting and per-client rate limits. Use successive array indexes for additional proxy addresses. |
| `Proxy__ForwardedForHeaderName` | Client IP header accepted from a configured trusted proxy. Defaults to `X-Forwarded-For`. Use `CF-Connecting-IP` for a trusted Cloudflare Tunnel connector. |
| `AllowedHosts` | Public hostname allowed in incoming Host headers. The reverse proxy preserves that header. |
| `Oidc__PublicBaseUrl` | Optional public HTTPS origin used when no public base URL has been saved in Administration. |
| `Oidc__TrustedOrigins__0` | Optional additional trusted provider HTTPS origin. Use successive array indexes for additional origins. |
| `Oidc__AllowPasswordRecovery` | Defaults to `false`. Set to `true` to temporarily enable username and password sign-in for recovery. |
| `Archive__SyncIntervalMinutes` | Fallback polling interval in minutes before an administrator saves an interval in Companion. Defaults to `60`. Use `0` for manual sync. |
| `Features__ThrowVisualizationPreviews` | Defaults to `false`. Set to `true` to enable the experimental top and side views on throw details. |

### Approve AI provider destinations

Open **Administration → Global AI Providers** to add and edit providers that every user can choose. Global entries can point to private endpoints reachable from Companion. Personal entries belong to one user and use HTTPS with public destinations. Each account supplies its own credential when configuring its connection.

Service configuration under `Coach:Endpoints` also supplies global entries. For example, a Hermes installation reachable over private HTTPS can use the following environment variables.

```ini
Coach__Endpoints__hermes__Kind=Hermes
Coach__Endpoints__hermes__BaseUrl=https://hermes.home.arpa/p/coach/v1
Coach__Endpoints__hermes__Models__0=hermes-agent
```

`Kind` accepts `Hermes`, `OpenAICompatible`, or `Gemini`. Add `Label` to give a destination a display name and additional `Models` entries to approve other model IDs. Hermes defaults to `hermes-agent` when no models are listed. OpenAI-compatible bases must end in `/v1` and may include a profile prefix. For Gemini, use `https://generativelanguage.googleapis.com/v1beta` and list model IDs without the `models/` prefix. Users supply their own keys in Companion. For a server designed to accept requests without credentials, the operator can set `AllowAnonymous` to `true` on an OpenAI-compatible or Hermes entry.

The Companion process must be able to reach the approved address. Use private DNS and a trusted HTTPS certificate when Companion and Hermes are in separate Proxmox LXCs or containers. HTTP is accepted only for an explicitly configured loopback IP such as `http://127.0.0.1:8642/v1` when the services share a network namespace. Approve exact provider addresses you control or trust. For Hermes, a dedicated restricted profile is recommended because the agent can use tools and relay data to an upstream model. [Hermes API server](https://hermesagent.com/docs/user-guide/features/api-server), [Gemini model metadata API](https://ai.google.dev/api/models).

Companion stores credentials using its Data Protection key ring. Keep the database and key ring together when backing up or restoring. Changing the address or provider type of an entry in the UI disconnects accounts using it, and users can connect again with credentials for the new destination.

## Database creation and upgrades

The web host applies the EF Core migrations on startup, before serving requests. To initialize an instance, start it with an empty data directory. Before upgrading, stop the instance and back up the SQLite database and Data Protection key ring together. Include any configured key protection certificate (`.pfx`) and its password if required. If you configured `Storage__KeyProtectionCertificatePasswordFile`, include the file it points to. Keep the backup private. Start the new release with the same storage configuration and keep only one instance pointed at the database.

To add a development migration, use the .NET 10 `dotnet-ef` tool matching the project's EF Core version and select the Development environment.

```sh
dotnet ef migrations add <MigrationName> --project WitseeCompanion.Web --output-dir Data/Migrations -- --environment Development
```
