#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Only on test/native-shelf: starts the app many times and leaves the first start with "Not now" each time, with the
# covers of pull request 281 and with the new ones. first-start-trial.sh <file with the device> <app>
set -u
device=$(cat "$1")
bundle=$(plutil -extract CFBundleIdentifier raw -o - "$2/Info.plist")
bounded() { perl -e 'alarm shift; exec @ARGV' "$@"; }
container=$(bounded 60 xcrun simctl get_app_container "$device" "$bundle" data)
lines="$container/Library/Caches/Paneport/page-walk.txt"
shown=" "
one() {
    local name="$1 ${2:-new}" settings stays=
    bounded 40 xcrun simctl terminate "$device" "$bundle" > /dev/null 2>&1
    settings=$(find "$container/Library" -name settings.json 2> /dev/null | head -1)
    if [ -n "$settings" ]; then
        sed -i '' 's/"firstStart" *: *"done"/"firstStart": "begun"/' "$settings"
    fi
    rm -f "$lines"
    # shellcheck disable=SC2086
    bounded 60 xcrun simctl launch "$device" "$bundle" --page-walk "--trial=$1" ${2:-} > /dev/null 2>&1
    for _ in $(seq 1 250); do
        grep -q "done:" "$lines" 2> /dev/null && break
        sleep 0.2
    done
    if [ ! -s "$lines" ] || ! grep -q "trial $1" "$lines"; then
        echo "first-start: $name: no result; the settings say $(grep -o '"firstStart"[^,}]*' "$settings" 2> /dev/null)"
        tail -3 "$lines" 2> /dev/null
        return
    fi
    grep "trial $1" "$lines" | sed "s/^/first-start: load $(sysctl -n vm.loadavg | cut -d' ' -f2): /"
    grep -q STAYS "$lines" && stays=1
    # The whole course of each kind twice, and of every one that stays.
    if [ -n "$stays" ] || [ "$(grep -o " $1${2:-new} " <<< "$shown" | wc -l)" -lt 2 ]; then
        shown="$shown $1${2:-new}  "
        grep "    " "$lines" | sed 's/^/first-start:/'
    fi
}

echo "first-start: warming up"
one none --old-covers
for round in 1 2 3 4 5 6 7; do
    echo "first-start: round $round"
    one as-is --old-covers
    one as-is
    one none --old-covers
    one as-is --old-covers
    one as-is
done
