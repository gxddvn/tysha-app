#!/bin/sh
# The local certificate that signs Tysha. macOS ties the Accessibility permission to it, so a rebuild keeps the permission.
# It stays in the login keychain of this Mac. Nothing here asks the system to trust it, and Tysha does not need that.
#
#   certificate.sh create    creates it, once per Mac
#   certificate.sh find      prints its fingerprint
set -eu

name="Tysha Local Signing"

find_certificate() {
    security find-identity -p codesigning | sed -n "s/^ *[0-9]*) \([0-9A-F]*\) \"$name\".*/\1/p" | sort -u
}

create_certificate() {
    # The key has to be in a file for a moment: only the owner can read this folder, and it is gone when the script ends.
    umask 077
    work=$(mktemp -d)
    trap 'rm -rf "$work"' EXIT
    trap 'exit 1' HUP INT TERM

    cat > "$work/request.cnf" <<CONFIG
[req]
prompt = no
distinguished_name = subject
x509_extensions = usage
[subject]
CN = $name
[usage]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
CONFIG
    # Twenty years: a new certificate would mean a new permission.
    /usr/bin/openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 7300 -config "$work/request.cnf" \
        -keyout "$work/private" -out "$work/certificate" 2> /dev/null
    # The password only lives until the import below. The name of this file is what macOS calls the key in its window.
    password=$(/usr/bin/openssl rand -hex 16)
    PASSWORD=$password /usr/bin/openssl pkcs12 -export -name "$name" -inkey "$work/private" -in "$work/certificate" \
        -out "$work/$name" -passout env:PASSWORD
    keychain=$(security login-keychain | tr -d ' "')
    security import "$work/$name" -k "$keychain" -f pkcs12 -P "$password" -T /usr/bin/codesign > /dev/null
}

case "${1:-}" in
create)
    if [ -n "$(find_certificate)" ]; then
        echo "The certificate \"$name\" is already there."
        exit 0
    fi
    create_certificate
    echo "Created the certificate \"$name\" in the login keychain."
    echo "The first build asks for the password of your Mac. Choose Always Allow: after Allow every build asks again."
    echo "To remove the certificate with its key: security delete-identity -c \"$name\""
    ;;
find)
    fingerprint=$(find_certificate)
    case "$fingerprint" in
    "")
        echo "There is no certificate \"$name\" on this Mac. Create it once: scripts/certificate.sh create" >&2
        exit 1
        ;;
    *"
"*)
        echo "There are several certificates \"$name\". Keep the one that signed build/Tysha.app and delete the rest in Keychain Access." >&2
        exit 1
        ;;
    esac
    echo "$fingerprint"
    ;;
*)
    echo "usage: certificate.sh create | find" >&2
    exit 64
    ;;
esac
