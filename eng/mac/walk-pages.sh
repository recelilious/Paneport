    if find_lines; then
        for file in "$container"/Library/Caches/Paneport/logs/*; do
            [ -f "$file" ] || continue
            say "the end of the app's log $(basename "$file"):"
            tail -n 80 "$file" | scrub
        done
    fi
#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Walks the pages of the device test flavor in the iOS simulator (C-0011 section 4,
# docs/design/ios-app-head.md section 10):
#
#   eng/mac/walk-pages.sh [--limit <seconds>] <app>
#
#   <app>    the simulator build of tests/device, Paneport.DeviceTest.app
#   --limit  how long the walk may take from its launch to its final line, 420 seconds by default
#
# It makes a simulated iPhone of its own from a runtime that the selected Xcode already has and
# deletes it at the end. It never downloads a runtime. The app opens the pages itself, when its
# launch has the argument --page-walk (tests/device/PageWalk.cs), and prints a line before a page
# opens, a line with its result, and a final line, to standard output and to the file
# Library/Caches/Paneport/page-walk.txt in its data container. The verdict comes from the file's
# lines and the time limit, never from the exit status of simctl or from the app's output, which can
# lose its last lines when the app ends quickly. The walk fails when a page fails, when the app ends
# early (simctl's end) and when the final line does not come, and the script then names the last page
# that was opened and prints what the simulator recorded about a crash.
#
# Before the walk it launches the app with planted pages, each of which must fail in its own way
# and be named, so that a walk that can no longer fail is found. Bash 3.2 (C-0010 section 1).

set -euo pipefail

say() {
    printf 'walk-pages: %s\n' "$*"
}

fail() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        printf '::error title=Simulator walk::%s\n' "$*"
    fi
    printf 'walk-pages: %s\n' "$*" >&2
    exit 1
}

usage="usage: eng/mac/walk-pages.sh [--limit <seconds>] <app>"
limit=420
app=
while [ $# -gt 0 ]; do
    case "$1" in
        --limit)
            [ $# -ge 2 ] || fail "$usage"
            limit=$2
            shift 2
            ;;
        -*) fail "unknown option $1; $usage" ;;
        *)
            [ -z "$app" ] || fail "$usage"
            app=$1
            shift
            ;;
    esac
done
[ -n "$app" ] || fail "$usage"
case "$limit" in
    '' | *[!0-9]*) fail "--limit must be a number of seconds, not $limit." ;;
esac
[ -f "$app/Info.plist" ] || fail "$app is not an app bundle."
bundle=$(plutil -extract CFBundleIdentifier raw -o - "$app/Info.plist")
executable=$(plutil -extract CFBundleExecutable raw -o - "$app/Info.plist")

work=$(mktemp -d)
device=
clean_up() {
    if [ -n "$device" ]; then
        xcrun simctl shutdown "$device" > /dev/null 2>&1 || true
        xcrun simctl delete "$device" > /dev/null 2>&1 || true
    fi
    rm -rf "$work"
}
trap clean_up EXIT

# Takes what names the machine or a device out of a text: the home folder, the user and host names,
# and identifiers in the shape of a UUID.
scrub() {
    local user
    local host
    user=$(id -un)
    host=$(hostname -s)
    sed -E -e "s|$HOME|~|g" -e "s|/Users/$user|~|g" -e "s|$host|<host>|g" \
        -e 's/[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}/<uuid>/g'
}

# --- The signatures ---------------------------------------------------------------------------

# Ad hoc, which takes no identity (C-0011 section 4): the build strips the runtime's libraries after
# their linker signed them, and the kernel ends a process that maps a page whose signature does not
# match. The signature holds no entitlements, because a Mac ends an ad-hoc-signed process with a
# restricted one; the simulator reads them from a section of the executable.
find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print |
    while IFS= read -r item; do
        codesign --force --sign - --timestamp=none "$item" 2> /dev/null || fail "$(basename "$item") could not be signed ad hoc."
    done
codesign --force --sign - --timestamp=none "$app" 2> /dev/null || fail "The app could not be signed ad hoc."

# --- The device -------------------------------------------------------------------------------

# The newest runtime that is not newer than the SDK of the selected Xcode, or else the oldest one
# that is newer, among those with one of the iPhones that Paneport supports (C-0001 section 2).
sdk=$(xcrun --sdk iphonesimulator --show-sdk-version)
choice=$(xcrun simctl list -j runtimes | jq -r --arg sdk "$sdk" '
    def number: split(".") | map(tonumber);
    ["iPhone 18 Pro", "iPhone 17 Pro", "iPhone 18 Pro Max", "iPhone 17 Pro Max"] as $phones
    | [.runtimes[]
        | select(.platform == "iOS" and .isAvailable)
        | . as $runtime
        | [$phones[] as $name | $runtime.supportedDeviceTypes[]? | select(.name == $name)][0]
        | select(. != null)
        | {version: $runtime.version, runtime: $runtime.identifier, type: .identifier, name: .name}]
    | ([.[] | select((.version | number) <= ($sdk | number))] | max_by(.version | number))
        // ([.[] | select((.version | number) > ($sdk | number))] | min_by(.version | number))
        // empty
    | [.runtime, .type, .version, .name] | join("|")')
[ -n "$choice" ] || fail "The selected Xcode has no iOS simulator runtime with an iPhone that Paneport supports, and the walk downloads none."
IFS='|' read -r runtime type version name <<< "$choice"
say "walking on a simulated $name with iOS $version; the selected Xcode's SDK is $sdk."

started=$SECONDS
device=$(xcrun simctl create "Paneport page walk" "$type" "$runtime")
xcrun simctl bootstatus "$device" -b > "$work/boot.txt" 2>&1 || {
    tail -n 20 "$work/boot.txt" | scrub
    fail "The simulated iPhone did not boot."
}
say "the simulated iPhone booted in $((SECONDS - started)) s."
started=$SECONDS
xcrun simctl install "$device" "$app"
say "the app was installed in $((SECONDS - started)) s."

# The file of the walk's lines in the app's data container (tests/device/PageWalk.cs). The container
# stays the same for each launch of this install, but the simulator may make it only at the first
# launch, so each launch looks it up until it is found. Sets container and lines, or returns 1.
container=
lines=
find_lines() {
    if [ -z "$container" ]; then
        container=$(xcrun simctl get_app_container "$device" "$bundle" data 2> /dev/null || true)
        if [ -z "$container" ] || [ ! -d "$container" ]; then
            container=
            return 1
        fi
        lines="$container/Library/Caches/Paneport/page-walk.txt"
    fi
}

# The line that the walk prints on standard output when it cannot write the file.
unwritable="page-walk: the walk's lines could not be written to "

# --- One launch -------------------------------------------------------------------------------

# Launches the app with an argument and waits for the final line, the app's end or the time limit.
# Sets outcome to passed, or to what went wrong; output names the file with what the app printed, and
# lines the file with the walk's lines, which is deleted before the launch. The app makes it with its
# first line, so a missing file means that the walk wrote nothing. A line is in the file before the
# app goes on, and simctl ends after the app, so the file is whole once simctl has ended. Standard
# output only tells that the app could not write the file, which fails the launch; a pass comes only
# from the file. With a third argument the launch also ends that many seconds after its first page
# was opened, so that a slow launch does not count as a slow page.
launch() {
    local argument=$1
    local seconds=$2
    local after_opening=${3:-}
    local begun=$SECONDS
    local opened=
    local simctl
    local last
    output="$work/output.txt"
    if find_lines; then
        rm -f "$lines"
        [ ! -e "$lines" ] || fail "The file of the walk's lines could not be deleted."
    fi
    touch "$work/launched"
    launched_at=$(date -u '+%Y-%m-%d %H:%M:%S')
    xcrun simctl launch --console --terminate-running-process "$device" "$bundle" "$argument" \
        > "$output" 2>&1 &
    simctl=$!
    outcome=
    while [ -z "$outcome" ]; do
        find_lines || true
        if [ -n "$after_opening" ] && [ -z "$opened" ] && grep -q '^page-walk: opening ' "$lines" 2> /dev/null; then
            opened=$SECONDS
        fi
        if grep -q '^page-walk: done: ' "$lines" 2> /dev/null; then
            outcome=finished
        elif grep -qF "$unwritable" "$output"; then
            outcome=unwritable
        elif ! kill -0 "$simctl" 2> /dev/null; then
            # The last lines may have come after the look above.
            if grep -q '^page-walk: done: ' "$lines" 2> /dev/null; then outcome=finished; else outcome=ended; fi
        elif [ -n "$opened" ] && [ $((SECONDS - opened)) -ge "$after_opening" ]; then
            outcome=late
            seconds="$after_opening s with an open page"
        elif [ $((SECONDS - begun)) -ge "$seconds" ]; then
            outcome=late
            seconds="$seconds s"
        else
            sleep 1
        fi
    done
    xcrun simctl terminate "$device" "$bundle" > /dev/null 2>&1 || true
    kill "$simctl" 2> /dev/null || true
    wait "$simctl" 2> /dev/null || true

    # A failure to write the file is the cause of any outcome but a final line in the file.
    if [ "$outcome" != finished ] && grep -qF "$unwritable" "$output"; then
        outcome="the app could not write the walk's lines: $(grep -F -m 1 "$unwritable" "$output" | cut -c $((${#unwritable} + 1))-)"
        return
    fi
    find_lines || true
    if [ -z "$lines" ] || [ ! -f "$lines" ]; then
        case "$outcome" in
            ended) outcome="the app ended before the walk started" ;;
            late) outcome="no final line after $seconds; the walk did not start" ;;
        esac
        return
    fi
    last=$(sed -n 's/^page-walk: opening //p' "$lines" | tail -n 1)
    last=${last:-none}
    case "$outcome" in
        finished)
            if grep -q '^page-walk: done: [1-9][0-9]* pages, 0 failed$' "$lines"; then
                outcome=passed
            else
                outcome="failed pages: $(sed -n 's/^page-walk: FAIL //p' "$lines" | paste -s -d ';' -)"
            fi
            ;;
        ended) outcome="the app ended before the final line; the last page opened: $last" ;;
        late) outcome="no final line after $seconds; the last page opened: $last" ;;
    esac
}

# --- What a failed launch recorded -------------------------------------------------------------

# What the simulator recorded about a crash since the launch: the crash report's time, exception and
# termination and the frames of the thread that crashed, never the whole report, which names the
# machine. The report can come some seconds after the crash, so one of the launch before can be
# among them; its time, against the launch's, tells.
show_crash_reports() {
    local waited=0
    local reports
    local written
    while :; do
        reports=$(find "$HOME/Library/Logs/DiagnosticReports" -name "$executable-*.ips" \
            -newer "$work/launched" 2> /dev/null || true)
        if [ -n "$reports" ] || [ "$waited" -ge 60 ]; then
            break
        fi
        sleep 1
        waited=$((waited + 1))
    done
    if [ -z "$reports" ]; then
        say "the simulator recorded no crash report."
        return
    fi
    while IFS= read -r report; do
        written=$(head -n 1 "$report" | jq -r '.timestamp // empty' 2> /dev/null || true)
        say "the simulator's crash report, of ${written:-an unknown time}:"
        tail -n +2 "$report" | jq -r '
            def frames($images): .[0:40][] |
                "  \($images[.imageIndex].name // "?") \(.symbol // "+\(.imageOffset)")";
            .usedImages as $images
            | "exception: \(.exception // {} | [.type, .signal, .subtype] | map(select(. != null)) | join(" "))",
              "termination: \(.termination // {} | [.namespace, .code, .indicator] | map(select(. != null) | tostring) | join(" "))",
              ((.asi // {}) | to_entries[] | "\(.key): \(.value | tostring)"),
              (if .lastExceptionBacktrace then "last exception:", (.lastExceptionBacktrace | frames($images)) else empty end),
              "crashed thread:", (.threads[.faultingThread // 0].frames // [] | frames($images))' | scrub ||
            say "the report could not be read."
    done <<< "$reports"
}

# The walk's lines, the end of what the app printed and logged, and the crash reports, of a launch
# that failed.
explain() {
    local file
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::group::What the app and the simulator recorded"
    fi
    say "the launch began at $launched_at UTC."
    if [ -f "$lines" ]; then
        say "the walk's lines:"
        tail -n 120 "$lines" | scrub
    else
        say "the walk wrote no line."
    fi
    say "the end of the app's output:"
    tail -n 120 "$output" | scrub
    if find_lines; then
        for file in "$container"/Library/Caches/Paneport/logs/*; do
            [ -f "$file" ] || continue
            say "the end of the app's log $(basename "$file"):"
            tail -n 80 "$file" | scrub
        done
    fi
    show_crash_reports
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::endgroup::"
    fi
}

# --- The planted pages ------------------------------------------------------------------------

# Each plant, the limit of its launch in seconds, how its outcome must start, and for the page that
# blocks the UI thread the seconds it may stay open. The first launch after the boot of a new device
# took up to 172 seconds.
planted() {
    local plant=$1
    local seconds=$2
    local expected=$3
    local after_opening=${4:-}
    local begun=$SECONDS
    launch "--page-walk-plant=$plant" "$seconds" "$after_opening"
    case "$outcome" in
        "$expected"*) say "planted $plant failed as expected in $((SECONDS - begun)) s: $outcome" ;;
        *)
            explain
            fail "The planted page $plant did not fail as it must: $outcome"
            ;;
    esac
}

started=$SECONDS
planted load-error 480 "failed pages: Planted load-error: load error: "
planted creation-error 120 "failed pages: Developer > Planted creation-error: FAIL: System.InvalidOperationException"
planted no-view 120 "failed pages: Planted no-view: no view template matches "
planted layout-throw 120 "the app ended before the final line; the last page opened: Planted layout-throw"
planted early-end 120 "the app ended before the final line; the last page opened: Planted early-end"
planted hang 120 "no final line after 15 s with an open page; the last page opened: Planted hang" 15
say "the planted pages took $((SECONDS - started)) s."

# --- The walk ---------------------------------------------------------------------------------

started=$SECONDS
launch --page-walk "$limit"
grep '^page-walk: ' "$lines" 2> /dev/null | scrub || true
if [ "$outcome" = passed ] && ! grep -q '^page-walk: ok Developer > ' "$lines"; then
    outcome="the walk opened no page of the developer menu"
fi
if [ "$outcome" = passed ]; then
    say "every page opened, in $((SECONDS - started)) s."
    exit 0
fi

explain
fail "$outcome"
