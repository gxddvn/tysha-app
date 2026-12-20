#!/bin/sh
# Draws the pictures of the README into docs/images. Run it again when the menu or its words change.
# Shows nothing on the screen and leaves the installed Tysha alone.
set -eu

cd "$(dirname "$0")/.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
trap 'exit 1' HUP INT TERM

swift build
# With the real menu. The cats have to lie next to the program that draws them.
swiftc -swift-version 6 -parse-as-library -I .build/debug/Modules -o "$work/readme-images" \
    scripts/readme-images.swift Sources/Tysha/MenuView.swift Sources/Tysha/MenuLook.swift \
    .build/debug/TyshaCore.build/*.o
cp Resources/cat-*.svg "$work/"
mkdir -p docs/images
"$work/readme-images" Resources/icon.svg docs/images
