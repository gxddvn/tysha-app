#!/bin/sh
# Installs Tysha for this user: it starts at login and comes back after a crash.
#
#   tysha.sh install      builds and starts it; the next time puts the new version in place of the old one
#   tysha.sh uninstall    stops it, so that it puts the headphones back, and removes everything that install has brought
#   tysha.sh status       tells whether it is installed and running, the version, the permission and the log
set -eu

cd "$(dirname "$0")/.."

name=Tysha
bundle_id=dev.tysha.app
certificate="Tysha Local Signing"

user=$(id -u)
job="gui/$user/$bundle_id"
app="$HOME/Applications/$name.app"
agent="$HOME/Library/LaunchAgents/$bundle_id.plist"
log="$HOME/Library/Logs/$name.log"
old_log="$HOME/Library/Logs/$name.old.log"
folder="$HOME/Library/Application Support/$name"
# The language and the theme of the menu, and where the icon stands in the menu bar: that macOS saves by itself.
preferences="$HOME/Library/Preferences/$bundle_id.plist"

is_loaded() { launchctl print "$job" > /dev/null 2>&1; }
is_unloaded() { ! is_loaded; }
is_running() { pgrep -U "$user" -x "$name" > /dev/null; }
is_stopped() { ! is_running; }

# Usually 0.3 s is enough, but Discord may be slow to answer.
wait_until() {
    for _ in $(seq 150); do
        if "$@"; then return 0; fi
        sleep 0.1
    done
    return 1
}

# Never by force: Tysha puts the headphones back before it ends.
stop() {
    if is_loaded; then launchctl bootout "$job" || true; fi
    wait_until is_unloaded || true
    # Another one may have been started by hand.
    pkill -U "$user" -x "$name" || true
    if ! wait_until is_stopped; then
        echo "Tysha does not stop: process $(pgrep -U "$user" -x "$name" | xargs)." >&2
        exit 1
    fi
}

# SuccessfulExit: start it again only after a failure. Interactive: otherwise launchd holds back its processor time.
# ExitTimeOut: by default launchd kills it after 5 s, and a slow Discord may need more to put the headphones back.
print_agent() {
    cat << PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key><string>$bundle_id</string>
    <key>AssociatedBundleIdentifiers</key><string>$bundle_id</string>
    <key>ProgramArguments</key><array><string>$app/Contents/MacOS/$name</string></array>
    <key>RunAtLoad</key><true/>
    <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
    <key>ProcessType</key><string>Interactive</string>
    <key>ExitTimeOut</key><integer>10</integer>
    <key>StandardOutPath</key><string>$log</string>
    <key>StandardErrorPath</key><string>$log</string>
</dict>
</plist>
PLIST
}

install() {
    scripts/make-app.sh

    # Everything that may fail comes before the stop: then the installed version just goes on.
    mkdir -p "$(dirname "$app")" "$(dirname "$agent")" "$(dirname "$log")"
    trap 'rm -rf "$app.new" "$agent.new"' EXIT
    trap 'exit 1' HUP INT TERM
    rm -rf "$app.new"
    ditto "build/$name.app" "$app.new"
    print_agent > "$agent.new"
    plutil -lint -s "$agent.new"

    stop
    rm -rf "$app"
    mv "$app.new" "$app"
    mv "$agent.new" "$agent"
    launchctl bootstrap "gui/$user" "$agent" || true

    sleep 1 # Enough to see one that ends at once or was not started at all.
    echo
    status
    is_running
}

uninstall() {
    stop
    if [ -e "$folder/headphones-off" ]; then
        echo "Tysha turned your headphones in Discord off and could not put them back. Please turn them on yourself."
    fi
    # macOS also has it in memory, and without this it would write the file again.
    defaults delete "$bundle_id" 2> /dev/null || true
    removed=
    for path in "$agent" "$app" "$folder" "$log" "$old_log" "$preferences"; do
        if [ -e "$path" ]; then
            rm -rf "$path"
            echo "removed $path"
            removed=yes
        fi
    done
    if [ -z "$removed" ]; then echo "Tysha is not installed, there is nothing to remove."; fi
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
    if open -n -g --stdout "$answer" "$app" --args --has-permission; then wait_until [ -s "$answer" ] || true; fi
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
