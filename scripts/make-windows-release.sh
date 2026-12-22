#!/bin/sh
# Makes build/Tysha-Setup.exe, the file for GitHub Releases: a person opens it on Windows, and Tysha installs itself.
# It is Tysha.exe itself under the name of an installer. In its place it is called Tysha.exe again.
set -eu

cd "$(dirname "$0")/.."

# The tag of the release has to point to the code that is in the file.
commit=$(git rev-parse HEAD)
if [ -n "$(git status --porcelain)" ]; then
    echo "There are changes without a commit. Commit them first: the release is made from a commit." >&2
    exit 1
fi

dotnet=$(command -v dotnet || echo "$HOME/.dotnet/dotnet")
# From windows/, where global.json chooses the SDK.
(cd windows && "$dotnet" test -c Release)

file=build/Tysha-Setup.exe
version=$(sed -n 's/.*string Released = "\(.*\)";.*/\1/p' windows/TyshaCore/Version.cs)
mkdir -p build
cp windows/Tysha/bin/Release/net48/Tysha.exe "$file"
cat << END

made $file, $(du -h "$file" | cut -f 1 | tr -d ' ')
version:     $version
commit:      $commit
SHA-256:     $(shasum -a 256 "$file" | cut -d ' ' -f 1)

On GitHub: the tag windows-v$version on exactly this commit, and this file. The text is in docs/release/windows-$version.md.
END
