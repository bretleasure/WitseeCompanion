# Witsee Companion

Witsee Companion is a self-hosted bowling journal for [Witsee](https://www.witsee.com/) users. It imports sessions, throws, and sensor measurements into SQLite so you can review your history even when Witsee is offline.

- Compare session averages with your personal baseline and choose which sessions count toward it.
- Review individual throws and [optionally enable experimental trajectory previews](WitseeCompanion.Web/README.md#configure-a-self-hosted-instance) for top and side views.
- Customize measurement units, throw table columns, and ball photos for each account.

Sync runs one way. A session that disappears from Witsee stays in your archive. You can [delete your local copy](WitseeCompanion.Web/README.md#delete-archived-history) without changing anything in Witsee.

## Quick start with Docker

With Docker Compose and Linux containers installed, run the following commands.

```sh
git clone https://github.com/bretleasure/WitseeCompanion.git
cd WitseeCompanion
docker compose up --build -d
```

Open <http://localhost:5080> on the Docker host. Create the first administrator, sign in, and enter your Witsee API token in **Settings**. The first sync starts automatically with the default settings. Use **Sync now** to request another import.

The default installation listens on loopback. Before sharing the app, complete administrator setup and [configure an HTTPS proxy](docs/installation.md#docker-behind-an-https-proxy). Back up [both Docker volumes](docs/installation.md#update-and-back-up-docker) together to preserve the database and the keys needed to read saved credentials.

## Installation and administration

| Guide | Topics |
| --- | --- |
| [Installation](docs/installation.md) | Docker, Debian 13, local development, and published .NET builds |
| [Web host](WitseeCompanion.Web/README.md) | Local accounts, OpenID Connect, sync settings, and archive management |
| [Debian and Proxmox](deploy/proxmox/README.md) | Native service, reverse proxy, upgrades, and recovery |

## Development

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from the repository root.

```sh
dotnet test WitseeCompanion.slnx --configuration Release
dotnet run --project WitseeCompanion.Web
```

The development site runs at <http://localhost:5152> and stores data under `WitseeCompanion.Web/App_Data`. Tests use temporary databases and simulated Witsee responses by default. Leave `WITSEE_LIVE_API_TOKEN` unset unless you intend to run the [live API tests](WitseeCompanion.Api/README.md#live-integration-tests).

See [how the archive works](docs/architecture.md) for the project layout, import process, and data ownership rules.

## License

Witsee Companion is source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE).

You can self-host, modify, and share Witsee Companion for noncommercial purposes. If you share a copy, include the license or its [official URL](https://polyformproject.org/licenses/noncommercial/1.0.0) and pass along any required notices. Commercial use, including selling copies or offering paid hosting, requires separate permission.
