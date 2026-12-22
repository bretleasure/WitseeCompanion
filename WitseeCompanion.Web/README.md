# Witsee Companion web host

## Run locally

Run the development profile from the solution root.

```sh
dotnet run --project WitseeCompanion.Web
```

Open http://localhost:5152. Development stores the database and key ring in `WitseeCompanion.Web/App_Data`. Keep development data separate from production data. Supply a certificate to encrypt development keys at rest if needed.

## Create the first administrator

Choose a random one-time setup secret and set `Setup__Secret` in the environment of the app process. For a local PowerShell session, start the app from that same session.

```powershell
$env:Setup__Secret = Read-Host "Paste a random one-time setup secret"
dotnet run --project WitseeCompanion.Web
```

Open http://localhost:5152 and enter that secret, a username, and a password of at least 15 characters. Then sign in with the new account. For self-hosting, supply the secret through the service's protected configuration and complete setup over HTTPS. Remove the setup secret from the service configuration once the account exists. The app records completion in SQLite and hides setup on subsequent visits.

## Configure a self-hosted instance

Provide the following through the service's configuration or environment. Use a private, persistent location for the data directory and restrict it to the service account, for example with mode `0700` on Linux or service-account ACLs on Windows. Deploy the certificate separately from the application and the data directory.

| Environment variable | Value |
| --- | --- |
| `Storage__DataDirectory` | Absolute path outside the web root. The service writes `witsee-companion.db` and the `keys` folder here. |
| `Storage__KeyProtectionCertificatePath` | Absolute path to a PKCS#12 certificate file outside the web root. The certificate must include its RSA private key and be readable by the service account. |
| `Storage__KeyProtectionCertificatePassword` | Certificate password, when required. Supply it through the host's secret configuration. |

## Database creation and upgrades

The web host applies the EF Core migrations on startup, before serving requests. To initialize an instance, start it with an empty data directory. To upgrade, stop the instance, back up its SQLite database and Data Protection key ring, retain the certificate that protects the key ring, then start the new release with the same storage configuration. Keep only one instance pointed at the database.

To add a development migration, use the .NET 10 `dotnet-ef` tool matching the project's EF Core version and select the Development environment.

```sh
dotnet ef migrations add <MigrationName> --project WitseeCompanion.Web --output-dir Data/Migrations -- --environment Development
```
