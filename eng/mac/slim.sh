#!/bin/bash
# A trial, never merged: a simulated iPhone without the services of iOS that no page needs. It says what simctl can do, finds
# where a simulated iPhone keeps the services that are off, starts one without them, measures it and leaves it up.
# Usage: slim.sh <app> <file for the identifier>
set -uo pipefail
app=$1
file=$2
work=$(mktemp -d)
# No call lasts longer than what is left of 13 minutes, so that the step ends by itself.
bounded() {
    local seconds=$1 left=$((780 - SECONDS))
    shift
    [ "$left" -gt 0 ] || { echo "trial: the time is over."; exit 0; }
    [ "$seconds" -lt "$left" ] || seconds=$left
    perl -e 'alarm shift; exec @ARGV' "$seconds" "$@"
}
note() { printf 'trial: %4s s: %s\n' "$SECONDS" "$*"; }
load() {
    note "$1: load$(sysctl -n vm.loadavg | tr -d '{}'), $(ps -A -o pid= | wc -l | tr -d ' ') processes, $(vm_stat |
        awk '/Pages free/ { f = $3 } /occupied by compressor/ { c = $5 } END { printf "%d MB free, %d MB compressed", f / 64, c / 64 }')"
}
bounded 20 dotnet build-server shutdown > /dev/null 2>&1
bounded 10 sudo -n mdutil -a -i off > /dev/null 2>&1
load "before the simulator"
bounded 60 xcrun simctl help boot > "$work/help.txt" 2>&1
sed 's/^/trial: help: /' "$work/help.txt"
bounded 60 xcrun simctl list -j runtimes > "$work/runtimes.json"
IFS='|' read -r runtime type root <<< "$(jq -r '
    [.runtimes[] | select(.platform == "iOS" and .isAvailable)] | max_by(.version | split(".") | map(tonumber))
    | [.identifier, (.supportedDeviceTypes[] | select(.name == "iPhone 18 Pro") | .identifier), .runtimeRoot]
    | join("|")' "$work/runtimes.json")"
note "runtime $runtime, type $type, root ${root:+found}"
ls "$root/System/Library/LaunchDaemons" "$root/System/Library/LaunchAgents" 2> /dev/null | grep '\.plist$' |
    sed 's/\.plist$//' | sort -u > "$work/all.txt"
note "$(wc -l < "$work/all.txt" | tr -d ' ') services: $(tr '\n' ' ' < "$work/all.txt")"

off='siri|assistant|intelligence|modelmanager|modelcatalog|mobileasset|duetexpert|health|\.apsd|photo|\.assetsd|mediaanalysis'
off="$off|spotlight|\.searchd|searchparty|suggest|knowledge|parsec|proactive|weather|news|stocks|tipsd|itunes|appstore|\.ams"
off="$off|promoted|adid|adprivacy|financ|\.passd|\.homed|homeenergy|imagent|imdpersistence|calaccess|remind|maild|mail"
off="$off|navd|geod|geoanalytics|routine|\.cloud|\.bird|syncdefaults|biome|replicator|analytics|aggregat|rtcreporting|symptoms"
off="$off|feedback|diagnostic|ScreenTime|UsageTracking|family|askpermission|gamed|gamecenter|nano|companion|carkit|voice|speech"
off="$off|translation|textunderstanding|triald|moments|journal|watch|bookasset|podcast|sociallayer|statuskit|peopled|rapport"
off="$off|findmy|transparency|dataaccess|remotemanagement"
grep -E -i "$off" "$work/all.txt" > "$work/off.txt"
note "$(wc -l < "$work/off.txt" | tr -d ' ') of them go: $(tr '\n' ' ' < "$work/off.txt")"

way=file
! grep -q -i 'disabledJob' "$work/help.txt" || way=flag
note "the way: $way"

place=
if [ "$way" = file ]; then
    a=$(bounded 120 xcrun simctl create "Paneport trial" "$type" "$runtime")
    bounded 400 xcrun simctl bootstatus "$a" -b > /dev/null
    load "the usual one is up (status $?)"
    data="$HOME/Library/Developer/CoreSimulator/Devices/$a/data"
    touch "$work/marker"
    sleep 1
    bounded 90 xcrun simctl spawn "$a" launchctl disable system/com.apple.healthd
    note "launchctl disable gave status $?"
    bounded 60 xcrun simctl spawn "$a" launchctl print-disabled system 2>&1 | head -12 | sed 's/^/trial: disabled: /'
    find "$data" -newer "$work/marker" -type f -name '*.plist' -print0 2> /dev/null |
        xargs -0 grep -l 'com.apple.healthd' 2> /dev/null | sed "s|^$data/||" > "$work/places.txt"
    note "it stands in: $(tr '\n' ' ' < "$work/places.txt")"
    place=$(grep -i launchd "$work/places.txt" | head -n 1)
    [ -z "$place" ] || plutil -p "$data/$place" | head -8 | sed 's/^/trial: file: /'
    load "the usual one, later"
    note "the most processor time: $(ps -A -o time=,comm= | grep -v '^ *0:0[0-3]' | sort -r | head -45 |
        awk '{ n = split($0, p, "/"); print $1 " " p[n] }' | tr '\n' ';')"
    bounded 40 xcrun simctl shutdown "$a"
    pkill -9 -f "CoreSimulator/Devices/$a"
    bounded 40 xcrun simctl delete "$a"
    for _ in 1 2 3 4 5 6 7 8 9; do
        sysctl -n vm.loadavg | awk '{ exit !($2 > 8) }' || break
        sleep 10
    done
    load "the usual one is gone"
fi

b=$(bounded 120 xcrun simctl create "Paneport trial, fewer services" "$type" "$runtime")
begun=$SECONDS
if [ "$way" = flag ]; then
    flags=()
    while IFS= read -r label; do flags+=("--disabledJob=$label"); done < "$work/off.txt"
    bounded 300 xcrun simctl boot "$b" "${flags[@]}"
    note "simctl boot gave status $?"
elif [ -n "$place" ]; then
    target="$HOME/Library/Developer/CoreSimulator/Devices/$b/data/$place"
    mkdir -p "$(dirname "$target")"
    {
        printf '<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict>\n'
        sed 's|.*|<key>&</key><true/>|' "$work/off.txt"
        printf '</dict></plist>\n'
    } > "$target"
    plutil -lint "$target" | sed "s|$HOME|~|"
fi
bounded 300 xcrun simctl bootstatus "$b" -b > /dev/null
status=$?
load "the one with fewer services is up (status $status) after $((SECONDS - begun)) s"
[ "$status" -eq 0 ] || { pkill -9 -f "CoreSimulator/Devices/$b"; exit 0; }
begun=$SECONDS
bounded 300 xcrun simctl install "$b" "$app"
status=$?
load "it has the app (status $status) after $((SECONDS - begun)) s more"
[ "$status" -eq 0 ] || { pkill -9 -f "CoreSimulator/Devices/$b"; exit 0; }
for _ in 1 2 3; do sleep 10; load "a while later"; done
note "what runs in it: $(bounded 60 xcrun simctl spawn "$b" launchctl list 2> /dev/null | awk 'NR > 1 && $1 != "-" { print $3 }' | sort | tr '\n' ' ')"
printf '%s\n' "$b" > "$file"
