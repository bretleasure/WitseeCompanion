#!/usr/bin/env bash
set -Eeuo pipefail
umask 022

readonly repository='@RELEASE_REPOSITORY@'
readonly release_tag='@RELEASE_TAG@'
readonly package_sha256='@PACKAGE_SHA256@'
readonly asset='witsee-companion-linux-x64.tar.gz'

die() {
    printf 'Witsee Companion: %s\n' "$*" >&2
    exit 1
}

usage() {
    cat <<'HELP'
Usage: bash install-proxmox.sh [options]

Installs Witsee Companion, the ASP.NET Core runtime, and an HTTPS site
inside an existing Debian 13 amd64 guest. Run as root in the guest console.

  --allow IP[/PREFIX]  IPv4 workstation or management network allowed over HTTPS
  --address IP         Guest IPv4 address for HTTPS (detected when there is one)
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

valid_source() {
    valid_ipv4 "${1%%/*}" || return 1
    if [[ $1 == */* ]]; then
        local prefix=${1#*/}
        [[ $prefix =~ ^[1-9][0-9]?$ ]] && (( prefix <= 32 ))
    fi
}

allowed=
address=
local_archive=
while (($#)); do
    case "$1" in
        -h|--help) usage; exit 0 ;;
        --allow|--address|--archive)
            if (($# < 2)) || [[ -z $2 || $2 == --* ]]; then
                die "Missing value for $1."
            fi
            case "$1" in
                --allow) allowed=$2 ;;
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
[[ $repository =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ && $release_tag =~ ^v[A-Za-z0-9._-]+$ &&
   $package_sha256 =~ ^[a-f0-9]{64}$ ]] || die 'Use the installer attached to a Witsee Companion GitHub release.'

if [[ -z $address ]]; then
    read -ra guest_addresses <<< "$(hostname -I)"
    for candidate in "${guest_addresses[@]}"; do
        if valid_ipv4 "$candidate"; then
            [[ -z $address ]] || die 'The guest has multiple IPv4 addresses. Choose one with --address.'
            address=$candidate
        fi
    done
fi
valid_ipv4 "$address" || die 'Set up the guest network or pass its IPv4 address with --address.'

if [[ -z $allowed ]]; then
    ssh_source=${SSH_CONNECTION:-}
    ssh_source=${ssh_source%% *}
    if valid_ipv4 "$ssh_source"; then
        allowed=$ssh_source
    elif [[ -t 0 ]]; then
        read -r -p 'IPv4 address or CIDR allowed to open Companion over HTTPS: ' allowed
    fi
fi
valid_source "$allowed" || die 'Use --allow with your workstation IPv4 address or its management CIDR.'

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
bash "$scratch/install-in-guest.sh" "$scratch" "$address" "$allowed" "$release_tag"

printf '\nWitsee Companion is running at https://%s/.\n' "$address"
printf 'HTTPS is restricted to %s. Copy the public setup CA from /etc/witsee-companion/tls/ca.crt to your workstation and trust it before creating the first administrator.\n' "$allowed"
