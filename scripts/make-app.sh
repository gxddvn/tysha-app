#!/bin/sh
# Builds build/Tysha.app, so that macOS gives the Accessibility permission to Tysha and not to the terminal.
# The signature changes with every build, and macOS then wants the permission again (DM-APP-001 will fix this).
set -eu

cd "$(dirname "$0")/.."
swift build -c release
program=.build/release/Tysha
version=$("$program" --version | cut -d ' ' -f 2)

app=build/Tysha.app
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
cp "$program" "$app/Contents/MacOS/Tysha"
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>dev.tysha.app</string>
    <key>CFBundleName</key><string>Tysha</string>
    <key>CFBundleExecutable</key><string>Tysha</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>$version</string>
    <key>LSMinimumSystemVersion</key><string>15.0</string>
    <key>LSUIElement</key><true/>
</dict>
</plist>
PLIST
codesign --force --sign - "$app"
echo "built $app $version"
echo "The permission belonged to the previous build. Switching it off and on does not help, reset it and grant it again:"
echo "tccutil reset Accessibility dev.tysha.app && open -n $app --args discord allow"
