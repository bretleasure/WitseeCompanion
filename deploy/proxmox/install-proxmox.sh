#!/usr/bin/env bash
set -Eeuo pipefail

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

Creates an unprivileged Debian 13 LXC with DHCP, HTTPS, and Witsee Companion.
Defaults are 2 CPU cores, 1024 MiB RAM, and 8 GiB of root storage.

  --allow IP[/PREFIX]    IPv4 workstation or management network allowed over HTTPS
  --ctid ID              Container ID (default: next available)
  --hostname NAME       Guest hostname (default: witsee-companion-CTID)
  --bridge NAME         Network bridge (default: vmbr0)
  --storage NAME        Root disk storage (default: prefer local-lvm)
  --template-storage NAME
                        Template storage (default: prefer local)
  --cores N             CPU cores (default: 2)
  --memory N            RAM in MiB (default: 1024)
  --disk N              Root disk in GiB (default: 8)
  --archive FILE        Use a local copy of this exact release package
  -h, --help            Show this help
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

storage_for() {
    local content=$1 requested=$2 preferred=$3
    local available
    available=$(pvesm status --content "$content" --enabled 1) || return
    awk -v requested="$requested" -v preferred="$preferred" '
        $3 == "active" {
            if (!first) first = $1
            if ($1 == requested) selected = $1
            if ($1 == preferred) fallback = $1
        }
        END {
            if (requested && selected) print selected
            else if (!requested && fallback) print fallback
            else if (!requested && first) print first
            else exit 1
        }' <<< "$available"
}

allowed=
ctid=
hostname=
bridge=vmbr0
storage=
template_storage=
cores=2
memory=1024
disk=8
local_archive=

while (($#)); do
    case "$1" in
        -h|--help) usage; exit 0 ;;
        --allow|--ctid|--hostname|--bridge|--storage|--template-storage|--cores|--memory|--disk|--archive)
            if (($# < 2)) || [[ $2 == --* ]]; then
                die "Missing value for $1."
            fi
            case "$1" in
                --allow) allowed=$2 ;;
                --ctid) ctid=$2 ;;
                --hostname) hostname=$2 ;;
                --bridge) bridge=$2 ;;
                --storage) storage=$2 ;;
                --template-storage) template_storage=$2 ;;
                --cores) cores=$2 ;;
                --memory) memory=$2 ;;
                --disk) disk=$2 ;;
                --archive) local_archive=$2 ;;
            esac
            shift 2
            ;;
        *) die "Unknown argument $1. Run with --help." ;;
    esac
done

[[ $repository =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ && $release_tag =~ ^v[A-Za-z0-9._-]+$ &&
   $package_sha256 =~ ^[a-f0-9]{64}$ ]] || die 'Use the installer attached to a Witsee Companion GitHub release.'
(( EUID == 0 )) || die 'Run this from a root shell on the Proxmox VE host.'
[[ $(uname -m) == x86_64 ]] || die 'This installer publishes a Linux x64 package.'
for command in pct pvesh pveam pvesm curl sha256sum ip; do
    command -v "$command" >/dev/null || die "Required host command could not be found: $command."
done
if [[ ! $bridge =~ ^[A-Za-z0-9_.-]+$ ]] || ! ip link show dev "$bridge" >/dev/null 2>&1; then
    die 'Choose an existing network bridge with --bridge.'
fi
for value in "$cores" "$memory" "$disk"; do
    [[ $value =~ ^[1-9][0-9]*$ ]] || die 'CPU, memory, and disk values must be positive whole numbers.'
done
for name in "$storage" "$template_storage"; do
    [[ -z $name || $name =~ ^[A-Za-z0-9][A-Za-z0-9_.-]*$ ]] || die 'Invalid Proxmox storage name.'
done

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

if [[ -z $ctid ]]; then
    nextid=$(pvesh get /cluster/nextid --output-format json)
    ctid=${nextid//\"/}
fi
[[ $ctid =~ ^[1-9][0-9]{2,8}$ ]] || die 'Choose a Proxmox container ID from 100 to 999999999.'
hostname=${hostname:-witsee-companion-$ctid}
[[ $hostname =~ ^[a-zA-Z0-9]([a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?$ ]] || die 'Choose a valid guest hostname.'
storage=$(storage_for rootdir "$storage" local-lvm) || die 'Choose enabled storage that supports container root disks.'
template_storage=$(storage_for vztmpl "$template_storage" local) || die 'Choose enabled storage that supports container templates.'

scratch=$(mktemp -d)
created=
cleanup() {
    local status=$?
    rm -rf -- "$scratch"
    if ((status != 0)) && [[ -n $created ]]; then
        printf 'Container %s was kept. Inspect it with pct status %s and pct enter %s.\n' "$ctid" "$ctid" "$ctid" >&2
    fi
}
trap cleanup EXIT

printf 'Checking Witsee Companion %s for container %s on %s.\n' "$release_tag" "$ctid" "$bridge"
if [[ -n $local_archive ]]; then
    cp -- "$local_archive" "$scratch/$asset"
else
    curl --proto '=https' --proto-redir '=https' --fail --show-error --location --retry 3 \
        --output "$scratch/$asset" "https://github.com/$repository/releases/download/$release_tag/$asset"
fi
(cd "$scratch" && printf '%s  %s\n' "$package_sha256" "$asset" | sha256sum --check --status) ||
    die 'The release package checksum did not match this installer.'

pveam update
template=$(pveam available --section system |
    awk '$2 ~ /^debian-13-standard_.*_amd64\.tar\.(zst|xz|gz)$/ { print $2 }' |
    sort -V | tail -n 1)
[[ -n $template ]] || die 'The Proxmox template catalog did not contain Debian 13 amd64.'
template_volume="$template_storage:vztmpl/$template"
if ! pveam list "$template_storage" | awk -v expected="$template_volume" '$1 == expected { found = 1 } END { exit !found }'; then
    pveam download "$template_storage" "$template"
fi

pct create "$ctid" "$template_volume" --unprivileged 1 --hostname "$hostname" \
    --cores "$cores" --memory "$memory" --rootfs "$storage:$disk" \
    --net0 "name=eth0,bridge=$bridge,ip=dhcp"
created=yes
pct start "$ctid"

printf 'Waiting for the guest to receive an IPv4 address by DHCP.\n'
address=
for _ in {1..60}; do
    address=$(pct exec "$ctid" -- ip -4 -o addr show dev eth0 scope global 2>/dev/null |
        awk 'NR == 1 { split($4, network, "/"); print network[1] }') || address=
    if valid_ipv4 "$address"; then
        break
    fi
    sleep 2
done
valid_ipv4 "$address" || die 'The guest did not receive an IPv4 address. Check DHCP and the selected bridge.'

guest_stage=$(pct exec "$ctid" -- mktemp -d /root/witsee-install.XXXXXXXX)
[[ $guest_stage =~ ^/root/witsee-install\.[A-Za-z0-9]+$ ]] || die 'Could not create a private guest staging directory.'
pct push "$ctid" "$scratch/$asset" "$guest_stage/$asset" --perms 0600
pct exec "$ctid" -- tar --no-same-owner --no-same-permissions -xzf "$guest_stage/$asset" -C "$guest_stage"
pct exec "$ctid" -- bash "$guest_stage/install-in-guest.sh" "$guest_stage" "$address" "$allowed" "$release_tag"
pct set "$ctid" --onboot 1
pct exec "$ctid" -- rm -rf -- "$guest_stage"
created=

printf '\nWitsee Companion is running at https://%s/ in container %s.\n' "$address" "$ctid"
printf 'HTTPS is restricted to %s. Trust the installation CA on your workstation before creating the first administrator.\n' "$allowed"
printf 'Export its public certificate with:\n'
printf '  pct pull %s /etc/witsee-companion/tls/ca.crt ./witsee-companion-%s-ca.crt\n' "$ctid" "$ctid"
