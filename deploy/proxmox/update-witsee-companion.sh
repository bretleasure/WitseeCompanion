#!/usr/bin/env bash
# PolyForm Noncommercial 1.0.0 https://polyformproject.org/licenses/noncommercial/1.0.0
# Required Notice: Copyright 2026 Bret Leasure (https://github.com/bretleasure)
set -Eeuo pipefail
umask 077

readonly repository='@RELEASE_REPOSITORY@'
readonly service=witsee-companion.service
readonly root=/opt/witsee-companion
readonly data=/var/lib/witsee-companion
readonly configuration=/etc/witsee-companion
readonly unit=/etc/systemd/system/witsee-companion.service
readonly updater=/usr/local/bin/witsee-companion-update
readonly asset=witsee-companion-linux-x64.tar.gz
readonly tag_pattern='^(v[A-Za-z0-9._-]+|[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?)$'

die() {
    printf 'Witsee Companion: %s\n' "$*" >&2
    exit 1
}

switch_release() {
    ln -sfn -- "$1" "$scratch/current" &&
        mv -Tf -- "$scratch/current" "$root/current"
}

# Keep local archive updates independent of jq.
release_is_older() {
    local next=${1#v} current=${2#v} version_pattern='^[0-9]+(\.[0-9]+)*$'
    local next_core=${next%%-*} current_core=${current%%-*}
    [[ $next_core =~ $version_pattern && $current_core =~ $version_pattern ]] || return 1
    if [[ $next_core != "$current_core" ]]; then
        dpkg --compare-versions "$next_core" lt "$current_core"
        return
    fi

    # At the same core version, stable outranks all prereleases.
    [[ $next == *-* ]] || return 1
    [[ $current == *-* ]] || return 0

    # SemVer compares dot-separated identifiers numerically before text, then by ASCII order.
    local LC_ALL=C i left right
    local -a candidate installed
    IFS=. read -r -a candidate <<< "${next#*-}"
    IFS=. read -r -a installed <<< "${current#*-}"
    for (( i=0; i<${#candidate[@]} && i<${#installed[@]}; i++ )); do
        left=${candidate[i]}
        right=${installed[i]}
        [[ $left == "$right" ]] && continue
        if [[ $left =~ ^[0-9]+$ ]]; then
            [[ $right =~ ^[0-9]+$ ]] || return 0
            # Compare digit counts first to avoid integer overflow.
            if (( ${#left} != ${#right} )); then
                (( ${#left} < ${#right} ))
                return
            fi
        elif [[ $right =~ ^[0-9]+$ ]]; then
            return 1
        fi
        [[ $left < $right ]]
        return
    done
    (( ${#candidate[@]} < ${#installed[@]} ))
}

list_release_pages() {
    local page=1 releases count
    while :; do
        releases=$("${download[@]}" --header 'Accept: application/vnd.github+json' \
            "https://api.github.com/repos/$repository/releases?per_page=100&page=$page") || return 1
        count=$(jq -e 'arrays | length' <<< "$releases") || return 1
        printf '%s\n' "$releases"
        if (( count < 100 )); then
            return
        fi
        (( page += 1 ))
    done
}

if [[ ${1:-} == --help && $# == 1 ]]; then
    printf '%s\n' \
        'Usage: witsee-companion-update [--include-prereleases | --archive PATH]' \
        'Update Witsee Companion to the latest stable GitHub release by default.' \
        'Use --include-prereleases to consider published prereleases as well. This requires jq.' \
        'Use --archive PATH with a local release archive and its .sha256 file.' \
        'Use update-witsee-companion.sh --install to register the command on an existing guest.'
    exit 0
fi

(( EUID == 0 )) || die 'Run this command as root inside the Companion LXC.'
[[ $repository =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] ||
    die 'Use the updater packaged for your GitHub repository.'
[[ -L $root/current && -f $unit && -d $configuration && -d $data ]] ||
    die 'The standard Companion deployment files were not found in this guest.'

if [[ ${1:-} == --install && $# == 1 ]]; then
    temp_updater=$(mktemp /usr/local/bin/.witsee-companion-update.XXXXXXXX)
    trap 'rm -f -- "$temp_updater"' EXIT
    install -m 0755 -- "$0" "$temp_updater"
    mv -Tf -- "$temp_updater" "$updater"
    if ! command -v update >/dev/null && [[ ! -e /usr/local/bin/update && ! -L /usr/local/bin/update ]]; then
        ln -s -- "$updater" /usr/local/bin/update
    fi
    if [[ $(readlink -f -- "$(command -v update || true)") == "$updater" ]]; then
        printf 'Run update inside this guest to update Witsee Companion.\n'
    else
        printf 'Run %s inside this guest to update Witsee Companion.\n' "$updater"
    fi
    exit 0
fi

local_archive=
include_prereleases=false
if [[ ${1:-} == --archive && $# == 2 && -n $2 ]]; then
    local_archive=$2
elif [[ ${1:-} == --include-prereleases && $# == 1 ]]; then
    command -v jq >/dev/null || die 'Install jq with apt-get install jq to use --include-prereleases.'
    include_prereleases=true
elif (( $# != 0 )); then
    die 'Use witsee-companion-update --help for the supported options.'
fi

exec 9>/run/lock/witsee-companion-update.lock
flock --nonblock 9 || die 'A Companion update is already running.'

previous_release=$(readlink -f -- "$root/current")
[[ $previous_release == "$root/releases/"* && -f $previous_release/WitseeCompanion.Web.dll ]] ||
    die 'The current release could not be found under the Companion releases directory.'
if [[ -f $previous_release/release-tag ]]; then
    previous_tag=$(<"$previous_release/release-tag")
else
    previous_tag=${previous_release##*/}
fi

scratch=$(mktemp -d "$root/.update.XXXXXXXX")
backup=
service_stopped=false
activation_started=false
was_running=false
finish() {
    local result=$?
    trap '' INT TERM
    trap - EXIT
    if [[ $activation_started == true ]]; then
        printf 'Startup failed. Restoring %s from %s\n' "$previous_tag" "$backup" >&2
        if systemctl stop "$service" &&
            { [[ ! -e $data ]] || mv -T -- "$data" "/var/lib/${backup##*/}.failed-state"; } &&
            tar -xzf "$backup/instance.tar.gz" -C / "${data#/}" "${unit#/}" &&
            switch_release "$previous_release" &&
            systemctl daemon-reload; then
            systemctl reset-failed "$service" || true
            printf 'Restored the previous release and its data.\n' >&2
        else
            printf 'Automatic restore failed. Recover from %s before starting the service.\n' "$backup" >&2
            service_stopped=false
        fi
    fi
    if [[ $service_stopped == true && $was_running == true ]]; then
        systemctl start "$service" ||
            printf 'The previous release could not be restarted. Check journalctl -u %s.\n' "$service" >&2
    fi
    rm -rf -- "$scratch"
    exit "$result"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

download=(curl --fail --show-error --silent --location --proto '=https' --proto-redir '=https'
    --connect-timeout 15 --max-time 600 --retry 3)
if [[ -n $local_archive ]]; then
    cp -- "$local_archive" "$scratch/$asset"
    cp -- "$local_archive.sha256" "$scratch/$asset.sha256"
else
    release_url="https://github.com/$repository/releases"
    if [[ $include_prereleases == true ]]; then
        candidate_tag=$(list_release_pages | jq -ers --arg asset "$asset" --arg installed "$previous_tag" '
            def version_order:
                ltrimstr("v")
                | capture("^(?<core>[0-9]+\\.[0-9]+\\.[0-9]+)(?:-(?<pre>[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*))?$")
                | [(.core | split(".") | map(tonumber)),
                   (.pre == null),
                   (.pre // "" | split(".") | map(
                       if test("^[0-9]+$") then [0, tonumber] else [1, .] end))];

            [
                .[][]
                | select(.draft == false and .published_at != null)
                | [.assets[]? | select(.state == "uploaded") | .name] as $files
                | select(any($files[]; . == $asset) and any($files[]; . == ($asset + ".sha256")))
                | {tag: .tag_name, version: (.tag_name | version_order)}
            ]
            | max_by(.version)
            | select(. != null)
            | if .version <= ($installed | version_order // []) then $installed else .tag end
        ') || die 'Could not select a published release with a Companion archive and checksum from GitHub.'
    else
        latest_url=$("${download[@]}" --head --output /dev/null --write-out '%{url_effective}' "$release_url/latest")
        tag_prefix="$release_url/tag/"
        candidate_tag=${latest_url:${#tag_prefix}}
        [[ ${latest_url,,} == "${tag_prefix,,}"* ]] || die 'Could not determine the latest stable release tag from GitHub.'
    fi
    [[ $candidate_tag =~ $tag_pattern ]] || die 'GitHub returned an invalid release tag.'
    if [[ $candidate_tag == "$previous_tag" ]]; then
        printf 'Witsee Companion is already on %s.\n' "$previous_tag"
        exit 0
    fi
    "${download[@]}" --output "$scratch/$asset.sha256" "$release_url/download/$candidate_tag/$asset.sha256"
    "${download[@]}" --output "$scratch/$asset" "$release_url/download/$candidate_tag/$asset"
fi

read -r checksum _ < "$scratch/$asset.sha256"
[[ $checksum =~ ^[a-fA-F0-9]{64}$ ]] || die 'The release checksum is invalid.'
(cd "$scratch" && printf '%s  %s\n' "$checksum" "$asset" | sha256sum --check --status) ||
    die 'The downloaded archive did not match its release checksum.'

mkdir -- "$scratch/package"
# The enclosing scratch directory is private. The installed app needs to be readable by its service user.
(umask 022; tar --no-same-owner --no-same-permissions -xzf "$scratch/$asset" -C "$scratch/package")
package=$scratch/package
[[ -f $package/app/WitseeCompanion.Web.dll && -f $package/release-tag &&
   -f $package/witsee-companion.service && -f $package/update-witsee-companion.sh ]] ||
    die 'The archive is missing Companion deployment files.'
archive_tag=$(<"$package/release-tag")
[[ $archive_tag =~ $tag_pattern && $archive_tag == "${candidate_tag:-$archive_tag}" ]] ||
    die 'The tag inside the archive does not match the release.'
candidate_tag=$archive_tag
if [[ $candidate_tag == "$previous_tag" ]]; then
    printf 'Witsee Companion is already on %s.\n' "$previous_tag"
    exit 0
fi

if release_is_older "$candidate_tag" "$previous_tag"; then
    die "Release $candidate_tag is older than $previous_tag. Use the backup restore procedure to roll back."
fi

if [[ $(realpath -- "$data") != "$data" ]] || mountpoint -q "$data"; then
    die 'The automatic update requires the standard state directory on the guest disk. Use the manual upgrade guide.'
fi

release_dir=$(mktemp -d "$root/releases/$candidate_tag.XXXXXXXX")
chmod 0755 "$release_dir"
cp -a -- "$package/app/." "$release_dir/"
install -m 0644 -- "$package/release-tag" "$release_dir/release-tag"
chmod -R go-w -- "$release_dir"

export DEBIAN_FRONTEND=noninteractive
apt-get -o Acquire::Retries=3 update
apt-get -o Acquire::Retries=3 install -y aspnetcore-runtime-10.0

if systemctl is-active --quiet "$service"; then
    was_running=true
fi
service_stopped=true
systemctl stop "$service"
backup=$(mktemp -d /var/backups/witsee-companion.XXXXXXXX)
tar -C / -czf "$backup/instance.tar.gz" "${data#/}" "${configuration#/}" "${unit#/}"
printf '%s\n' "$previous_release" > "$backup/release-path"
printf 'Backed up %s to %s.\n' "$previous_tag" "$backup"

activation_started=true
switch_release "$release_dir"
install -m 0644 -- "$package/witsee-companion.service" "$unit"
systemctl daemon-reload
[[ $(systemctl show --value --property=Type "$service") == notify ]] ||
    die 'The service must use Type=notify to wait for the database migration.'
systemctl reset-failed "$service" || true
systemctl start "$service"
systemctl is-active --quiet "$service"
activation_started=false
service_stopped=false
printf 'Witsee Companion %s started successfully.\n' "$candidate_tag"
bash "$package/update-witsee-companion.sh" --install
