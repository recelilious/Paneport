#!/bin/bash
# A trial, never merged: a simulated iPhone whose own list of switched-off services is there before its first boot.
# It finds where `launchctl disable` keeps that list, gives the whole list to a second new iPhone, measures it, and leaves
# it up with the app when a page shows in it.
# Usage: slim2.sh <app> <file for the identifier>
set -uo pipefail
app=$1
file=$2
work=$(mktemp -d)
limit=${LIMIT:-600}
# No call lasts longer than what is left of the limit, so that the step ends by itself.
bounded() {
    local seconds=$1 left=$((limit - SECONDS))
    shift
    [ "$left" -gt 0 ] || { echo "trial: the time is over."; exit 0; }
    [ "$seconds" -lt "$left" ] || seconds=$left
    perl -e 'alarm shift; exec @ARGV' "$seconds" "$@"
}
note() { printf 'trial: %4s s: %s\n' "$SECONDS" "$*"; }
# What a simulated iPhone runs are processes of the Mac, from the folder of its runtime or of its own data.
load() {
    note "$1: load$(sysctl -n vm.loadavg | tr -d '{}'), $(ps -axo comm= | grep -c -E 'RuntimeRoot|CoreSimulator/Devices') processes of it, $(
        ps -axo rss=,comm= | grep -E 'RuntimeRoot|CoreSimulator/Devices' | awk '{ s += $1 } END { printf "%d MB", s / 1024 }'), $(vm_stat |
        awk '/Pages free/ { f = $3 } /occupied by compressor/ { c = $5 } END { printf "%d MB free, %d MB compressed", f / 64, c / 64 }')"
}
# What is still up when the script ends goes away, also when its time is over.
ours=
away() {
    [ -n "$ours" ] || return 0
    perl -e 'alarm shift; exec @ARGV' 40 xcrun simctl shutdown "$ours" > /dev/null 2>&1
    perl -e 'alarm shift; exec @ARGV' 10 pkill -9 -f "CoreSimulator/Devices/$ours"
    perl -e 'alarm shift; exec @ARGV' 40 xcrun simctl delete "$ours" > /dev/null 2>&1
    ours=
}
trap away EXIT
bounded 20 dotnet build-server shutdown > /dev/null 2>&1
bounded 10 sudo -n mdutil -a -i off > /dev/null 2>&1

# The same iPhone as in take-native-pictures.sh.
sdk=$(bounded 60 xcrun --sdk iphonesimulator --show-sdk-version)
bounded 60 xcrun simctl list -j runtimes > "$work/runtimes.json"
IFS='|' read -r runtime type root <<< "$(jq -r --arg sdk "$sdk" '
    def number: split(".") | map(tonumber);
    [.runtimes[] | select(.platform == "iOS" and .isAvailable) | select((.version | number) <= ($sdk | number))]
    | max_by(.version | number)
    | [.identifier, (.supportedDeviceTypes[] | select(.name == "iPhone 18 Pro") | .identifier), .runtimeRoot] | join("|")' \
    "$work/runtimes.json")"
note "runtime $runtime"

# What no page of the app needs: services of accounts, clouds, assistants, health, photos, search and shops.
off='siri|assistant|intelligence|modelmanager|modelcatalog|mlhostd|mlruntimed|mobileasset|assetsubscription|health|\.apsd|photo'
off="$off|\.assetsd|mediaanalysis|mstreamd|medialibraryd|itunes|musicd|shazam|spotlight|\.searchd|hybridsearch|searchtool|fileindexer"
off="$off|suggest|knowledge|parsec|proactive|relatived|recentsd|weather|news|stocks|tipsd|appstore|\.ams|promoted|adprivacy|adattribution"
off="$off|merchant|financ|finhealth|\.passd|\.homed|homeevents|imagent|imautomatic|imtransfer|messagesescrow|facetimemessage"
off="$off|calaccess|remind|maild|mailagent|exchangesync|contacts\.poster|avatarsd|stickersd|navd|geod|geoanalytics|destinationd|geocorrection"
off="$off|mapssync|Maps\.push|routined|\.cloudd|cloudphoto|CloudSettings|icloud|\.bird|syncdefaults|protectedcloud|cloudkeychain|SecureBackup"
off="$off|securityuploadd|ckdiscretionary|cksharing|biome|replicator|rtcreporting|feedback|diagnosticextensions|ScreenTime|UsageTracking"
off="$off|family|Family|asktod|gamed|gamesaved|nano|companion|carkit|CarPlay|voicebank|speech|handwriting|translation|textunderstanding"
off="$off|textcomposer|triald|jetpack|bookdata|sociallayer|StatusKit|peopled|rapportd|findmy|transparency|dataaccess|remotemanagement"
off="$off|RemoteManagement|mdmd|mdmuserd|teslad|activityaward|activitysharing|fitcore|fitness|sleepd|sosd|safetycheck|sensorkit|tvremote"
off="$off|videosubscriptions|\.wcd|generativeexp|GenerativeFunc|imageplayground|safarifetcher|SafariBookmarks|passwordbreach|webpushd|progressd"
off="$off|followup|keychainsharing|storagedatad|revisiond|businessservices|coreidv|idcredd|toolkitd|callintelligence|textcontextd|synapse"
ls "$root/System/Library/LaunchDaemons" "$root/System/Library/LaunchAgents" 2> /dev/null | grep '\.plist$' |
    sed 's/\.plist$//' | sort -u > "$work/all.txt"
grep -E "$off" "$work/all.txt" > "$work/off.txt"
note "$(wc -l < "$work/off.txt" | tr -d ' ') of $(wc -l < "$work/all.txt" | tr -d ' ') services go: $(tr '\n' ' ' < "$work/off.txt")"

a=$(bounded 120 xcrun simctl create "Paneport trial" "$type" "$runtime")
ours=$a
begun=$SECONDS
bounded 300 xcrun simctl bootstatus "$a" -b > /dev/null
load "the usual one is up (status $?) after $((SECONDS - begun)) s"
home="$HOME/Library/Developer/CoreSimulator/Devices/$a"
touch "$work/marker"
sleep 1
bounded 120 xcrun simctl spawn "$a" launchctl disable system/com.apple.healthd
note "launchctl disable gave status $?"
for _ in 1 2 3 4; do
    sleep 2
    find "$home" -newer "$work/marker" -type f -size -2000k -print0 2> /dev/null |
        xargs -0 grep -l 'com.apple.healthd' 2> /dev/null | sed "s|^$home/||" > "$work/places.txt"
    ! grep -q -i 'launchd.*plist$' "$work/places.txt" || break
done
note "it stands in: $(tr '\n' ' ' < "$work/places.txt" | cut -c1-1500)"
place=$(grep -i 'launchd' "$work/places.txt" | grep -i 'plist$' | head -n 1)
[ -n "$place" ] || place=$(grep -i 'disabled' "$work/places.txt" | head -n 1)
if [ -n "$place" ]; then
    ls -l "$home/$place" | awk '{ print "trial: file: " $1, $5 }'
    plutil -convert xml1 -o "$work/place.xml" "$home/$place" && head -40 "$work/place.xml" | sed 's/^/trial: file: /'
fi
load "the usual one, later"
b=
if [ ! -s "$work/place.xml" ]; then
    # The slow way: iOS's own launchctl gets the whole list, in one shell if the simulated iPhone has one.
    bounded 30 xcrun simctl spawn "$a" /bin/sh -c 'echo "trial: a shell runs in it"'
    note "no place was found, so launchctl gets every name (shell: status $?)."
    # shellcheck disable=SC2016
    bounded 200 xcrun simctl spawn "$a" /bin/sh -c 'for name in "$@"; do launchctl disable "system/$name"; done' names \
        $(< "$work/off.txt")
    note "the names are given (status $?): $(bounded 60 xcrun simctl spawn "$a" launchctl print-disabled system 2> /dev/null |
        grep -c -E 'true|disabled') are off."
    bounded 60 xcrun simctl shutdown "$a"
    b=$a
else
    away
fi

# The whole list at the place of the one entry, in the form that launchd wrote.
[ -n "$b" ] || awk -v list="$work/off.txt" '
    /<key>com\.apple\.healthd<\/key>/ {
        getline value
        while ((getline label < list) > 0) print "<key>" label "</key>" value
        next
    }
    { print }' "$work/place.xml" > "$work/off.plist"
load "the usual one is gone"
if [ -z "$b" ]; then
    plutil -lint "$work/off.plist" | sed "s|$work|work|"
    b=$(bounded 120 xcrun simctl create "Paneport trial, fewer services" "$type" "$runtime")
    ours=$b
    home="$HOME/Library/Developer/CoreSimulator/Devices/$b"
    mkdir -p "$(dirname "$home/$place")"
    cp "$work/off.plist" "$home/$place"
fi
begun=$SECONDS
bounded 300 xcrun simctl bootstatus "$b" -b > /dev/null
status=$?
load "the one with fewer services is up (status $status) after $((SECONDS - begun)) s"
[ "$status" -eq 0 ] || exit 0
find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print | while IFS= read -r item; do
    bounded 60 codesign --force --sign - --timestamp=none "$item" 2> /dev/null
done
bounded 60 codesign --force --sign - --timestamp=none "$app" 2> /dev/null
begun=$SECONDS
bounded 300 xcrun simctl install "$b" "$app"
status=$?
load "it has the app (status $status) after $((SECONDS - begun)) s more"
[ "$status" -eq 0 ] || exit 0
note "what runs in it: $(bounded 60 xcrun simctl spawn "$b" launchctl list 2> /dev/null |
    awk 'NR > 1 && $1 != "-" { print $3 }' | sort > "$work/runs.txt"; tr '\n' ' ' < "$work/runs.txt")"
note "of those that are off, these run: $(grep -x -F -f "$work/off.txt" "$work/runs.txt" | tr '\n' ' ')"

# A page has to show in it, or the pictures are taken the usual way.
bundle=$(plutil -extract CFBundleIdentifier raw -o - "$app/Info.plist")
begun=$SECONDS
bounded 100 xcrun simctl launch "$b" "$bundle" --native-page shelf -AppleLanguages '(zh-Hans)' -AppleLocale zh_Hans_CN > /dev/null
signal="$(bounded 60 xcrun simctl get_app_container "$b" "$bundle" data)/Library/Caches/Paneport/native-page.txt"
shows=
for _ in $(seq 1 60); do
    if grep -q '^ready ' "$signal" 2> /dev/null; then
        shows=yes
        break
    fi
    sleep 1
done
load "the first page: ${shows:-no} after $((SECONDS - begun)) s"
if [ -n "$shows" ]; then
    printf '%s\n' "$b" > "$file"
    ours=
    # The next simulated iPhones of this job get the list too.
    if [ -s "$work/off.plist" ]; then
        printf '%s\n' "$place" > "$PANEPORT_OFF_LIST.place"
        cp "$work/off.plist" "$PANEPORT_OFF_LIST"
    fi
else
    cat "$signal" 2> /dev/null
fi
