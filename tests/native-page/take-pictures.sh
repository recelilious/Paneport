#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Takes the pictures of the native-page app in a simulated iPhone of its own, which it deletes at
# the end. It never downloads a runtime. Bash 3.2 (C-0010 section 1).
#
#   tests/native-page/take-pictures.sh <app> <folder for the pictures>

set -euo pipefail

say() {
    printf 'take-pictures: %s\n' "$*"
}

fail() {
    printf 'take-pictures: %s\n' "$*" >&2
    exit 1
}

# bounded <seconds> <command...>: macOS has no timeout, and an alarm survives exec.
bounded() {
    perl -e 'alarm shift; exec @ARGV' "$@"
}

[ $# -eq 2 ] || fail "usage: tests/native-page/take-pictures.sh <app> <folder for the pictures>"
app=$1
pictures=$2
[ -f "$app/Info.plist" ] || fail "$app is not an app bundle."
mkdir -p "$pictures"
pictures=$(cd "$pictures" && pwd)
bundle=io.github.recelilious.paneport.nativepage
executable=Paneport.NativePage
work=$(mktemp -d)
device=
# The script ends itself before the step's limit does, so that clean_up runs.
budget=1320

clean_up() {
    if [ -n "$device" ]; then
        bounded 60 xcrun simctl shutdown "$device" > /dev/null 2>&1 || true
        # What a shutdown that did not answer left behind.
        bounded 10 pkill -9 -f "$device" || true
        bounded 60 xcrun simctl delete "$device" > /dev/null 2>&1 || true
        device=
    fi
    rm -rf "$work"
}
trap clean_up EXIT

in_budget() {
    [ "$SECONDS" -lt "$budget" ] || fail "the $budget s of this script are spent."
}

# capped <seconds> <command...>: bounded, and never longer than what is left of the budget.
capped() {
    local seconds=$1
    shift
    in_budget
    [ "$seconds" -lt "$((budget - SECONDS))" ] || seconds=$((budget - SECONDS))
    bounded "$seconds" "$@"
}

# As eng/mac/walk-pages.sh: on GitHub's runner the build servers that the job left and Spotlight's
# indexing take the memory that the simulator needs.
if [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
    capped 20 dotnet build-server shutdown || true
    capped 10 sudo -n mdutil -a -i off || true
fi

# As eng/mac/walk-pages.sh: the build strips the runtime's libraries after their linker signed them,
# and the kernel ends an app that maps a page whose signature does not match. Ad hoc, with no identity.
find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print > "$work/signed.txt"
while IFS= read -r item; do
    capped 60 codesign --force --sign - --timestamp=none "$item"
done < "$work/signed.txt"
capped 60 codesign --force --sign - --timestamp=none "$app"

# The newest iOS runtime not newer than the SDK of the selected Xcode, with one of the two phones.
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
[ -n "$choice" ] || fail "The selected Xcode has no iOS runtime up to $sdk with an iPhone 18 Pro or 17 Pro."
IFS='|' read -r runtime type version name <<< "$choice"
say "a simulated $name with iOS $version; the SDK is $sdk."

device=$(capped 120 xcrun simctl create "Paneport native page" "$type" "$runtime")
capped 600 xcrun simctl bootstatus "$device" -b
say "the simulator is up after $SECONDS s."
capped 60 xcrun simctl status_bar "$device" override --time 9:41 --batteryState charged --batteryLevel 100 \
    --cellularBars 4 --wifiBars 3 || say "the status bar keeps the simulator's own values."
capped 300 xcrun simctl install "$device" "$app"
say "the app is installed after $SECONDS s."

failures=0

# wait_for <page> <seconds>: the app's ready line. A failed line ends the wait at once.
wait_for() {
    local end=$((SECONDS + $2))
    local container
    signal=
    while [ "$SECONDS" -lt "$end" ]; do
        if [ -z "$signal" ]; then
            container=$(capped 60 xcrun simctl get_app_container "$device" "$bundle" data 2> /dev/null) || container=
            [ -z "$container" ] || signal="$container/Library/Caches/native-page.txt"
        fi
        if [ -n "$signal" ] && [ -f "$signal" ]; then
            if grep -q '^failed ' "$signal"; then
                return 1
            fi
            if grep -q "^ready $1 " "$signal"; then
                return 0
            fi
        fi
        sleep 1
    done
    return 1
}

# open_page <page> <light|dark> <zh|en> <seconds>: launches the app afresh and waits for the page.
open_page() {
    local page=$1 look=$2 language=$3 limit=$4
    local languages locale container
    if [ "$language" = zh ]; then
        languages='(zh-Hans)'
        locale=zh_Hans_CN
    else
        languages='(en)'
        locale=en_US
    fi
    capped 60 xcrun simctl ui "$device" appearance "$look" || true
    capped 60 xcrun simctl terminate "$device" "$bundle" > /dev/null 2>&1 || true
    # The last launch's line must not count.
    container=$(capped 60 xcrun simctl get_app_container "$device" "$bundle" data 2> /dev/null) || container=
    [ -z "$container" ] || rm -f "$container/Library/Caches/native-page.txt"
    : > "$work/app.txt"
    : > "$work/errors.txt"
    : > "$work/launched"
    signal=
    capped "$limit" xcrun simctl launch --stdout="$work/app.txt" --stderr="$work/errors.txt" "$device" "$bundle" \
        --page "$page" -AppleLanguages "$languages" -AppleLocale "$locale" && wait_for "$page" "$limit"
}

# explain: what the app left behind when a page did not open. Of a crash report only the exception,
# the termination and the frames, because the rest names the machine.
explain() {
    local report
    cat "$work/app.txt" "$work/errors.txt" | tail -n 40
    if [ -n "$signal" ] && [ -f "$signal" ]; then
        cat "$signal"
    fi
    sleep 3
    report=$(find "$HOME/Library/Logs/DiagnosticReports" -name "$executable-*.ips" -newer "$work/launched" 2> /dev/null |
        tail -n 1)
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

# picture <name> <page> <light|dark> <zh|en>, with a second try.
picture() {
    local file=$1 try
    for try in 1 2; do
        in_budget
        if open_page "$2" "$3" "$4" 60 && sleep 1 &&
            capped 60 xcrun simctl io "$device" screenshot --type=png "$pictures/$file.png"; then
            say "$file: $(grep "^ready $2 " "$signal")"
            return 0
        fi
        say "$file failed, try $try; the app's output, the last 40 lines:"
        explain
    done
    failures=$((failures + 1))
    [ "$failures" -lt 3 ] || fail "three pictures failed, so the others are not tried."
}

# A simulator is slow right after its first boot, so the first launch gets more time and no picture.
# One that did not answer is started again, once. An app that does not open then never will.
signal=
if ! open_page shelf light zh 180; then
    say "the first launch did not show its page; the app's output, the last 40 lines:"
    explain
    say "starting the simulator again."
    capped 120 xcrun simctl shutdown "$device" || true
    capped 600 xcrun simctl bootstatus "$device" -b
    if ! open_page shelf light zh 180; then
        explain
        fail "the app did not show its first page in a simulator that was started again."
    fi
fi
say "the first page is there after $SECONDS s."

for page in shelf title menu; do
    for look in light dark; do
        for language in zh en; do
            picture "$page-$look-$language" "$page" "$look" "$language"
        done
    done
done
picture scrolled-light-zh scrolled light zh
picture scrolled-dark-zh scrolled dark zh
capped 60 xcrun simctl ui "$device" content_size accessibility-large || true
picture shelf-light-zh-large-text shelf light zh
capped 60 xcrun simctl ui "$device" content_size large || true

printf '%-32s %-12s %s\n' name pixels bytes
for file in "$pictures"/*.png; do
    [ -f "$file" ] || continue
    pixels=$(capped 60 sips -g pixelWidth -g pixelHeight "$file" |
        awk '/pixelWidth/ { w = $2 } /pixelHeight/ { h = $2 } END { print w "x" h }')
    printf '%-32s %-12s %s\n' "$(basename "$file")" "$pixels" "$(stat -f %z "$file")"
done

[ "$failures" -eq 0 ] || fail "$failures pictures failed."
