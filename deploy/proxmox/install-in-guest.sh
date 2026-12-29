#!/usr/bin/env bash
set -Eeuo pipefail
umask 022

die() {
    printf 'Witsee Companion: %s\n' "$*" >&2
    exit 1
}

(( $# == 4 )) || die 'Pass the extracted release directory, bind address, release tag, and public hostname.'
package_dir=$1
address=$2
release_tag=$3
public_hostname=$4
readonly service=witsee-companion
readonly configuration=/etc/witsee-companion
readonly tag_pattern='^(v[A-Za-z0-9._-]+|[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?)$'

(( EUID == 0 )) || die 'Run the guest installer as root inside the LXC.'
# shellcheck source=/dev/null
source /etc/os-release
[[ $ID == debian && $VERSION_ID == 13 && $(dpkg --print-architecture) == amd64 ]] ||
    die 'The package requires Debian 13 amd64.'
[[ $address =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ &&
   $release_tag =~ $tag_pattern && $public_hostname =~ ^[A-Za-z0-9.-]+$ ]] ||
    die 'Invalid bind address, release tag, or public hostname.'
[[ -f $package_dir/app/WitseeCompanion.Web.dll && -f $package_dir/witsee-companion.service &&
   -f $package_dir/witsee-companion.env.example &&
   -f $package_dir/update-witsee-companion.sh ]] ||
    die 'The release package is missing deployment files.'
[[ ! -e /opt/witsee-companion && ! -e $configuration && ! -e /var/lib/witsee-companion &&
   ! -e /etc/systemd/system/witsee-companion.service ]] ||
    die 'Companion already has deployment files in this guest. Use the upgrade or recovery guide to preserve them.'

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
export DEBIAN_FRONTEND=noninteractive
apt-get -o Acquire::Retries=3 update
apt-get -o Acquire::Retries=3 install -y ca-certificates curl jq openssl
if ! dpkg-query -W -f='${db:Status-Status}' packages-microsoft-prod 2>/dev/null | grep -qx installed; then
    curl --proto '=https' --proto-redir '=https' --fail --show-error --location --retry 3 \
        --output "$scratch/packages-microsoft-prod.deb" https://packages.microsoft.com/config/debian/13/packages-microsoft-prod.deb
    dpkg -i "$scratch/packages-microsoft-prod.deb"
    apt-get -o Acquire::Retries=3 update
fi
apt-get -o Acquire::Retries=3 install -y aspnetcore-runtime-10.0

(
    umask 077
    openssl rand -base64 36 > "$scratch/key-password"
    openssl rand -base64 36 > "$scratch/dp-password"
    openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 \
        -subj '/CN=Witsee Companion Data Protection' -passout "file:$scratch/key-password" \
        -keyout "$scratch/dp.key" -out "$scratch/dp.crt" 2>"$scratch/dp-openssl.log"
    openssl pkcs12 -export -inkey "$scratch/dp.key" -in "$scratch/dp.crt" \
        -passin "file:$scratch/key-password" -passout "file:$scratch/dp-password" -out "$scratch/dp.pfx"
)

release_dir="/opt/witsee-companion/releases/$release_tag"
useradd --system --user-group --home-dir /var/lib/witsee-companion --shell /usr/sbin/nologin "$service"
install -d -m 0750 -o root -g "$service" "$configuration"
install -d -m 0755 "$release_dir"

cp -a "$package_dir/app/." "$release_dir/"
chmod -R go-w "$release_dir"
ln -s "$release_dir" /opt/witsee-companion/current
install -m 0644 "$package_dir/witsee-companion.service" /etc/systemd/system/witsee-companion.service
sed -e "s|^ASPNETCORE_URLS=.*|ASPNETCORE_URLS=http://$address:5080|" \
    -e "s|^AllowedHosts=.*|AllowedHosts=$public_hostname|" \
    -e "s|^Oidc__PublicBaseUrl=.*|Oidc__PublicBaseUrl=https://$public_hostname|" \
    "$package_dir/witsee-companion.env.example" > "$scratch/service.env"
install -m 0600 "$scratch/service.env" "$configuration/service.env"

install -m 0640 -o root -g "$service" "$scratch/dp.pfx" "$configuration/key-protection.pfx"
install -m 0640 -o root -g "$service" "$scratch/dp-password" "$configuration/key-protection.password"

systemctl daemon-reload
systemctl enable --now "$service"
systemctl is-active --quiet "$service" ||
    die 'Companion did not finish starting. Check journalctl -u witsee-companion.'
bash "$package_dir/update-witsee-companion.sh" --install
