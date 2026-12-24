#!/bin/sh
set -eu
umask 077

protection_root=/var/lib/witsee-companion-protection
certificate_dir="$protection_root/certificate"

if [ ! -d "$certificate_dir" ]; then
    if [ -e "$Storage__DataDirectory/witsee-companion.db" ]; then
        printf '%s\n' 'The existing database needs its Data Protection certificate. Restore the companion-protection volume.' >&2
        exit 1
    fi

    scratch=$(mktemp -d "$protection_root/.certificate.XXXXXXXX")
    trap 'rm -rf -- "$scratch"' EXIT
    openssl rand -base64 36 > "$scratch/key-protection.password"
    openssl req -x509 -newkey rsa:3072 -sha256 -days 3650 -noenc \
        -subj '/CN=Witsee Companion Data Protection' \
        -keyout "$scratch/key.pem" -out "$scratch/cert.pem"
    openssl pkcs12 -export -inkey "$scratch/key.pem" -in "$scratch/cert.pem" \
        -passout "file:$scratch/key-protection.password" -out "$scratch/key-protection.pfx"
    rm -- "$scratch/key.pem" "$scratch/cert.pem"
    mv -T -- "$scratch" "$certificate_dir"
    trap - EXIT
fi

exec "$@"
