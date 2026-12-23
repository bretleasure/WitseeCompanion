# Witsee Companion web host

## Run locally

Run the development profile from the solution root.

```sh
dotnet run --project WitseeCompanion.Web
```

Open http://localhost:5152. Development stores the database and key ring in `WitseeCompanion.Web/App_Data`. Keep development data separate from production data. Supply a certificate to encrypt development keys at rest if needed.

## Create the first administrator

Open http://localhost:5152 and choose a username and a password of at least 8 characters. Then sign in with the new account. The first successful submission creates the administrator and closes setup. For self-hosting, complete setup over HTTPS before making the instance publicly reachable.

## Connect your Witsee account

After signing in, open **Settings** and enter your Witsee API token. Companion verifies it with Witsee before saving it. Use **Verify saved token** to check the connection again or **Remove token** to disconnect this account. For self-hosting, use the HTTPS site when entering credentials.

## Import Witsee history

Open **Settings** and select **Import history now** to store accessible sessions, throws, calculations, and available visualization data in SQLite. Later imports add new records and retry incomplete ones. Select **Recheck previously imported sessions** to check for edits the session list may omit.

Imported history stays in the archive when a token is removed or a record disappears from Witsee. Settings shows the saved counts and import status. The session pages continue to read live data until the archive-backed views are implemented.

## Browse sessions and add a ball photo

Open a session card to see its date, throw count, and bowling balls. Use **Add photo** beside an identified ball to upload a JPEG, PNG, or WebP up to 8 MB and 24 megapixels. Companion stores a private thumbnail for your account and reuses it in other sessions with the same ball ID. The **Throws** table lets you choose or reorder columns for your account. Open a throw by selecting its number.

The current integration client reads session ball IDs and throw-level ball IDs and names. Witsee documents a ball library and session deletion in its mobile app. Public integration documentation or an authorized live sample confirming a ball image route or deletion operation was unavailable during this task. The Companion uses local photo uploads and the existing read operations. [Witsee mobile app](https://www.witsee.com/mobile-app/)

## Review baseline averages and progression

The home baseline gives each included session equal weight. Open a session and use **Include in baseline** to change whether it counts toward your home averages. Each session still shows its own averages and throw-by-throw progression. Use **Progression metric** to switch charts, or expand the values table for the individual data points.

If Witsee returns a partial page or a session’s throws cannot be loaded, Companion marks the baseline as partial and uses the available measurements.

## Configure a self-hosted instance

Provide the following through the service's configuration or environment. Use a private, persistent location for the data directory and restrict it to the service account, for example with mode `0700` on Linux or service-account ACLs on Windows. Deploy the certificate separately from the application and the data directory.

| Environment variable | Value |
| --- | --- |
| `Storage__DataDirectory` | Absolute path outside the web root. The service writes `witsee-companion.db` and the `keys` folder here. |
| `Storage__KeyProtectionCertificatePath` | Absolute path to a PKCS#12 certificate file outside the web root. The certificate must include its RSA private key and be readable by the service account. |
| `Storage__KeyProtectionCertificatePassword` | Certificate password, when required. Supply it through the host's secret configuration. |
| `Features__ThrowVisualizationPreviews` | Defaults to `false`. Set to `true` to enable the experimental top and side views on throw details. |

## Database creation and upgrades

The web host applies the EF Core migrations on startup, before serving requests. To initialize an instance, start it with an empty data directory. To upgrade, stop the instance, back up its SQLite database and Data Protection key ring, retain the certificate that protects the key ring, then start the new release with the same storage configuration. Keep only one instance pointed at the database.

To add a development migration, use the .NET 10 `dotnet-ef` tool matching the project's EF Core version and select the Development environment.

```sh
dotnet ef migrations add <MigrationName> --project WitseeCompanion.Web --output-dir Data/Migrations -- --environment Development
```
