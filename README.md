# Witsee Companion

Witsee Companion is a self-hosted web app for archiving and reviewing bowling data from [Witsee](https://www.witsee.com/). Connect your Witsee account with an API token to sync sessions, throws, and their measurements into a local SQLite archive. Imported history stays available when Witsee is offline or stops returning it.

Browse individual throws, track how measurements change over a session, and compare session averages against your baseline. Each user can customize the throw table and add photos of their bowling balls. The app supports local accounts and optional OpenID Connect sign-in.

## Ways to run Witsee Companion

| Method | Use it when | Browser address |
| --- | --- | --- |
| [Docker Compose](#install-with-docker) | You have Docker with Linux containers and want it to manage the app and its storage. | `http://localhost:5080` by default |
| [Native Debian service](#install-from-a-github-release) | You want a systemd service on Debian 13 amd64, including a Debian guest on Proxmox. | Your HTTPS hostname |
| [Run from source](#run-from-source) | You want to try the app locally or work on its code with the .NET 10 SDK. | `http://localhost:5152` or `https://localhost:7152` |
| [Published .NET build](#run-a-published-net-build) | You want to configure and run the app yourself on a Linux host with the ASP.NET Core runtime. | Your HTTPS hostname |

For Docker, local development, or a published build, clone the repository and run the commands from its root unless a step specifies another directory.

```sh
git clone https://github.com/bretleasure/WitseeCompanion.git
cd WitseeCompanion
```

## Install with Docker

Use Docker with Linux containers and the [Docker Compose plugin](https://docs.docker.com/compose/install/). Compose builds the image from source with the .NET 10 runtime included.

```sh
docker compose up --build -d
```

Open <http://localhost:5080> on the Docker host and [complete first-run setup](#first-sign-in-and-witsee-sync). The default port is published only on the host's loopback interface.

| Action | Command |
| --- | --- |
| Check status | `docker compose ps` |
| Follow logs | `docker compose logs -f companion` |
| Stop the app | `docker compose stop` |
| Start it again | `docker compose start` |

### Run with the Docker CLI

If you manage containers yourself, build the same image and run it with two named volumes. Docker creates the volumes on first use. This example uses Bash and serves the app on <http://localhost:5080>.

```sh
docker build -t witsee-companion .
docker run -d --name witsee-companion --restart unless-stopped \
  -p 127.0.0.1:5080:5080 \
  -e Hosting__AllowHttp=true -e 'AllowedHosts=localhost;127.0.0.1' \
  --mount type=volume,source=witsee-companion-data,target=/var/lib/witsee-companion \
  --mount type=volume,source=witsee-companion-protection,target=/var/lib/witsee-companion-protection \
  witsee-companion
```

Use `docker logs -f witsee-companion` to follow startup, and `docker stop witsee-companion` or `docker start witsee-companion` to control the container. When replacing it, recreate it with the same two volume mounts. To serve it behind HTTPS, use `Hosting__AllowHttp=false`, set `AllowedHosts` to your hostname, and set `Oidc__PublicBaseUrl` to your public HTTPS URL. Use the same proxy upstream as the Compose setup below.

### Docker behind an HTTPS proxy

For access through a hostname, create a `.env` file in the checkout with these settings. Replace `bowling.example.com` with your hostname.

```dotenv
WITSEE_ALLOWED_HOSTS=bowling.example.com
WITSEE_ALLOW_HTTP=false
WITSEE_PUBLIC_BASE_URL=https://bowling.example.com
```

Run `docker compose up -d` to apply the settings. Point a proxy or tunnel connector on the Docker host at `http://127.0.0.1:5080` and preserve the public `Host` header. For a containerized proxy, connect it and the app to a shared Docker network and use `http://companion:5080`. For a proxy on another machine, set `WITSEE_BIND_ADDRESS` in `.env` to the Docker host's private IPv4 address and restrict the published port to the proxy. Set `WITSEE_PORT` to change the published host port. Restrict first-run access at the proxy until you've created the administrator over HTTPS.

### Update and back up Docker

The `companion-data` named volume stores the SQLite database and key ring. The separate `companion-protection` volume holds the certificate and password created on first startup. Stop the app and [back up both volumes together](https://docs.docker.com/engine/storage/volumes/#back-up-restore-or-migrate-data-volumes) before upgrading. `docker compose down` keeps them. Use the same Compose project when bringing the app back up.

```sh
git pull --ff-only
docker compose build --pull
docker compose up -d
```

## Install from a GitHub release

The native release installer requires **Debian 13 amd64 (x86-64) with systemd running**. Use a physical machine, a VM, or a system container such as a Proxmox LXC. For Proxmox, run the installer inside the Debian guest. The published filename is `install-proxmox.sh`, and the script explicitly blocks execution on the Proxmox host.

### 1. Install the service

From a root shell on the Debian system, download the installer from the [latest release](https://github.com/bretleasure/WitseeCompanion/releases/latest). Replace `bowling.example.com` with the hostname you'll open in your browser, omitting the scheme and port.

```sh
apt-get update && apt-get install -y ca-certificates curl
installer=$(mktemp)
curl -fsSL -o "$installer" https://github.com/bretleasure/WitseeCompanion/releases/latest/download/install-proxmox.sh \
  && bash "$installer" --hostname bowling.example.com
```

The installer verifies the release archive, installs the .NET 10 ASP.NET Core runtime, and enables the `witsee-companion` systemd service. It stores app data in `/var/lib/witsee-companion` and service configuration in `/etc/witsee-companion`.

### 2. Configure browser access

Point an HTTPS reverse proxy or Cloudflare Tunnel at port `5080` on the Debian machine and preserve the browser-facing hostname in the `Host` header. Use `http://127.0.0.1:5080` if the proxy runs on the same machine, or the Debian machine's private IP if the proxy runs elsewhere. The installer listens on all IPv4 interfaces by default. On the same machine, pass `--address 127.0.0.1` at install time to bind to loopback.

See the [proxy setup guide](deploy/proxmox/README.md#connect-your-proxy) for Nginx, Cloudflare Tunnel, and optional direct HTTP access on a private LAN.

### 3. Check the service and open the app

```sh
systemctl status witsee-companion --no-pager
journalctl -u witsee-companion -n 50 --no-pager
```

Open the site over HTTPS and [complete first-run setup](#first-sign-in-and-witsee-sync).

### Update and back up the native service

Run `witsee-companion-update` as root on the installed Debian system. The updater verifies the new release, backs up the instance, and restores the previous release and state if startup fails. See the [backup and restore guide](deploy/proxmox/README.md#back-up-upgrade-and-restore) for manual backups, upgrades, and recovery.

If your installed release has a `v`-prefixed tag, [refresh the updater](deploy/proxmox/README.md#refresh-the-updater-from-an-older-release) before upgrading to a version-only tag.

To publish a stable installer, run the [manual release workflow](deploy/proxmox/README.md#publish-the-installer-on-github) from `main`. The workflow pushes the exact version returned by GitVersion, such as `0.5.2`, as the tag before publishing the release.

## Run from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run the development profile from the repository root.

```sh
dotnet run --project WitseeCompanion.Web
```

Open <http://localhost:5152> and [complete first-run setup](#first-sign-in-and-witsee-sync). Press Ctrl+C in the terminal to stop the app. The development instance stores its database and keys in `WitseeCompanion.Web/App_Data`.

For local HTTPS, trust the ASP.NET Core development certificate and use the HTTPS launch profile.

```sh
dotnet dev-certs https --trust
dotnet run --project WitseeCompanion.Web --launch-profile "WitseeCompanion.Web HTTPS"
```

Open <https://localhost:7152>. If you're testing OIDC, register `https://localhost:7152/signin-oidc` with your provider and use `https://localhost:7152` as the public base URL in the app. See the [web host guide](WitseeCompanion.Web/README.md#configure-openid-connect) for provider setup.

## Run a published .NET build

Use the .NET 10 SDK to publish the app. The Linux machine that runs it needs the [.NET 10 ASP.NET Core Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and OpenSSL 3 to create the key-protection certificate. These Bash commands install the app under the account running it. If you build on another machine, copy the published `app` directory to the same location on the run host and set `instance` there too.

```sh
instance="$HOME/.local/share/witsee-companion"
dotnet publish WitseeCompanion.Web/WitseeCompanion.Web.csproj \
  -c Release --self-contained false -p:UseAppHost=false -o "$instance/app"
```

For a new instance, create the private data and configuration directories and generate the certificate used to protect the app's encryption keys. For an existing instance, keep its original data, certificate, and password file.

```sh
(
  set -eu
  umask 077
  install -d -m 0700 "$instance/data" "$instance/config"
  cert="$instance/config/key-protection.pfx"
  password="$instance/config/key-protection.password"
  if [ -e "$cert" ] || [ -e "$password" ]; then
    printf '%s\n' 'Keep the existing certificate and password files.' >&2
    exit 1
  fi
  scratch=$(mktemp -d)
  trap 'rm -rf -- "$scratch"' EXIT
  openssl rand -base64 36 > "$scratch/password"
  openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -noenc \
    -subj '/CN=Witsee Companion Data Protection' \
    -keyout "$scratch/key.pem" -out "$scratch/cert.pem"
  openssl pkcs12 -export -inkey "$scratch/key.pem" -in "$scratch/cert.pem" \
    -passout "file:$scratch/password" -out "$cert"
  install -m 0600 "$scratch/password" "$password"
)
```

Set your hostname and run from the published directory. This example runs the app in the foreground on port `5080` with an HTTPS proxy on the same machine.

```sh
hostname=bowling.example.com
(
  cd "$instance/app" || exit
  ASPNETCORE_ENVIRONMENT=Production \
  ASPNETCORE_URLS=http://127.0.0.1:5080 \
  AllowedHosts="$hostname" \
  Oidc__PublicBaseUrl="https://$hostname" \
  Storage__DataDirectory="$instance/data" \
  Storage__KeyProtectionCertificatePath="$instance/config/key-protection.pfx" \
  Storage__KeyProtectionCertificatePasswordFile="$instance/config/key-protection.password" \
  exec dotnet WitseeCompanion.Web.dll
)
```

Point the HTTPS proxy at `http://127.0.0.1:5080`, preserve the public `Host` header, and [complete first-run setup](#first-sign-in-and-witsee-sync) at the HTTPS address. Press Ctrl+C to stop. For unattended operation, configure your service manager to use the same working directory, command, and environment. Back up `data` and `config` together while the app is stopped. See the [web host configuration guide](WitseeCompanion.Web/README.md#configure-a-self-hosted-instance) for more settings.

## First sign-in and Witsee sync

1. Open the address for your installation. For an HTTPS deployment, restrict access at the proxy until setup is complete.
2. Create the first administrator and sign in.
3. Open **Settings** and enter your Witsee API token. Saving the token queues an initial import when automatic sync is enabled. Select **Sync now** to start an import manually.
4. Open a session to browse its throws and measurements once the import finishes.
