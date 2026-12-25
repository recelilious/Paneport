#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Takes the pictures of the player's pages in the iOS simulator (C-0011 section 4,
# docs/design/native-pages.md section 8):
#
#   eng/mac/take-native-pictures.sh [--device <file>] [--budget <seconds>] [--pages <names>] <app> <folder>
#
#   <app>       the simulator build of tests/device, Paneport.DeviceTest.app
#   <folder>    where the pictures go, one .png each
#   --device    a file with the identifier of a simulated iPhone that is up and has the app, which
#               eng/mac/walk-pages.sh --keep-device leaves; without it the script makes one of its own
#   --budget    how long the script may take, 1200 seconds by default
#   --pages     only the pictures of these pages, by their names with commas between them
#
# Each picture is a launch of its own with --native-page <page>, with which the app shows that page
# over invented titles and writes to Library/Caches/Paneport/native-page.txt when it is on the screen,
# or what failed (tests/device/NativePages). The page "walk" works the pages first, as a player would,
# and fails when a step shows something else than it should. The page "avalonia-settings" is today's
# Settings page, in the shell. A page that does not open twice fails the script. The simulated iPhone is
# deleted at the end, also the one that it was given. It never downloads a runtime. Bash 3.2 (C-0010
# section 1).

set -euo pipefail

say() {
    printf 'native-pictures: %s\n' "$*"
}

# What fail says also comes through from a call whose output is thrown away.
exec 3>&2
fail() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        printf '::error title=Pictures of the native pages::%s\n' "$*" >&3
    fi
    printf 'native-pictures: %s\n' "$*" >&3
    exit 1
}

usage="usage: eng/mac/take-native-pictures.sh [--device <file>] [--budget <seconds>] [--pages <names>] <app> <folder>"
budget=1200
device_file=
pages=
while [ $# -gt 0 ]; do
    case "$1" in
        --device)
            [ $# -ge 2 ] || fail "$usage"
            device_file=$2
            shift 2
            ;;
        --budget)
            [ $# -ge 2 ] || fail "$usage"
            budget=$2
            shift 2
            ;;
        --pages)
            [ $# -ge 2 ] && [ -n "$2" ] || fail "$usage"
            pages=$2
            shift 2
            ;;
        -*) fail "$usage" ;;
        *) break ;;
    esac
done
[ $# -eq 2 ] || fail "$usage"
case "$budget" in
    '' | *[!0-9]*) fail "$usage" ;;
esac
app=$1
pictures=$2
[ -f "$app/Info.plist" ] || fail "$app is not an app bundle."
mkdir -p "$pictures"
pictures=$(cd "$pictures" && pwd)
work=$(mktemp -d)
device=

# bounded <seconds> <command...>: macOS has no timeout, and an alarm survives exec.
bounded() {
    perl -e 'alarm shift; exec @ARGV' "$@" 3>&-
}

clean_up() {
    if [ -n "$device" ]; then
        bounded 40 xcrun simctl shutdown "$device" > /dev/null 2>&1 || true
        # What a shutdown that did not answer left behind.
        bounded 10 pkill -9 -f "CoreSimulator/Devices/$device" || true
        bounded 40 xcrun simctl delete "$device" > /dev/null 2>&1 || true
        device=
    fi
    rm -rf "$work"
}
trap clean_up EXIT

# capped <seconds> <command...>: bounded, and never longer than what is left of the budget.
capped() {
    local seconds=$1
    shift
    [ "$SECONDS" -lt "$budget" ] || fail "the $budget s of this script are spent."
    [ "$seconds" -lt "$((budget - SECONDS))" ] || seconds=$((budget - SECONDS))
    bounded "$seconds" "$@"
}

bundle=$(capped 60 plutil -extract CFBundleIdentifier raw -o - "$app/Info.plist")
executable=$(capped 60 plutil -extract CFBundleExecutable raw -o - "$app/Info.plist")

# --- The simulated iPhone -----------------------------------------------------------------------

# Makes a simulated iPhone, boots it and gives it the app, as eng/mac/walk-pages.sh does; why each
# step is there stands in that script.
make_device() {
    local sdk choice runtime type version name item
    if [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
        capped 20 dotnet build-server shutdown > /dev/null 2>&1 || true
        capped 10 sudo -n mdutil -a -i off > /dev/null 2>&1 || true
    fi
    find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print > "$work/signed.txt"
    while IFS= read -r item; do
        capped 60 codesign --force --sign - --timestamp=none "$item" 2> /dev/null
    done < "$work/signed.txt"
    capped 60 codesign --force --sign - --timestamp=none "$app" 2> /dev/null
    sdk=$(capped 60 xcrun --sdk iphonesimulator --show-sdk-version)
    capped 60 xcrun simctl list -j runtimes > "$work/runtimes.json"
    choice=$(jq -r --arg sdk "$sdk" '
        def number: split(".") | map(tonumber);
        ["iPhone 18 Pro", "iPhone 17 Pro"] as $phones
        | [.runtimes[]
            | select(.platform == "iOS" and .isAvailable and (.version | number) <= ($sdk | number))
            | . as $runtime
            | [$phones[] as $name | $runtime.supportedDeviceTypes[]? | select(.name == $name)][0]
            | select(. != null)
            | {version: $runtime.version, runtime: $runtime.identifier, type: .identifier, name: .name}]
        | (max_by(.version | number) // empty)
        | [.runtime, .type, .version, .name] | join("|")' "$work/runtimes.json")
    [ -n "$choice" ] || fail "the selected Xcode has no iOS runtime up to $sdk with an iPhone 18 Pro or 17 Pro."
    IFS='|' read -r runtime type version name <<< "$choice"
    say "a simulated $name with iOS $version; the SDK is $sdk."
    device=$(capped 120 xcrun simctl create "Paneport native pages" "$type" "$runtime")
    capped 600 xcrun simctl bootstatus "$device" -b > /dev/null
    say "the simulator is up after $SECONDS s."
    capped 300 xcrun simctl install "$device" "$app"
    say "the app is installed after $SECONDS s."
}

if [ -n "$device_file" ]; then
    [ -s "$device_file" ] || fail "$device_file names no simulated iPhone."
    IFS= read -r device < "$device_file" || true
    case "$device" in
        '' | *[!0-9A-Fa-f-]*)
            device=
            fail "$device_file names no simulated iPhone."
            ;;
    esac
else
    make_device
fi
capped 60 xcrun simctl status_bar "$device" override --time 9:41 --batteryState charged --batteryLevel 100 \
    --cellularBars 4 --wifiBars 3 || say "the status bar keeps the simulator's own values."

# --- A page ---------------------------------------------------------------------------------------

signal=
find_signal() {
    local container
    container=$(capped 60 xcrun simctl get_app_container "$device" "$bundle" data 2> /dev/null) || container=
    signal=
    [ -z "$container" ] || signal="$container/Library/Caches/Paneport/native-page.txt"
}

# wait_for <line> <seconds>: the app's line that begins so. A failed line ends the wait at once.
wait_for() {
    local end=$((SECONDS + $2))
    [ "$end" -le "$budget" ] || end=$budget
    while [ "$SECONDS" -lt "$end" ]; do
        [ -n "$signal" ] || find_signal
        if [ -n "$signal" ] && [ -f "$signal" ]; then
            ! grep -q '^failed ' "$signal" || return 1
            ! grep -q "^$1" "$signal" || return 0
        fi
        sleep 1
    done
    return 1
}

# open_page <page> <light|dark> <zh|en> <seconds>: launches the app afresh and waits until it says that
# the page is on the screen in that look and that language.
open_page() {
    local page=$1 look=$2 limit=$4
    local language=en locale=en_US
    if [ "$3" = zh ]; then
        language=zh-Hans
        locale=zh_Hans_CN
    fi
    capped 60 xcrun simctl ui "$device" appearance "$look" || true
    capped 60 xcrun simctl terminate "$device" "$bundle" > /dev/null 2>&1 || true
    # The last launch's line must not count.
    find_signal
    [ -z "$signal" ] || rm -f "$signal"
    : > "$work/app.txt"
    : > "$work/errors.txt"
    : > "$work/launched"
    capped "$limit" xcrun simctl launch --stdout="$work/app.txt" --stderr="$work/errors.txt" "$device" "$bundle" \
        --native-page "$page" -AppleLanguages "($language)" -AppleLocale "$locale" > /dev/null &&
        wait_for "ready $page $language $look " "$limit"
}

# explain: what the app left behind when a page did not open. Of a crash report only the exception,
# the termination and the frames, because the rest names the machine.
explain() {
    local report
    {
        tail -n 40 "$work/app.txt"
        tail -n 40 "$work/errors.txt"
        if [ -n "$signal" ] && [ -f "$signal" ]; then
            cat "$signal"
        fi
    } | sed "s|$HOME|~|g"
    sleep 3
    report=$(find "$HOME/Library/Logs/DiagnosticReports" -name "$executable-*.ips" -newer "$work/launched" 2> /dev/null |
        tail -n 1) || report=
    if [ -z "$report" ]; then
        say "there is no crash report."
        return 0
    fi
    say "the crash report:"
    tail -n +2 "$report" | jq -r '
        .usedImages as $images
        | "exception: \(.exception // {} | [.type, .signal, .subtype] | map(select(. != null)) | join(" "))",
          "termination: \(.termination // {} | [.namespace, .code, .indicator] | map(select(. != null) | tostring) | join(" "))",
          (.threads[.faultingThread // 0].frames // [] | .[0:20][] |
              "  \($images[.imageIndex].name // "?") \(.symbol // "+\(.imageOffset)")")' || true
}

failures=0
failed=

# picture <page> <light|dark> <zh|en> [<suffix>], with a second try. A page that --pages leaves out has none.
picture() {
    local file="$1-$2-$3${4:-}" try
    case ",${pages:-$1}," in
        *",$1,"*) ;;
        *) return 0 ;;
    esac
    for try in 1 2; do
        if open_page "$1" "$2" "$3" 60 && sleep 1 &&
            capped 60 xcrun simctl io "$device" screenshot --type=png "$pictures/$file.png" > /dev/null 2>&1; then
            say "$file: $(grep '^ready ' "$signal" | tail -n 1)"
            return 0
        fi
        say "$file failed, try $try; what the app left:"
        explain
    done
    failures=$((failures + 1))
    failed="$failed $file"
    [ "$failures" -lt 3 ] || fail "three pictures failed, so the others are not tried:$failed."
}

# --- The pictures ---------------------------------------------------------------------------------

# A simulator is slow right after its first boot, so the first launch gets more time and no picture.
# One that did not answer is started again, once.
if ! open_page shelf light zh 180; then
    say "the first launch did not show its page; what the app left:"
    explain
    say "starting the simulator again."
    capped 120 xcrun simctl shutdown "$device" || true
    capped 600 xcrun simctl bootstatus "$device" -b > /dev/null
    if ! open_page shelf light zh 180; then
        explain
        fail "the app did not show its first page in a simulator that was started again."
    fi
fi
say "the first page is there after $SECONDS s."

for look in light dark; do
    picture shelf "$look" zh
    picture shelf "$look" en
done
for page in scrolled covers empty search nothing-found; do
    picture "$page" light zh
    picture "$page" dark en
done
# The picture of the walk is the shelf to which it comes back.
picture walk light zh
# Today's Settings page, which Avalonia draws. Its line says how many Chinese letters show as boxes.
picture avalonia-settings light zh
capped 60 xcrun simctl ui "$device" content_size accessibility-large || true
picture shelf light zh -large-text

printf '%-32s %-12s %s\n' name pixels bytes
for file in "$pictures"/*.png; do
    [ -f "$file" ] || continue
    pixels=$(capped 60 sips -g pixelWidth -g pixelHeight "$file" |
        awk '/pixelWidth/ { w = $2 } /pixelHeight/ { h = $2 } END { print w "x" h }')
    printf '%-32s %-12s %s\n' "$(basename "$file")" "$pixels" "$(stat -f %z "$file")"
done

[ "$failures" -eq 0 ] || fail "$failures pictures failed:$failed."
say "every picture is there after $SECONDS s."
