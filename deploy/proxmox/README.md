# Run Witsee Companion in a Proxmox LXC

The reference deployment uses an unprivileged Debian 13 x64 system container. It runs Companion on the .NET 10 ASP.NET Core Runtime under a dedicated account, with an HTTPS reverse proxy in front of Kestrel. Keep SQLite and the Data Protection keys on the guest's root filesystem. [Proxmox container guide](https://github.com/proxmox/pve-docs/blob/master/pct.adoc) · [.NET on Debian](https://learn.microsoft.com/dotnet/core/install/linux-debian)

## 1. Build the Linux package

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

## 2. Prepare the guest

In Proxmox, create and boot an **unprivileged** container from a **Debian 13 standard** template. Give it a stable address and DNS access to Witsee, package repositories, and your identity provider if you use one. Use the console or SSH into the guest. Run the guest commands below as root.

```sh
apt-get update
apt-get install -y ca-certificates curl openssl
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

## 3. Protect the Data Protection keys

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

## 4. Configure HTTPS and start the service

Edit `/etc/witsee-companion/service.env`. Set `AllowedHosts` to the public hostname you intend to open in your browser, without a port or scheme.

- **Proxy in the same LXC.** Keep the loopback address in the environment file and Nginx example.
- **Proxy in a different guest.** Set `ASPNETCORE_URLS` to the LXC's private IP and port, such as `http://192.0.2.30:5080`. Set `Proxy__KnownProxies__0` to the actual reverse proxy IP that connects to Kestrel. Point your proxy upstream at the LXC address, and allow backend port 5080 from the proxy only.

Preserve the public `Host` and set fresh `X-Forwarded-For` and `X-Forwarded-Proto` headers at the proxy. Companion accepts those two headers from the configured proxy. The supplied Nginx configuration allows an 8 MB photo upload with room for multipart overhead and leaves query strings out of the access log. [ASP.NET Core forwarded headers](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0) · [Nginx proxy configuration](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)

For Nginx, copy the site example to the machine running the proxy. It expects an existing TLS certificate for your public hostname. Replace the hostname, certificate paths, first-run allowlist address, and upstream before enabling the site. Keep HTTPS access restricted to your administrative address while completing setup.

```sh
apt-get install -y nginx
install -m 0644 "$package_dir/witsee-companion.nginx.conf" /etc/nginx/sites-available/witsee-companion
editor /etc/nginx/sites-available/witsee-companion
ln -s /etc/nginx/sites-available/witsee-companion /etc/nginx/sites-enabled/witsee-companion
nginx -t && systemctl reload nginx
```

Start Companion from the application guest.

```sh
systemctl daemon-reload
systemctl enable --now witsee-companion
systemctl status witsee-companion --no-pager
journalctl -u witsee-companion -n 50 --no-pager
```

Open the HTTPS site and create the first administrator. Then enter a Witsee token in **Settings** and wait for the archive sync. Open a session and a throw to check the imported data. The Proxmox **Start at boot** option also starts the container after a host reboot. [Proxmox startup settings](https://github.com/proxmox/pve-docs/blob/master/pct.adoc)

### Optional OpenID Connect

Open **Administration → OpenID Connect settings** and confirm the **Public base URL** is the external HTTPS address. Register the displayed callback URL with your provider, for example `https://companion.example.com/signin-oidc`. Enter the issuer and confidential client credentials, save, and run `systemctl restart witsee-companion`. Link the administrator from the settings page before signing in through the provider. In Pocket ID, create a confidential client and grant access to your intended users or groups. [Pocket ID client setup](https://pocket-id.org/docs/setup/connect-an-app)

If you later disable password sign-in and need to recover from a provider outage, add `Oidc__AllowPasswordRecovery=true` to `service.env` and restart. Sign in with the local administrator password, restore password sign-in in the UI, then remove the recovery flag and restart.

## 5. Back up, upgrade, and restore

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

### Upgrade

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
  systemctl start witsee-companion
  journalctl -u witsee-companion -n 50 --no-pager
)
```

### Restore

For a fresh guest, install the runtime, service account, and the release recorded in the backup. For a rollback, use the pre-upgrade backup with its matching release. Point `/opt/witsee-companion/current` to that release. Stop the service before moving existing state and configuration aside. Then restore your trusted backup as root.

```sh
systemctl stop witsee-companion
stamp=$(date -u +%Y%m%dT%H%M%SZ)
for directory in /var/lib/witsee-companion /etc/witsee-companion; do
  if [ -d "$directory" ]; then
    mv "$directory" "$directory.before-restore-$stamp"
  fi
done
tar -C / -xzf /path/to/instance.tar.gz
systemctl daemon-reload
systemctl start witsee-companion
```

Verify a local administrator can sign in, the saved Witsee token still verifies, and an archived session and throw still open. If you use OIDC, verify provider sign-in as well. Restore proxy configuration and its TLS certificate separately if they were lost.

## Proxmox acceptance checks

- [ ] Record the Proxmox version and Debian guest version from `pveversion` and `/etc/os-release`.
- [ ] Install in a fresh unprivileged LXC, complete setup over HTTPS, and import and browse a Witsee session and throw.
- [ ] Configure an OIDC provider through the proxy, link the local administrator, and sign in to that account through the provider.
- [ ] Reboot the LXC and confirm `systemctl is-active witsee-companion` reports `active`. Verify the saved token.
- [ ] Restore a backup in a test guest and verify that the saved credentials and a previously imported session that Witsee no longer returns are still available.

Run the last two checks on a test guest before relying on the backup for a production instance.
