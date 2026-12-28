#!/usr/bin/env bash
# PolyForm Noncommercial 1.0.0 https://polyformproject.org/licenses/noncommercial/1.0.0
# Required Notice: Copyright 2026 Bret Leasure (https://github.com/bretleasure)
set -Eeuo pipefail
umask 022

readonly repository='@RELEASE_REPOSITORY@'
readonly release_tag='@RELEASE_TAG@'
readonly package_sha256='@PACKAGE_SHA256@'
readonly asset='witsee-companion-linux-x64.tar.gz'
readonly tag_pattern='^(v[A-Za-z0-9._-]+|[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?)$'

die() {
    printf 'Witsee Companion: %s\n' "$*" >&2
    exit 1
}

usage() {
    cat <<'HELP'
Usage: bash install-proxmox.sh [options]

Installs Witsee Companion and the ASP.NET Core runtime inside an existing
Debian 13 amd64 guest. Run as root in the guest console.

  --hostname NAME      Public hostname used by the proxy (prompted when omitted)
  --address IP         IPv4 address to bind on port 5080 (default: 0.0.0.0, all IPv4 interfaces)
  --archive FILE       Use a local copy of this exact release package
  -h, --help           Show this help
HELP
}

valid_ipv4() {
    local IFS=. octet
    local -a octets
    [[ $1 =~ ^(0|[1-9][0-9]{0,2})(\.(0|[1-9][0-9]{0,2})){3}$ ]] || return 1
    read -ra octets <<< "$1"
    for octet in "${octets[@]}"; do
        (( octet <= 255 )) || return 1
    done
}

valid_hostname() {
    local label='[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?'
    [[ ${#1} -le 253 && $1 =~ ^$label(\.$label)*$ ]]
}

address=0.0.0.0
public_hostname=
local_archive=
while (($#)); do
    case "$1" in
        -h|--help) usage; exit 0 ;;
        --hostname|--address|--archive)
            if (($# < 2)) || [[ -z $2 || $2 == --* ]]; then
                die "Missing value for $1."
            fi
            case "$1" in
                --hostname) public_hostname=$2 ;;
                --address) address=$2 ;;
                --archive) local_archive=$2 ;;
            esac
            shift 2
            ;;
        *) die "Unknown argument $1. Run with --help." ;;
    esac
done

(( EUID == 0 )) || die 'Run from a root shell inside the Debian guest.'
if [[ -d /etc/pve ]] || command -v pveversion >/dev/null; then
    die 'Open the Debian LXC console and run the installer there.'
fi
# shellcheck source=/dev/null
source /etc/os-release
[[ ${ID:-} == debian && ${VERSION_ID:-} == 13 && $(dpkg --print-architecture) == amd64 ]] ||
    die 'The installer requires Debian 13 amd64.'
systemctl show --property=Version --value >/dev/null 2>&1 ||
    die 'Start the Debian guest with systemd before running the installer.'
[[ $repository =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ && $release_tag =~ $tag_pattern &&
   $package_sha256 =~ ^[a-f0-9]{64}$ ]] || die 'Use the installer attached to a Witsee Companion GitHub release.'

valid_ipv4 "$address" || die 'Use --address with a valid IPv4 address.'

if [[ -z $public_hostname && -t 0 ]]; then
    while :; do
        read -r -p 'Public hostname used by your proxy (for example bowling.example.com) ' public_hostname ||
            die 'Pass --hostname NAME to specify the public hostname.'
        if valid_hostname "$public_hostname"; then
            break
        fi
        printf 'Enter a hostname without a scheme, port, or path.\n' >&2
    done
fi
valid_hostname "$public_hostname" ||
    die 'Use --hostname NAME with a hostname such as bowling.example.com, without a scheme, port, or path.'

scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT

printf 'Checking Witsee Companion %s for %s.\n' "$release_tag" "$address"
if [[ -n $local_archive ]]; then
    cp -- "$local_archive" "$scratch/$asset"
else
    if ! command -v curl >/dev/null || [[ ! -s /etc/ssl/certs/ca-certificates.crt ]]; then
        export DEBIAN_FRONTEND=noninteractive
        apt-get -o Acquire::Retries=3 update
        apt-get -o Acquire::Retries=3 install -y ca-certificates curl
    fi
    curl --proto '=https' --proto-redir '=https' --fail --show-error --location --retry 3 \
        --output "$scratch/$asset" "https://github.com/$repository/releases/download/$release_tag/$asset"
fi
(cd "$scratch" && printf '%s  %s\n' "$package_sha256" "$asset" | sha256sum --check --status) ||
    die 'The release package checksum did not match this installer.'

tar --no-same-owner --no-same-permissions -xzf "$scratch/$asset" -C "$scratch"
bash "$scratch/install-in-guest.sh" "$scratch" "$address" "$release_tag" "$public_hostname"

if [[ $address == 0.0.0.0 ]]; then
    printf '\nWitsee Companion is listening on port 5080 on all IPv4 interfaces.\n'
    printf 'Use http://<LXC_IP>:5080 as the upstream for your proxy or tunnel.\n'
else
    printf '\nWitsee Companion is listening at http://%s:5080.\n' "$address"
fi
printf 'Open https://%s/ through your proxy to finish setup.\n' "$public_hostname"
