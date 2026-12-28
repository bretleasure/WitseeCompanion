[![Witsee Companion banner showing the Sessions dashboard on desktop and mobile beside a bowling ball on a lane](docs/screenshots/readme-banner.jpg)](#screenshots)

**Unofficial project.** Witsee Companion is independently developed. Witsee Tech, UAB, the maker of the Witsee Shot Insight sensor, does not sponsor or endorse this project and has no affiliation with it.

Witsee Companion is a self-hosted bowling journal for the [Witsee Shot Insight sensor](https://www.witsee.com/). Record your throws with the Witsee app, then use your Witsee API token to import available sessions, throws, and measurements into a local SQLite archive. You can review saved history even when Witsee is offline.

## Table of contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Install Companion on a server](#install-companion-on-a-server)
- [Install on your phone](#install-on-your-phone)
- [Sign in and add users](#sign-in-and-add-users)
- [Sync your Witsee history](#sync-your-witsee-history)
- [Data and privacy](#data-and-privacy)
- [Development](#development)
- [Contributing and sponsorship](#contributing-and-sponsorship)
- [License](#license)

## Features

- **Sync your Witsee history.** Import sessions, throws, and available measurements using your Witsee API token. Set an automatic sync interval, sync on demand, or recheck previously imported sessions for changes. Settings shows sync status, saved counts, and the last successful import.
- **Keep a local archive.** Browse saved history even if Witsee is unavailable, you disconnect your account, or a session disappears from Witsee. Sync runs one way, from Witsee to Companion. Delete individual throws or whole sessions from your local archive while leaving the originals in Witsee. Later syncs from the same source skip those deleted items. [Archive management](WitseeCompanion.Web/README.md#delete-archived-history)
- **Track progress over time.** Chart session averages over time and choose which sessions count toward your personal baseline. Open a session to see its averages and how each measurement changes from throw to throw.
- **Keep practice notes and feedback.** Enable [AI Coach](WitseeCompanion.Web/README.md#use-ai-coach-after-practice) to write personal notes, prepare a session review for a chat of your choice or request feedback from a connected provider.
- **Review individual throws.** See readings such as release speed, rev rate, axis rotation, axis tilt, and approach timing when Witsee provides them. Choose and reorder the columns in the throw table and switch between imperial and metric units. An optional experimental preview shows the ball path from above and from the side when enough position data is available. [Enable trajectory previews](WitseeCompanion.Web/README.md#configure-a-self-hosted-instance)
- **Recognize your bowling balls.** See which balls you used in a session and upload private photos that Companion reuses across sessions in the same archive source.
- **Share one server with separate accounts.** The first administrator signs in with a local username and password. Add users through an optional OpenID Connect provider. Each account has its own Witsee connection, archive, photos, and preferences. Administrators can manage roles, clear users’ saved data, and remove accounts. [Account administration](WitseeCompanion.Web/README.md#manage-users)
- **Use it on desktop or mobile.** Open Companion in your browser or install it on your phone’s home screen as a web app over HTTPS. [Phone installation](#install-on-your-phone)

## Screenshots

The screenshots use synthetic sessions, measurements, and AI feedback.

### Desktop

[![Sessions dashboard with a baseline chart and six cards showing ball previews, throw counts, average RPM, and average release speed](docs/screenshots/sessions-dashboard.png)](docs/screenshots/sessions-dashboard.png)

[![Session details with a release speed chart and a throw table showing ball photos and imperial lengths](docs/screenshots/session-throws.png)](docs/screenshots/session-throws.png)

[![AI Coach on a session with personal notes, saved feedback from a connected provider, and a measurable goal for the next practice](docs/screenshots/session-ai-coach.png)](docs/screenshots/session-ai-coach.png)

### Mobile

<p align="center">
  <a href="docs/screenshots/mobile-dashboard.png"><img src="docs/screenshots/mobile-dashboard.png" alt="Mobile dashboard with a baseline chart and a card showing throw count, average RPM, and average release speed" width="38%"></a>
  &nbsp;&nbsp;
  <a href="docs/screenshots/mobile-throws.png"><img src="docs/screenshots/mobile-throws.png" alt="Expanded mobile throw table with pinned throw numbers, ball photos, and ball names where no photo is available" width="38%"></a>
</p>

<p align="center"><sub>Sessions dashboard and throw table on mobile</sub></p>

## Install Companion on a server

You can run the Companion server in Docker or install it directly on a Debian instance. Choose one of the following setup paths.

### Run with Docker

Use Docker Compose on a host that runs Linux containers. Compose builds the app and keeps its data in Docker volumes. The setup guide includes the launch commands, HTTPS proxy setup, and backups. [Docker setup](docs/installation.md#install-with-docker)

### Install directly on Debian

Use a Debian 13 amd64 instance with systemd. It can be a physical machine, a virtual machine, or a system container such as a Proxmox LXC guest. Run the release installer inside the Debian instance to set up Companion as a systemd service. [Debian installation](docs/installation.md#install-from-a-github-release) · [Proxy setup, upgrades, and recovery](deploy/proxmox/README.md)

For local development or a custom .NET deployment, see [Run from source](docs/installation.md#run-from-source) or [Run a published .NET build](docs/installation.md#run-a-published-net-build).

Once the server is running, open its address to create the first administrator. For a shared instance, use HTTPS and restrict access until setup is complete.

## Install on your phone

Open your Companion server's HTTPS address on your phone to install it as a web app.

- **iPhone (Safari)** — Open **Share**, tap **Add to Home Screen**, turn on **Open as Web App** if shown, and tap **Add**. [Apple instructions](https://support.apple.com/guide/iphone/open-as-web-app-iphea86e5236/ios)
- **Android (Chrome)** — Open the three-dot menu and choose **Install app**. If Chrome shows **Install and create shortcut** or **Add to home screen**, select it and choose **Install**. [Chrome instructions](https://support.google.com/chrome/answer/9658361?co=GENIE.Platform%3DAndroid&hl=en-EN)

Tap the **Witsee Companion** icon on your home screen to launch it in its own window without the browser toolbar. Your phone still needs to be able to reach your Companion server.

## Sign in and add users

Companion uses local username and password sign-in by default. First-run setup creates the local administrator. To add more users, [configure OpenID Connect (OIDC)](WitseeCompanion.Web/README.md#configure-openid-connect) and grant them access through your provider. Companion creates a standard account for each new user on their first successful OIDC sign-in.

With OIDC enabled, you can offer both sign-in methods or [require provider sign-in](WitseeCompanion.Web/README.md#link-the-administrator-and-optionally-turn-off-passwords). Each user enters their own Witsee API token in **Settings** to import bowling history.

## Sync your Witsee history

Open **Settings**, enter your Witsee API token, and select **Save token**. With automatic sync enabled, saving the token queues the first import. Companion checks for updates every 60 minutes by default. Check **Settings → Witsee archive** for sync status and saved counts, then open **Sessions** to browse imported sessions and throws or review your baseline.

To change the schedule for all connected accounts, go to **Administration → Archive sync**, enter a **Polling interval (minutes)**, and select **Save polling interval**. **Set the interval to `0` to turn off automatic sync.** You can still select **Sync now** in **Settings** whenever you want to import manually.

Future imports depend on Witsee’s API and your account access.

## Data and privacy

Use your own authorized Witsee API token. Before importing, keeping or sharing data, check that you have permission under the [Witsee Terms of Use](https://cdn.witsee.com/docs/Terms_of_use.pdf). If you share a Companion server, give each person a separate account and keep your tokens private.

AI Coach is optional and starts disabled. **Copy and paste** prepares a review locally for you to share. With **Connected AI**, selecting **Get AI analysis** sends your prompt and selected session data to your configured provider. Check **Settings → AI Coach → Manage AI Coach defaults** first. Reviews can include personal notes, previous feedback and ball names. The provider’s privacy, retention and billing terms apply.

## Development

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from the repository root.

```sh
dotnet test WitseeCompanion.slnx --configuration Release
dotnet run --project WitseeCompanion.Web
```

The development site runs at <http://localhost:5152> and stores data under `WitseeCompanion.Web/App_Data`. Tests use temporary databases and simulated Witsee responses by default. Leave `WITSEE_LIVE_API_TOKEN` unset unless you intend to run the [live API tests](WitseeCompanion.Api/README.md#live-integration-tests).

See [how the archive works](docs/architecture.md) for the project layout, import process, and data ownership rules.

## Contributing and sponsorship

Bug reports, ideas and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for the contribution terms and how to get started.

[Sponsor Bret Leasure](https://github.com/sponsors/bretleasure) to help maintain Witsee Companion. Sponsorship is voluntary and grants no commercial license, exclusive features or priority support.

## License

Witsee Companion is source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE).

You can self-host, modify and share Witsee Companion for noncommercial purposes. If you share a copy, include the license or its [official URL](https://polyformproject.org/licenses/noncommercial/1.0.0) and pass along the [required attribution](NOTICE). Commercial use, including selling copies or offering paid hosting, requires separate permission.

Third-party components retain their own licenses. Preserve the applicable [third-party notices](THIRD-PARTY-NOTICES.txt) when redistributing them.

The Companion license grants no additional rights to Witsee’s services, software, sensor data or application-generated content. Witsee and other product names and trademarks belong to their respective owners.
