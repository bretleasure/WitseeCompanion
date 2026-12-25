# Witsee Companion

Witsee Companion is a self-hosted bowling journal for the [Witsee Shot Insight sensor](https://www.witsee.com/). Record your throws with the Witsee app, then use your Witsee API token to import available sessions, throws, and measurements into a local SQLite archive. You can review saved history even when Witsee is offline.

This project is independent of Witsee Tech, UAB. Support is best effort.

## Screenshots

The screenshots use synthetic sessions and measurements.

### Desktop

[![Sessions dashboard with personal baseline averages, a release speed progression chart, and six session cards](docs/screenshots/sessions-dashboard.png)](docs/screenshots/sessions-dashboard.png)

[![Session detail with average measurements, a throw-by-throw release speed chart, and a configurable throw table](docs/screenshots/session-throws.png)](docs/screenshots/session-throws.png)

### Mobile

<p align="center">
  <a href="docs/screenshots/mobile-dashboard.png"><img src="docs/screenshots/mobile-dashboard.png" alt="Mobile dashboard with a baseline chart and a session card" width="38%"></a>
  &nbsp;&nbsp;
  <a href="docs/screenshots/mobile-throws.png"><img src="docs/screenshots/mobile-throws.png" alt="Mobile throw table with pinned throw numbers and horizontally scrollable measurements" width="38%"></a>
</p>

<p align="center"><sub>Sessions dashboard and throw table on mobile</sub></p>

## Install on your phone

Open your Companion server's HTTPS address on your phone to install it as a web app.

- **iPhone (Safari)** — Open **Share**, tap **Add to Home Screen**, turn on **Open as Web App** if shown, and tap **Add**. [Apple instructions](https://support.apple.com/guide/iphone/open-as-web-app-iphea86e5236/ios)
- **Android (Chrome)** — Open the three-dot menu and choose **Install app**. If Chrome shows **Install and create shortcut** or **Add to home screen**, select it and choose **Install**. [Chrome instructions](https://support.google.com/chrome/answer/9658361?co=GENIE.Platform%3DAndroid&hl=en-EN)

Tap the **Witsee Companion** icon on your home screen to launch it in its own window without the browser toolbar. Your phone still needs to be able to reach your Companion server.

## Table of contents

- [Install on your phone](#install-on-your-phone)
- [Overview](#overview)
- [Quick start with Docker](#quick-start-with-docker)
- [Sign in and add users](#sign-in-and-add-users)
- [Sync your Witsee history](#sync-your-witsee-history)
- [Installation and administration](#installation-and-administration)
- [Development](#development)
- [License](#license)

## Overview

- Compare session averages with your personal baseline and choose which sessions count toward it.
- Review individual throws and [optionally enable experimental trajectory previews](WitseeCompanion.Web/README.md#configure-a-self-hosted-instance) for top and side views.
- Customize measurement units, throw table columns, and ball photos for each account.

**Sync runs one way, from Witsee to Companion.** Changes you make in Companion, including [deleting a session or throw](WitseeCompanion.Web/README.md#delete-archived-history), apply only to your local archive.

A session that disappears from Witsee stays in your archive. Changes to Witsee's API or your account access may interrupt future imports.

## Quick start with Docker

With Docker Compose and Linux containers installed, run the following commands.

```sh
git clone https://github.com/bretleasure/WitseeCompanion.git
cd WitseeCompanion
docker compose up --build -d
```

Open <http://localhost:5080> on the Docker host, create the first administrator, and sign in.

Docker Compose publishes port 5080 on the host's loopback interface by default. For internet access, [use an HTTPS reverse proxy](docs/installation.md#docker-behind-an-https-proxy) and restrict access until administrator setup is complete. With the app stopped, back up [both Docker volumes](docs/installation.md#update-and-back-up-docker) together. They hold the SQLite database, the Data Protection key ring, and the certificate and password needed to open the key ring.

## Sign in and add users

Companion uses local username and password sign-in by default. First-run setup creates the local administrator. To add more users, [configure OpenID Connect (OIDC)](WitseeCompanion.Web/README.md#configure-openid-connect) and grant them access through your provider. Companion creates a standard account for each new user on their first successful OIDC sign-in.

With OIDC enabled, you can offer both sign-in methods or [require provider sign-in](WitseeCompanion.Web/README.md#link-the-administrator-and-optionally-turn-off-passwords). Each user enters their own Witsee API token in **Settings** to import bowling history.

## Sync your Witsee history

Open **Settings**, enter your Witsee API token, and select **Save token**. With automatic sync enabled, saving the token queues the first import. Companion checks for updates every 60 minutes by default. Check **Settings → Witsee archive** for sync status and saved counts, then open **Sessions** to browse imported sessions and throws or review your baseline.

To change the schedule for all connected accounts, go to **Administration → Archive sync**, enter a **Polling interval (minutes)**, and select **Save polling interval**. **Set the interval to `0` to turn off automatic sync.** You can still select **Sync now** in **Settings** whenever you want to import manually.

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
