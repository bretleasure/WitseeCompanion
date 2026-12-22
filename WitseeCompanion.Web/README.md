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
