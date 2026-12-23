#!/bin/sh
# Draws the pictures of the README into docs/images. Run it again when the menu or its words change.
# Shows nothing on the screen and leaves the installed Tysha alone.
set -eu

cd "$(dirname "$0")/.."
# Always with Command Line Tools, also when Xcode is chosen on this Mac: its Swift puts what it builds into other folders, and
# its SDK is newer than the one Tysha was tried with.
export DEVELOPER_DIR=/Library/Developer/CommandLineTools
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
trap 'exit 1' HUP INT TERM

swift build
# With the real menu. The pictures have to lie next to the program that draws them.
swiftc -swift-version 6 -parse-as-library -I .build/debug/Modules -o "$work/readme-images" \
    scripts/readme-images.swift Sources/Tysha/MenuView.swift Sources/Tysha/MenuLook.swift \
    .build/debug/TyshaCore.build/*.o
cp Resources/cat-*.svg Resources/icon-*.svg "$work/"
mkdir -p docs/images
"$work/readme-images" Resources/icon.svg docs/images
