#!/bin/sh
# Draws the icon of Tysha.exe from Resources/icon.svg. Run it again when the icon changes, and commit the result: GitHub
# builds Tysha.exe on Windows, where nothing here can draw it.
set -eu

cd "$(dirname "$0")/.."
swift scripts/windows-icon.swift Resources/icon.svg windows/Tysha/Tysha.ico
