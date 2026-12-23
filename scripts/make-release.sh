#!/bin/sh
# Makes build/Tysha.dmg, the file for GitHub Releases: a person opens it, opens Tysha in it, and Tysha installs itself.
# It must be made on the Mac with the certificate of all the earlier releases. With another one everybody who has Tysha
# would have to give it the permission again.
set -eu

cd "$(dirname "$0")/.."
# As in make-app.sh. The lipo of a newer Xcode also reads its arguments in another way.
export DEVELOPER_DIR=/Library/Developer/CommandLineTools

# The fingerprint of that certificate. It is in every signed Tysha, so it is no secret.
released_with=9002AD45776B83DCBB18CAE9534A9DC23D079D84
certificate=$(scripts/certificate.sh find)
if [ "$certificate" != "$released_with" ]; then
    echo "This certificate is not the one of the earlier releases. Everybody would have to give the permission again." >&2
    exit 1
fi

# The tag of the release has to point to the code that is in the file.
commit=$(git rev-parse HEAD)
if [ -n "$(git status --porcelain)" ]; then
    echo "There are changes without a commit. Commit them first: the release is made from a commit." >&2
    exit 1
fi

scripts/make-app.sh universal

app=build/Tysha.app
image=build/Tysha.dmg
version=$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")
volume="Tysha $version"

work=$(mktemp -d build/image.XXXXXX)
finish() {
    if [ -d "$work/mounted/Tysha.app" ]; then hdiutil detach -quiet "$work/mounted"; fi
    rm -rf "$work"
}
trap finish EXIT
trap 'exit 1' HUP INT TERM

mkdir "$work/files" "$work/mounted"
ditto "$app" "$work/files/Tysha.app"
for text in Resources/disk-image/*.txt; do
    # The three bytes tell TextEdit that this is UTF-8. Otherwise it may show Ukrainian as nonsense.
    { printf '\357\273\277'; cat "$text"; } > "$work/files/$(basename "$text")"
done
hdiutil create -quiet -volname "$volume" -srcfolder "$work/files" -fs HFS+ -format UDZO "$work/Tysha.dmg"

# What a person will get, looked at in the image itself.
hdiutil attach -quiet -nobrowse -readonly -mountpoint "$work/mounted" "$work/Tysha.dmg"
packed="$work/mounted/Tysha.app"
codesign --verify --strict "$packed"
lipo "$packed/Contents/MacOS/Tysha" -verify_arch arm64 x86_64
requirement=$(codesign --display --requirements - "$packed" 2> /dev/null | sed -n 's/^.*designated => //p')
hdiutil detach -quiet "$work/mounted"

rm -f "$image"
mv "$work/Tysha.dmg" "$image"
cat << END

made $image, $(du -h "$image" | cut -f 1 | tr -d ' '), for Apple silicon and Intel
version:     $version
commit:      $commit
signature:   $requirement
SHA-256:     $(shasum -a 256 "$image" | cut -d ' ' -f 1)

On GitHub: the tag v$version on exactly this commit, and this file. The text is in docs/release/$version.md.
END
