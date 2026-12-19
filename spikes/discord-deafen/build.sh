#!/bin/sh
# Builds "build/Tysha Spike.app". macOS ties the Accessibility permission to the exact build:
# after every rebuild the owner has to allow it again.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
app="$here/../../build/Tysha Spike.app"

rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key><string>dev.tysha.spike</string>
    <key>CFBundleName</key><string>Tysha Spike</string>
    <key>CFBundleExecutable</key><string>discord-deafen</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleShortVersionString</key><string>0.1</string>
    <key>LSMinimumSystemVersion</key><string>14.4</string>
    <key>LSUIElement</key><true/>
</dict>
</plist>
PLIST
swiftc -O "$here/main.swift" -o "$app/Contents/MacOS/discord-deafen"
codesign --force --sign - "$app"
echo "built: $app"
