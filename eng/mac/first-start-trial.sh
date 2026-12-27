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
    local name="$1 ${2:-}" settings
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
    # The whole course of each kind twice.
    if [ "$(grep -o " ${name// /_} " <<< "$shown" | wc -l)" -lt 2 ]; then
        shown="$shown ${name// /_}  "
        grep "    " "$lines" | sed 's/^/first-start:/'
    fi
}

echo "first-start: warming up"
one as-is
for round in 1 2 3 4; do
    echo "first-start: round $round"
    one as-is "--early --old-covers"
    one as-is "--early"
done
one as-is
