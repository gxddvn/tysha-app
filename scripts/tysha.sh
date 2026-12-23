#!/bin/sh
# Installs Tysha for this user: it starts at login and comes back after a crash.
#
#   tysha.sh install      builds and starts it; the next time puts the new version in place of the old one
#   tysha.sh uninstall    stops it, so that it puts the headphones back, and removes everything that install has brought
#   tysha.sh status       tells whether it is installed and running, the version, the permission and the log
set -eu

cd "$(dirname "$0")/.."
# Always with Command Line Tools, also when Xcode is chosen on this Mac: its Swift puts what it builds into other folders, and
# its SDK is newer than the one Tysha was tried with.
export DEVELOPER_DIR=/Library/Developer/CommandLineTools

name=Tysha
bundle_id=dev.tysha.app
certificate="Tysha Local Signing"

user=$(id -u)
job="gui/$user/$bundle_id"
app="$HOME/Applications/$name.app"
agent="$HOME/Library/LaunchAgents/$bundle_id.plist"
log="$HOME/Library/Logs/$name.log"

is_loaded() { launchctl print "$job" > /dev/null 2>&1; }

# Tysha puts itself in its place, see Sources/Tysha/Installation.swift. So a copy opened by hand does the same.
install() {
    scripts/make-app.sh
    "build/$name.app/Contents/MacOS/$name" --install
    echo
    status
}

# Built anew, because the installed version may be too old to know how.
uninstall() {
    swift build -c release
    ".build/release/$name" --uninstall
    cat << END

Only you can give Tysha its permission and its certificate, so they stay for the next install. To remove them too:
tccutil reset Accessibility $bundle_id
security delete-identity -c "$certificate"
END
}

status() {
    if [ -d "$app" ]; then
        info="$app/Contents/Info.plist"
        version=$(plutil -extract CFBundleShortVersionString raw "$info")
        echo "installed:   $version ($(plutil -extract CFBundleVersion raw "$info")), $app"
    else
        echo "installed:   no"
    fi

    if [ ! -e "$agent" ]; then
        echo "at login:    does not start"
    elif is_loaded; then
        echo "at login:    starts"
    else
        echo "at login:    macOS has not loaded it, see System Settings → General → Login Items & Extensions"
    fi

    # Without arguments: the rest are short questions to Tysha, not the background run.
    processes=$(LC_ALL=C ps -x -U "$user" -ww -o pid=,lstart=,args= | grep "/$name\$" || true)
    if [ -z "$processes" ]; then
        echo "running:     no"
        if is_loaded; then echo "             To start it: open $app"; fi
    else
        echo "$processes" | while read -r process _ month day time year program; do
            echo "running:     process $process since $day $month $year $time, $program"
        done
    fi

    if [ -d "$app" ]; then
        permission=$(ask_permission)
        echo "permission:  $permission"
        if [ "$permission" = no ]; then
            echo "             Turn on Tysha in System Settings → Privacy & Security → Accessibility. If it is on there,"
            echo "             the signature has changed: tccutil reset Accessibility $bundle_id, then install again."
        fi
    fi

    if [ -e "$log" ]; then
        echo "log:         $log, the last lines:"
        tail -n 5 "$log"
    else
        echo "log:         none"
    fi
}

# Only a process that macOS has started itself answers for Tysha. One started from here would answer for the terminal.
ask_permission() {
    answer=$(mktemp)
    if open -n -g --stdout "$answer" "$app" --args --has-permission; then
        for _ in $(seq 50); do
            if [ -s "$answer" ]; then break; fi
            sleep 0.1
        done
    fi
    if [ -s "$answer" ]; then cat "$answer"; else echo "could not find out"; fi
    rm -f "$answer"
}

case "${1:-}" in
install | uninstall | status) "$1" ;;
*)
    echo "usage: tysha.sh install | uninstall | status" >&2
    exit 64
    ;;
esac
