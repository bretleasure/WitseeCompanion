# Run Witsee Companion in a Proxmox LXC

The reference deployment uses an unprivileged Debian 13 x64 system container. It runs Companion on the .NET 10 ASP.NET Core Runtime under a dedicated account. Use your existing HTTPS reverse proxy or Cloudflare Tunnel in front of Kestrel. Keep SQLite and the Data Protection keys on the guest's root filesystem. [Proxmox container guide](https://github.com/proxmox/pve-docs/blob/master/pct.adoc) · [.NET on Debian](https://learn.microsoft.com/dotnet/core/install/linux-debian)

## Install from a GitHub release

Start your existing Debian 13 amd64 LXC and open a **root shell inside the guest**. Download the installer from your GitHub repository. Replace `OWNER/REPOSITORY`. If you need the download tools, run `apt-get update && apt-get install -y ca-certificates curl` in the guest first.

```sh
installer=$(mktemp)
curl -fsSL -o "$installer" https://github.com/OWNER/REPOSITORY/releases/latest/download/install-proxmox.sh \
  && bash "$installer"
```

Enter the hostname you will open in your browser, such as `bowling.example.com`, without a scheme, port, or path. The installer saves it as `AllowedHosts`. For an unattended install, run `bash "$installer" --hostname bowling.example.com`.

The installer verifies the archive, installs the ASP.NET Core runtime and `jq`, and enables the Companion service. Companion listens on port 5080 on all IPv4 interfaces by default. Use `http://<LXC_IP>:5080` as the origin for a proxy or tunnel connector outside the guest. To listen on a specific interface, pass `--address IP` or edit `ASPNETCORE_URLS` in `/etc/witsee-companion/service.env`. Follow [Connect your proxy](#connect-your-proxy) to configure the public HTTPS hostname and open setup.

### Publish the installer on GitHub

In GitHub, open **Actions → Publish Witsee Companion release → Run workflow**. Select `main` for a stable release, or select a branch whose GitVersion calculation produces a prerelease. The workflow uses GitVersion to calculate the version from Git history, runs the offline tests, and builds and verifies the package. It then tags the built commit with the version itself, such as `0.5.2`, before publishing the Linux x64 archive, checksum, installer, and updater. Release notes include commit subjects, GitHub’s generated pull request notes, and commands for installing or updating. [Manually running a workflow](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow)

GitVersion bumps the patch version by default. Include `+semver: minor` or `+semver: major` in a commit message on `main` to request a larger bump. If publication fails after the tag is pushed, rerun the failed job to finish publishing the same version. [GitVersion version increments](https://gitversion.net/docs/reference/version-increments)

A public release lets the guest download the assets without a token. For a private repository, download both the installer and its matching archive using authenticated GitHub access on your workstation, copy them into the Debian guest, and pass `--archive /path/to/witsee-companion-linux-x64.tar.gz`. The same checksum check applies.

You can also build the release assets yourself from the repository root with the .NET 10 SDK.

```sh
dotnet tool restore
version=$(dotnet gitversion --no-normalize --telemetry-opt-out --output json --show-variable SemVer)
bash deploy/proxmox/package-release.sh OWNER/REPOSITORY "$version" WitseeCompanion.Web/bin/Proxmox
```

## Manual install

Use the steps below to deploy an archive to an existing Debian 13 guest, set up your own reverse proxy, or recover a partial installation.

### 1. Build the Linux package

Skip this step if you already have the `witsee-companion-linux-x64.tar.gz` package. From the solution directory on a build machine with the .NET 10 SDK, run these commands in a shell such as Bash.

```sh
(
  set -eu
  build_dir=$(mktemp -d)
  dotnet publish WitseeCompanion.Web/WitseeCompanion.Web.csproj \
    -c Release -r linux-x64 --self-contained false -p:UseAppHost=false -o "$build_dir/app"
  cp deploy/proxmox/README.md deploy/proxmox/witsee-companion.service \
    deploy/proxmox/witsee-companion.env.example deploy/proxmox/witsee-companion.nginx.conf "$build_dir/"
  tar -czf witsee-companion-linux-x64.tar.gz -C "$build_dir" .
)
```

### 2. Prepare the guest

In Proxmox, create and boot an **unprivileged** container from a **Debian 13 standard** template. Give it a stable address and DNS access to Witsee, package repositories, and your identity provider if you use one. Use the console or SSH into the guest. Run the guest commands below as root.

```sh
apt-get update
apt-get install -y ca-certificates curl jq openssl
curl --fail --show-error --location \
  https://packages.microsoft.com/config/debian/13/packages-microsoft-prod.deb \
  --output /tmp/packages-microsoft-prod.deb
dpkg -i /tmp/packages-microsoft-prod.deb
apt-get update
apt-get install -y aspnetcore-runtime-10.0
dotnet --list-runtimes
```

Check for `Microsoft.AspNetCore.App 10.0.x`. [Microsoft Debian installation instructions](https://learn.microsoft.com/dotnet/core/install/linux-debian#debian-13)

Copy the package into the guest as `/tmp/witsee-companion-linux-x64.tar.gz`. Use a unique release directory name for each install or upgrade.

```sh
useradd --system --user-group --home-dir /var/lib/witsee-companion \
  --shell /usr/sbin/nologin witsee-companion
install -d -m 0750 -o root -g witsee-companion /etc/witsee-companion
install -d -m 0755 /opt/witsee-companion/releases/initial
package_dir=$(mktemp -d)
tar --no-same-owner --no-same-permissions -xzf /tmp/witsee-companion-linux-x64.tar.gz -C "$package_dir"
cp -a "$package_dir/app/." /opt/witsee-companion/releases/initial/
chmod -R go-w /opt/witsee-companion/releases/initial
ln -s /opt/witsee-companion/releases/initial /opt/witsee-companion/current
install -m 0644 "$package_dir/witsee-companion.service" /etc/systemd/system/witsee-companion.service
install -m 0600 "$package_dir/witsee-companion.env.example" /etc/witsee-companion/service.env
```

The service creates `/var/lib/witsee-companion` with mode `0700`. That directory holds `witsee-companion.db` and `keys/`. The service runs from the root-owned release directory and keeps its data across upgrades. [systemd service directories](https://www.freedesktop.org/software/systemd/man/latest/systemd.exec.html#RuntimeDirectory=)

### 3. Protect the Data Protection keys

Create a dedicated RSA certificate for a new instance. Keep both files when upgrading or restoring an existing instance. This certificate protects the key ring used to decrypt saved Witsee tokens and the OIDC client secret.

```sh
(
  set -eu
  umask 077
  cert_dir=/etc/witsee-companion
  if [ -e "$cert_dir/key-protection.pfx" ] || [ -e "$cert_dir/key-protection.password" ]; then
    printf '%s\n' 'Existing key-protection files found. Keep them for this instance.' >&2
    exit 1
  fi
  scratch=$(mktemp -d)
  trap 'rm -f "$scratch/key-password" "$scratch/password" "$scratch/key.pem" "$scratch/cert.pem" "$scratch/cert.pfx"; rmdir "$scratch"' EXIT
  openssl rand -base64 36 > "$scratch/key-password"
  openssl rand -base64 36 > "$scratch/password"
  openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 \
    -subj '/CN=Witsee Companion Data Protection' -passout "file:$scratch/key-password" \
    -keyout "$scratch/key.pem" -out "$scratch/cert.pem"
  openssl pkcs12 -export -inkey "$scratch/key.pem" -in "$scratch/cert.pem" \
    -passin "file:$scratch/key-password" -passout "file:$scratch/password" -out "$scratch/cert.pfx"
  install -m 0640 -o root -g witsee-companion "$scratch/cert.pfx" "$cert_dir/key-protection.pfx"
  install -m 0640 -o root -g witsee-companion "$scratch/password" "$cert_dir/key-protection.password"
)
```

Store the TLS certificate for the reverse proxy separately. The password file in the example remains readable only by root and the service group.

### 4. Start the service

Before starting Companion, edit `/etc/witsee-companion/service.env`. Replace both example values with the hostname and HTTPS origin your browser will use.

```dotenv
AllowedHosts=bowling.example.com
Oidc__PublicBaseUrl=https://bowling.example.com
```

From the application guest, enable and start Companion.

```sh
systemctl daemon-reload
systemctl enable --now witsee-companion
systemctl status witsee-companion --no-pager
```

## Connect your proxy

The release installer sets both `AllowedHosts` and `Oidc__PublicBaseUrl` from the hostname you enter. When changing hostnames, update [both settings](#4-start-the-service) in `/etc/witsee-companion/service.env`. Use a hostname without a scheme or port for `AllowedHosts`. A public base URL saved in Administration overrides the environment setting. If you use OIDC, also update the saved URL and the provider's callback URL, then restart Companion.

| Where the proxy or connector runs | Proxy upstream |
| --- | --- |
| Inside the LXC | `http://127.0.0.1:5080` |
| On another machine or guest | `http://192.0.2.30:5080` with your LXC's private IP |

The proxy serves HTTPS to the browser. Companion issues secure cookies and uses relative sign-in redirects so the browser keeps its HTTPS URL. You can optionally set `Proxy__KnownProxies__0` to report forwarded client addresses for per-client rate limits. For a remote proxy, restrict TCP port 5080 to the proxy or connector at the guest firewall. Apply any environment changes with `systemctl restart witsee-companion`. [ASP.NET Core forwarded headers](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

### Existing Nginx

Point your Nginx upstream at the HTTP origin from the table. Preserve the public `Host` with `proxy_set_header Host $http_host;` and set `X-Forwarded-For` from `$remote_addr` and `X-Forwarded-Proto` from `$scheme`. The [example Nginx site](witsee-companion.nginx.conf) includes a first-run IP allowlist and room for photo uploads. Apply the settings on the machine that already runs Nginx. [Nginx proxy configuration](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)

### Cloudflare Tunnel

Create a published application route for your public hostname with the HTTP origin from the table as its service URL. If you configure an HTTP Host Header override, set it to the same public hostname. If you configure forwarded client IP reporting, set `Proxy__ForwardedForHeaderName=CF-Connecting-IP` and use the connector's source IP as the optional trusted proxy. Apply a Cloudflare Access policy for your account before opening setup. [Published application routes](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/routing-to-tunnel/) · [Origin parameters](https://developers.cloudflare.com/tunnel/reference/origin-parameters/) · [Cloudflare request headers](https://developers.cloudflare.com/fundamentals/reference/http-headers/)

### Direct HTTP on a private LAN

To sign in directly over HTTP, set `Hosting__AllowHttp=true` in `/etc/witsee-companion/service.env` and add the LXC IP to `AllowedHosts` as a second entry, separated by a semicolon. For example, use `AllowedHosts=bowling.example.com;192.0.2.30`. Restart the service, then use port 5080 from your private network. Leave this option disabled for a public HTTPS deployment.

### Create the administrator

Open your public HTTPS address with first-run access restricted at your proxy and create the first administrator. Enter a Witsee token in **Settings** and wait for the archive sync. Open a session and a throw to check the imported data. The Proxmox **Start at boot** option also starts the container after a host reboot. [Proxmox startup settings](https://github.com/proxmox/pve-docs/blob/master/pct.adoc)

### Optional OpenID Connect

Open **Administration → OpenID Connect settings**, check **Enable OIDC**, and confirm the **Public base URL** is the external HTTPS address. Register the displayed callback URL with your provider, for example `https://companion.example.com/signin-oidc`. Enter the issuer and confidential client credentials, save, and select **Test connection**. The test returns you to settings without creating an account. Link the administrator before using the provider on the login page. In Pocket ID, create a confidential client and grant access to your intended users or groups. [Pocket ID client setup](https://pocket-id.org/docs/setup/connect-an-app)

If you later disable password sign-in and need to recover from a provider outage, add `Oidc__AllowPasswordRecovery=true` to `service.env` and restart. Sign in with the local administrator password, restore password sign-in in the UI, then remove the recovery flag and restart.

## Update from the LXC console

Inside the installed guest, run the following command as root. The installer also creates an optional `update` shortcut when that name is available.

```sh
witsee-companion-update
```

The command checks GitHub for the latest stable release and exits if that version is already installed. For a new release, it verifies the archive against the published SHA-256 checksum, updates the ASP.NET Core runtime through APT, and stops Companion long enough to back up its state and switch releases. The new process runs the SQLite migrations at startup. The updater waits for systemd readiness and restores the previous release and state if startup fails. [GitHub latest release links](https://docs.github.com/en/repositories/releasing-projects-on-github/linking-to-releases) · [ASP.NET Core systemd readiness](https://learn.microsoft.com/dotnet/api/microsoft.extensions.hosting.systemdhostbuilderextensions.usesystemd)

Backups are kept in root-only directories under `/var/backups` and contain the database, key ring, configuration, and previous service unit. The updater replaces the packaged service unit. Put local systemd overrides in `/etc/systemd/system/witsee-companion.service.d/`. The updater works with the standard guest-disk layout above. Use the manual upgrade instructions if your instance stores state on a custom mount or uses a custom service layout.

### Include prereleases

Run `witsee-companion-update --include-prereleases` as root to consider both stable releases and prereleases. The updater selects the highest published version with a release archive and checksum. The installer includes `jq`. If it is missing on an existing guest, run `apt-get install jq` as root. Check `witsee-companion-update --help` for support. You can use the archive instructions below to update an installation with an earlier updater.

### Update to a specific version

To update to a particular release, including a prerelease, download that release's archive and checksum and pass the archive to the installed updater. Run as root in the Debian guest. Replace `OWNER/REPOSITORY` with the repository and `0.6.0-beta.1` with the full tag from the release page.

```sh
(
  set -eu
  update_dir=$(mktemp -d)
  trap 'rm -rf -- "$update_dir"' EXIT
  release=https://github.com/OWNER/REPOSITORY/releases/download/0.6.0-beta.1
  cd "$update_dir"
  curl -fsSLO "$release/witsee-companion-linux-x64.tar.gz"
  curl -fsSLO "$release/witsee-companion-linux-x64.tar.gz.sha256"
  witsee-companion-update --archive "$update_dir/witsee-companion-linux-x64.tar.gz"
)
```

For a private release, download the archive and checksum using authenticated GitHub access and copy both files to the same directory in the guest. Run `witsee-companion-update --archive` with the path to the archive. For a rollback, restore the pre-upgrade backup with its matching release.

## Back up, upgrade, and restore

### Back up

Stop Companion before copying its state. Include the whole state directory so the backup contains SQLite, any journal files, and the key ring from the same point in time. Include the configuration directory with the PFX and password file. Keep a protected copy off the guest and keep the corresponding release package. Proxmox `vzdump` backups cover the guest root filesystem. Back up any bind mounts separately. [SQLite WAL behavior](https://sqlite.org/wal.html) · [Proxmox backup guide](https://github.com/proxmox/pve-docs/blob/master/vzdump.adoc)

```sh
(
  set -eu
  umask 077
  backup_dir=$(mktemp -d /var/backups/witsee-companion.XXXXXXXX)
  systemctl stop witsee-companion
  trap 'systemctl start witsee-companion' EXIT
  tar -C / -czf "$backup_dir/instance.tar.gz" \
    var/lib/witsee-companion etc/witsee-companion etc/systemd/system/witsee-companion.service
  readlink /opt/witsee-companion/current > "$backup_dir/release-path"
  printf '%s\n' "$backup_dir"
)
```

### Manual upgrade

Take a backup before upgrading. Copy the new package into the guest, choose a new release directory, and keep the earlier release. The service applies the new release's SQLite migrations when it starts.

```sh
(
  set -eu
  next_release=/opt/witsee-companion/releases/your-new-release
  package_dir=$(mktemp -d)
  tar --no-same-owner --no-same-permissions -xzf /tmp/witsee-companion-linux-x64.tar.gz -C "$package_dir"
  mkdir "$next_release"
  cp -a "$package_dir/app/." "$next_release/"
  chmod -R go-w "$next_release"
  systemctl stop witsee-companion
  ln -sfn "$next_release" /opt/witsee-companion/current
  install -m 0644 "$package_dir/witsee-companion.service" /etc/systemd/system/witsee-companion.service
  systemctl daemon-reload
  systemctl start witsee-companion
  journalctl -u witsee-companion -n 50 --no-pager
)
```

### Restore

For a fresh guest, install the runtime, service account, and the release recorded in the backup. For a rollback, use the pre-upgrade backup with its matching release. Run this block as root with the standard guest-disk layout. Replace `backup` and `release` with your trusted archive and the installed directory for that release. Allow space for an extracted copy under `/var/backups`.

```sh
(
  set -eu
  umask 077
  backup=/path/to/instance.tar.gz
  release=/opt/witsee-companion/releases/your-matching-release
  unit=/etc/systemd/system/witsee-companion.service
  test -s "$release/WitseeCompanion.Web.dll"
  stage=$(mktemp -d /var/backups/witsee-restore.XXXXXXXX)
  trap 'rm -rf -- "$stage"' EXIT
  tar -xzf "$backup" -C "$stage"

  check_instance() {
    data=$1/var/lib/witsee-companion
    config=$1/etc/witsee-companion
    test "$(head -c 15 "$data/witsee-companion.db")" = "SQLite format 3"
    test -n "$(find "$data/keys" -name 'key-*.xml' -type f -size +0c -print -quit)"
    test -s "$config/service.env"
    openssl pkcs12 -in "$config/key-protection.pfx" -noout \
      -passin "file:$config/key-protection.password"
    test -s "$1$unit"
  }
  check_instance "$stage"

  if [ -f "$unit" ]; then
    systemctl stop witsee-companion
  fi
  stamp=$(date -u +%Y%m%dT%H%M%SZ)
  for path in /var/lib/witsee-companion /etc/witsee-companion "$unit"; do
    if [ -e "$path" ]; then
      test ! -e "$path.before-restore-$stamp"
      mv -T -- "$path" "$path.before-restore-$stamp"
    fi
    mv -T -- "$stage$path" "$path"
  done
  check_instance ""
  ln -sfnT "$release" /opt/witsee-companion/current
  systemctl daemon-reload
  systemctl enable --now witsee-companion
)
```

If a check fails after the service stops, leave it stopped. Inspect the error and the `.before-restore-` copies before retrying. The checks confirm that the expected files exist and the certificate opens. They do not verify every database record or decrypt the key ring.

Verify a local administrator can sign in, the saved Witsee token still verifies, and an archived session and throw still open. If you use OIDC, verify provider sign-in as well. Restore proxy configuration and its TLS certificate separately if they were lost.

## Proxmox acceptance checks

- [ ] Record the Proxmox version and Debian guest version from `pveversion` and `/etc/os-release`.
- [ ] Run the release installer inside an existing unprivileged Debian 13 LXC, connect an existing HTTPS proxy or Cloudflare Tunnel, complete setup, and import and browse a Witsee session and throw.
- [ ] Configure an OIDC provider through the proxy, link the local administrator, and sign in to that account through the provider.
- [ ] Reboot the LXC and confirm `systemctl is-active witsee-companion` reports `active`. Verify the saved token.
- [ ] Run `witsee-companion-update` inside the guest after publishing a newer stable release. Verify the release, pre-upgrade backup, and archived data after startup.
- [ ] Restore a backup in a test guest and verify that the saved credentials and a previously imported session that Witsee no longer returns are still available.

Run the last two checks on a test guest before relying on the backup for a production instance.
