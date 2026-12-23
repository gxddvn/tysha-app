#!/bin/sh
# Builds build/Tysha.app, so that macOS gives the Accessibility permission to Tysha and not to the terminal.
# Every build is signed with the same local certificate, so the permission stays. Without the certificate nothing is built:
# a one-time signature would silently lose the permission.
#
#   make-app.sh              for this Mac
#   make-app.sh universal    for Apple silicon and Intel, for a release
set -eu

cd "$(dirname "$0")/.."
# Always with Command Line Tools, also when Xcode is chosen on this Mac: its Swift puts what it builds into other folders, and
# its SDK is newer than the one Tysha was tried with.
export DEVELOPER_DIR=/Library/Developer/CommandLineTools
certificate=$(scripts/certificate.sh find)

case "${1:-}" in
"") processors=$(uname -m) ;;
universal) processors="arm64 x86_64" ;;
*)
    echo "usage: make-app.sh [universal]" >&2
    exit 64
    ;;
esac
# One after another: Command Line Tools cannot build for both at once.
programs=
for processor in $processors; do
    swift build -c release --triple "$processor-apple-macosx15.0"
    programs="$programs .build/$processor-apple-macosx/release/Tysha"
done
# Tells one build from another: the version stays the same for many of them.
commit=$(git describe --always --dirty 2> /dev/null || echo unknown)

# Everything happens next to the old app, which stays in its place until the new one is signed.
mkdir -p build
work=$(mktemp -d build/new.XXXXXX)
trap 'rm -rf "$work"' EXIT
trap 'exit 1' HUP INT TERM

new="$work/Tysha.app"
mkdir -p "$new/Contents/MacOS" "$new/Contents/Resources"
lipo -create $programs -output "$new/Contents/MacOS/Tysha"
version=$("$new/Contents/MacOS/Tysha" --version | cut -d ' ' -f 2)
# The pictures of the menu and of the menu bar, and the icon in all its sizes.
cp Resources/cat-*.svg Resources/icon-*.svg "$new/Contents/Resources/"
swift scripts/make-icon.swift Resources/icon.svg "$work/Tysha.iconset"
iconutil --convert icns --output "$new/Contents/Resources/Tysha.icns" "$work/Tysha.iconset"
cat > "$new/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>dev.tysha.app</string>
    <key>CFBundleName</key><string>Tysha</string>
    <key>CFBundleExecutable</key><string>Tysha</string>
    <key>CFBundleIconFile</key><string>Tysha</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>CFBundleVersion</key><string>$commit</string>
    <key>LSMinimumSystemVersion</key><string>15.0</string>
    <key>LSUIElement</key><true/>
</dict>
</plist>
PLIST
# No timestamp: it would come from a server of Apple.
codesign --force --timestamp=none --sign "$certificate" "$new"

# What macOS remembers together with the permission.
requirement() {
    codesign --display --requirements - "$1" 2> /dev/null | sed -n 's/^.*designated => //p'
}

app=build/Tysha.app
old_requirement=$(requirement "$app")
rm -rf "$app"
mv "$new" "$app"
echo "built $app $version ($commit)"
if [ -z "$old_requirement" ]; then
    : # Nothing to compare with.
elif [ "$(requirement "$app")" = "$old_requirement" ]; then
    echo "The signature is the same as before, so the permission stays."
else
    echo "The signature is new. Forget the old permission and give a new one, switching the old one off and on does not help:"
    echo "tccutil reset Accessibility dev.tysha.app && open -n $app --args discord allow"
fi
