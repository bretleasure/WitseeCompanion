#!/usr/bin/env bash
set -Eeuo pipefail
umask 022

die() {
    printf 'Witsee Companion: %s\n' "$*" >&2
    exit 1
}

(( $# == 4 )) || die 'Pass the extracted release directory, guest IPv4 address, allowed source, and release tag.'
package_dir=$1
address=$2
allowed=$3
release_tag=$4
readonly service=witsee-companion
readonly configuration=/etc/witsee-companion

(( EUID == 0 )) || die 'Run the guest installer as root inside the LXC.'
# shellcheck source=/dev/null
source /etc/os-release
[[ $ID == debian && $VERSION_ID == 13 && $(dpkg --print-architecture) == amd64 ]] ||
    die 'The package requires Debian 13 amd64.'
[[ $address =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ &&
   $allowed =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}(/[1-9][0-9]?)?$ &&
   $release_tag =~ ^v[A-Za-z0-9._-]+$ ]] || die 'Invalid HTTPS address, management source, or release tag.'
[[ -f $package_dir/app/WitseeCompanion.Web.dll && -f $package_dir/witsee-companion.service &&
   -f $package_dir/witsee-companion.env.example && -f $package_dir/witsee-companion.nginx.conf &&
   -f $package_dir/update-witsee-companion.sh ]] ||
    die 'The release package is missing deployment files.'
[[ ! -e /opt/witsee-companion && ! -e $configuration && ! -e /var/lib/witsee-companion &&
   ! -e /etc/systemd/system/witsee-companion.service &&
   ! -e /etc/nginx/sites-available/witsee-companion &&
   ! -e /etc/nginx/sites-enabled/witsee-companion && ! -L /etc/nginx/sites-enabled/witsee-companion ]] ||
    die 'Companion already has deployment files in this guest. Use the upgrade or recovery guide to preserve them.'

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
export DEBIAN_FRONTEND=noninteractive
apt-get -o Acquire::Retries=3 update
apt-get -o Acquire::Retries=3 install -y ca-certificates curl openssl nginx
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

    openssl req -x509 -newkey rsa:3072 -noenc -sha256 -days 3650 \
        -subj "/CN=Witsee Companion Setup CA $address" \
        -addext 'basicConstraints=critical,CA:TRUE,pathlen:0' -addext 'keyUsage=critical,keyCertSign,cRLSign' \
        -keyout "$scratch/ca.key" -out "$scratch/ca.crt" 2>"$scratch/ca-openssl.log"
    openssl req -new -newkey rsa:2048 -noenc -subj "/CN=$address" \
        -keyout "$scratch/https.key" -out "$scratch/https.csr" 2>"$scratch/https-openssl.log"
    printf 'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\nsubjectAltName=IP:%s\n' \
        "$address" > "$scratch/https.ext"
    openssl x509 -req -sha256 -days 365 -in "$scratch/https.csr" \
        -CA "$scratch/ca.crt" -CAkey "$scratch/ca.key" -CAcreateserial \
        -extfile "$scratch/https.ext" -out "$scratch/https.crt"
)

release_dir="/opt/witsee-companion/releases/$release_tag"
useradd --system --user-group --home-dir /var/lib/witsee-companion --shell /usr/sbin/nologin "$service"
install -d -m 0750 -o root -g "$service" "$configuration"
install -d -m 0755 "$release_dir"
install -d -m 0750 "$configuration/tls"
cp -a "$package_dir/app/." "$release_dir/"
chmod -R go-w "$release_dir"
ln -s "$release_dir" /opt/witsee-companion/current
install -m 0644 "$package_dir/witsee-companion.service" /etc/systemd/system/witsee-companion.service
sed "s|companion\.example\.com|$address|g" "$package_dir/witsee-companion.env.example" > "$scratch/service.env"
install -m 0600 "$scratch/service.env" "$configuration/service.env"

install -m 0640 -o root -g "$service" "$scratch/dp.pfx" "$configuration/key-protection.pfx"
install -m 0640 -o root -g "$service" "$scratch/dp-password" "$configuration/key-protection.password"
install -m 0600 "$scratch/https.key" "$configuration/tls/privkey.pem"
install -m 0644 "$scratch/https.crt" "$configuration/tls/fullchain.pem"
install -m 0644 "$scratch/ca.crt" "$configuration/tls/ca.crt"

sed -e 's|/etc/letsencrypt/live/companion.example.com|/etc/witsee-companion/tls|g' \
    -e "s|companion\.example\.com|$address|g" \
    -e "s|allow 192\.0\.2\.20;|allow $allowed;\n    allow 127.0.0.1;|" \
    "$package_dir/witsee-companion.nginx.conf" > "$scratch/witsee-companion"
install -m 0644 "$scratch/witsee-companion" /etc/nginx/sites-available/witsee-companion
ln -s /etc/nginx/sites-available/witsee-companion /etc/nginx/sites-enabled/witsee-companion
nginx -t

systemctl daemon-reload
systemctl enable --now witsee-companion nginx
systemctl reload nginx
for _ in {1..40}; do
    if curl --fail --silent --noproxy '*' --max-time 2 --cacert "$configuration/tls/ca.crt" \
        --output "$scratch/setup.html" --connect-to "$address:443:127.0.0.1:443" "https://$address/Setup" &&
        grep -q 'Create the administrator' "$scratch/setup.html"; then
        bash "$package_dir/update-witsee-companion.sh" --install
        exit 0
    fi
    sleep 1
done

die 'The HTTPS setup page did not become ready. Check journalctl -u witsee-companion -u nginx.'
