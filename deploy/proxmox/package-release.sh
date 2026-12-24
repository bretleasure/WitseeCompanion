#!/usr/bin/env bash
set -Eeuo pipefail

if (($# != 3)); then
    printf 'Usage: bash deploy/proxmox/package-release.sh OWNER/REPOSITORY TAG OUTPUT_DIRECTORY\n' >&2
    exit 1
fi

repository=$1
tag=$2
output=$3
version_pattern='^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$'
[[ $repository =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ && $tag =~ $version_pattern ]] || {
    printf 'Specify the GitHub repository and a semantic version tag such as 0.1.0.\n' >&2
    exit 1
}

script_dir=$(cd -- "$(dirname -- "$0")" && pwd)
source_dir=$(cd -- "$script_dir/../.." && pwd)
mkdir -p -- "$output"
output=$(cd -- "$output" && pwd)
stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT

dotnet publish "$source_dir/WitseeCompanion.Web/WitseeCompanion.Web.csproj" -c Release -r linux-x64 \
    --self-contained false -p:UseAppHost=false -p:Version="$tag" -o "$stage/app"
cp "$script_dir"/{README.md,install-in-guest.sh,witsee-companion.service,witsee-companion.env.example,witsee-companion.nginx.conf} "$stage/"
printf '%s\n' "$tag" > "$stage/release-tag"
sed "s|@RELEASE_REPOSITORY@|$repository|g" \
    "$script_dir/update-witsee-companion.sh" > "$stage/update-witsee-companion.sh"
chmod 0755 "$stage/update-witsee-companion.sh"
cp "$stage/update-witsee-companion.sh" "$output/"
asset=witsee-companion-linux-x64.tar.gz
tar -czf "$output/$asset" -C "$stage" .
(cd "$output" && sha256sum "$asset" > "$asset.sha256")
read -r checksum _ < "$output/$asset.sha256"
sed -e "s|@RELEASE_REPOSITORY@|$repository|g" \
    -e "s|@RELEASE_TAG@|$tag|g" \
    -e "s|@PACKAGE_SHA256@|$checksum|g" \
    "$script_dir/install-proxmox.sh" > "$output/install-proxmox.sh"
chmod 0755 "$output/install-proxmox.sh"
