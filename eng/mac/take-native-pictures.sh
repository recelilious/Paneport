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
#               eng/mac/walk-pages.sh --keep-device leaves; without it the script makes one of its own.
#               The script takes over <file>.stopped, the list of the services that are stopped in it,
#               ends them at the end and removes that file
#   --budget    how long one attempt may take, 2000 seconds by default
#   --pages     only the pictures of these pages, by their names with commas or spaces between them
#
# A launch with --native-page <page>,<page> shows those pages over invented titles, one after the other. When
# one is on the screen, the app writes it to Library/Caches/Paneport/native-page.txt, or what failed
# (tests/device/NativePages). The script takes the picture and removes that file, and the app shows
# the next page. The pages "walk", "first-start-walk", "play-walk", "files-walk", "presets-walk",
# "without-steam-walk", "receive-walk" and "game-walk-landscape" work the pages first, as a player
# would, and fail when a step shows something else than it should. A page that reports an error fails the script,
# and so does an app that ends early or takes more memory than any page needs. A page that does not
# come while nothing says why gets a second try. The simulated iPhone is deleted at the end, also
# the one that it was given. It never downloads a runtime. Bash 3.2 (C-0010 section 1).
#
# The status is 0 when every picture is there, 1 when a page failed, and 75 when the simulator or the Mac
# stopped answering, which says nothing of a page. On GitHub's runner a second attempt follows that one.

set -euo pipefail

say() {
    printf 'native-pictures: %s\n' "$*"
}

# What these two say also comes through from a call whose output is thrown away.
exec 3>&2
shout() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        printf '::%s title=Pictures of the native pages::%s\n' "$1" "$2" >&3
    fi
    printf 'native-pictures: %s\n' "$2" >&3
}

# The folder that both attempts share, with the names of the pictures that are taken and of those that failed.
state=${PANEPORT_PICTURES_STATE:-}
fail() {
    shout error "$*"
    [ -z "$state" ] || echo 1 > "$state/verdict"
    exit 1
}

# gone <what happened>: the simulator or the Mac is at fault, and no page.
gone() {
    shout warning "$*"
    exit 75
}

# The pages by name.
shelf_pages="shelf scrolled covers covers-end empty search nothing-found shelf-connecting waiting-shelf-sign-in"
title_pages="title title-get title-busy title-added title-question title-question-own title-export title-menu"
title_pages="$title_pages title-developer title-advanced title-presets title-check add add-program"
title_pages="$title_pages title-without-steam title-without-steam-question title-without-steam-on"
title_pages="$title_pages title-protected title-older-download title-older-download-menu"
title_pages="$title_pages title-signed-out title-out-of-reach title-connecting"
title_pages="$title_pages waiting-title-connecting waiting-title-out-of-reach waiting-title-sign-in"
receive_pages="add-unfinished receive receive-unfinished receive-connected receive-files receive-leave"
receive_pages="$receive_pages receive-changed receive-no-room receive-no-wifi unzip unzip-working unzip-no-room"
downloads_pages="downloads downloads-end downloads-question downloads-empty"
downloads_pages="$downloads_pages waiting-downloads-connecting waiting-downloads-out-of-reach"
downloads_pages="$downloads_pages waiting-downloads-sign-in waiting-downloads-wifi"
settings_pages="settings settings-end settings-question defaults defaults-end defaults-menu licenses license developer"
settings_pages="$settings_pages diagnostics heat heat-custom"
start_pages="first-start first-start-helpers first-start-ready sign-in sign-in-approval sign-in-code sign-in-qr"
start_pages="$start_pages sign-in-download input-check help"
play_pages="prepare prepare-waits prepare-alone prepare-failed game-end game-closed last-run last-run-covers"
play_pages="$play_pages game-end-without-steam game-end-browser-engine"
file_pages="files folder folder-select folder-paste folder-menu folder-question folder-empty folder-conflict"
file_pages="$file_pages folder-busy"
preset_pages="presets presets-menu presets-code presets-import presets-defaults"
upright_pages="$shelf_pages $title_pages $receive_pages $downloads_pages $settings_pages $start_pages $play_pages"
upright_pages="$upright_pages $file_pages $preset_pages"
# On a phone that lies on its side. The simulator's picture then lies on its side too.
landscape_pages="shelf-landscape empty-landscape title-landscape downloads-landscape settings-landscape"
landscape_pages="$landscape_pages first-start-landscape sign-in-landscape prepare-landscape game-end-landscape"
landscape_pages="$landscape_pages defaults-landscape heat-landscape folder-landscape receive-unfinished-landscape"
# A game turns the phone, so its pages come last.
game_pages="game-landscape game-starting-landscape game-hot-landscape game-menu-landscape game-menu-bright-landscape"
game_pages="$game_pages game-menu-controller-landscape game-menu-developer-landscape game-question-landscape"
game_pages="$game_pages game-menu-keyboard-landscape game-menu-presets-landscape game-menu-pasted-landscape"
game_pages="$game_pages game-bright-landscape game-held-landscape game-keys-landscape"
game_pages="$game_pages game-adjust-landscape game-adjust-one-landscape game-adjust-crowd-landscape"
game_pages="$game_pages game-adjust-stick-landscape game-adjust-add-landscape game-try-landscape"
game_pages="$game_pages game-beside-landscape game-adjust-picture-landscape game-adjust-mouse-landscape"
game_pages="$game_pages game-adjust-keys-landscape game-adjust-sends-landscape game-adjust-macro-landscape"
game_pages="$game_pages game-adjust-record-landscape game-keyboard-landscape"
game_pages="$game_pages game-keyboard-more-landscape game-keyboard-top-landscape game-point-landscape"
game_pages="$game_pages game-check-landscape game-old-landscape"
game_pages="$game_pages game-adjust-button-landscape game-adjust-shape-landscape game-tall-landscape"
landscape_pages="$landscape_pages $game_pages"
walks="walk first-start-walk play-walk files-walk presets-walk without-steam-walk receive-walk game-walk-landscape"

usage="usage: eng/mac/take-native-pictures.sh [--device <file>] [--budget <seconds>] [--pages <names>] <app> <folder>"
budget=2000
device_file=
pages=
arguments=("$@")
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
            pages=${2// /,}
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
for page in ${pages//,/ }; do
    case " $upright_pages $landscape_pages $walks " in
        *" $page "*) ;;
        *) fail "there is no page called $page." ;;
    esac
done
app=$1
pictures=$2
[ -f "$app/Info.plist" ] || fail "$app is not an app bundle."

# --- The two attempts -----------------------------------------------------------------------------

# A simulated iPhone takes all of GitHub's Mac, which has three cores and 7 GB. In about one job of four it stops
# answering, or the whole Mac does, and then even the start of a process can take minutes (walk-pages.sh names
# such jobs). So there the rest of this script is a child, and the shell keeps its time with nothing but its own
# commands. When the child ends without a verdict on the pages, the simulator is ended, and a second child takes
# the pictures that are missing, in a new simulated iPhone. On any other Mac there is one attempt, because the end
# of the simulator would take the other simulated iPhones with it.
#
# An attempt ends 100 s after its budget at the latest, and the end of the simulator takes 100 s at most. The
# step's timeout-minutes in .github/workflows/ci.yml must stay 8 minutes above 2 * (budget + 100 + 100) s,
# because the log of a step that the runner has to end is lost.
margin=100
child=

# limited <seconds> <command...>: ends the command, and all that it started, when its time is over (status 124).
limited() {
    local end=$((SECONDS + $1)) status=0
    shift
    "$@" 9>&- &
    child=$!
    while kill -0 "$child" 2> /dev/null; do
        if [ "$SECONDS" -ge "$end" ]; then
            kill -9 -- "-$child" 2> /dev/null || true
            child=
            return 124
        fi
        read -r -t 1 -u 9 || true
    done
    wait "$child" || status=$?
    # A call that hangs outlives the attempt that gave it up.
    kill -9 -- "-$child" 2> /dev/null || true
    child=
    return "$status"
}

# end_the_stopped: ends the services that quiet-simulator.sh stopped and that outlived the simulated iPhone. A
# stopped process does not end by itself, and it would keep its memory. Not before the shutdown (quiet-simulator.sh).
end_the_stopped() {
    local pid
    [ -s "$state/stopped.txt" ] || return 0
    while IFS= read -r pid; do
        kill -KILL "$pid" 2> /dev/null || true
    done < "$state/stopped.txt"
    rm -f "$state/stopped.txt"
}

# end_the_orphans: ends the services of iOS that outlive their simulated iPhone, which would keep the Mac busy and
# its memory full. Their programs lie in the runtime and not in the folder of the simulated iPhone. The services of
# every other one on this Mac go too, so only GitHub's runner gets this.
end_the_orphans() {
    local pid program count=0
    limited 20 ps -axo pid=,comm= > "$state/processes.txt" 2> /dev/null || true
    while read -r pid program; do
        case "$program" in
            */RuntimeRoot/*) kill -KILL "$pid" 2> /dev/null && count=$((count + 1)) ;;
        esac
    done < "$state/processes.txt"
    say "$count services of iOS had outlived the simulated iPhone and are ended."
}

supervise() {
    local attempt status
    state=$(mktemp -d)
    mkfifo "$state/pause"
    exec 9<> "$state/pause"
    trap '[ -z "$child" ] || kill -TERM -- "-$child" 2> /dev/null || true; rm -rf "$state"' EXIT
    export PANEPORT_PICTURES_STATE=$state PANEPORT_PICTURES_ATTEMPT
    # A process group for each child, so that nothing of it is left.
    set -m
    for attempt in 1 2; do
        PANEPORT_PICTURES_ATTEMPT=$attempt
        status=0
        limited "$((budget + margin))" "$BASH" "$0" "${arguments[@]}" || status=$?
        # The verdict counts, also when the end of the simulated iPhone took too long.
        if [ -s "$state/verdict" ]; then
            read -r status < "$state/verdict"
            exit "$status"
        fi
        say "attempt $attempt of 2 ended with status $status and without a verdict on the pages."
        # After the second attempt too: what is left of a simulator keeps the Mac busy in the job's last steps.
        status=0
        limited 75 pkill -9 -f 'com\.apple\.CoreSimulator\.CoreSimulatorService|CoreSimulator/Devices/' || status=$?
        say "the end of the simulator gave status $status."
        end_the_stopped
        end_the_orphans
        # launchd has to see that its service is gone.
        [ "$attempt" -eq 2 ] || read -r -t 5 -u 9 || true
    done
    if [ -s "$state/failed" ]; then
        shout error "these pictures failed, and both attempts ended early: $(tr '\n' ' ' < "$state/failed")"
        exit 1
    fi
    if [ -s "$state/missing-1" ] && cmp -s "$state/missing-1" "$state/missing-2"; then
        shout error "$(< "$state/missing-1") did not come in either attempt, so its page may be at fault."
        exit 1
    fi
    shout error "both attempts ended without a verdict on the pages. The lines above say where."
    exit 75
}

attempt=${PANEPORT_PICTURES_ATTEMPT:-1}
if [ -z "$state" ] && [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
    supervise
fi

# From here on the script is one attempt.
mkdir -p "$pictures"
pictures=$(cd "$pictures" && pwd)
work=$(mktemp -d)
supervised=$state
state=${state:-$work}
device=

# The simulated iPhone that the first attempt was given is no more, and the app in it was signed.
if [ -n "$device_file" ]; then
    : > "$state/signed"
    [ "$attempt" -eq 1 ] || device_file=
fi

# bounded <seconds> <command...>: macOS has no timeout, and an alarm survives exec.
bounded() {
    perl -e 'alarm shift; exec @ARGV' "$@" 3>&-
}

# An app in a loop that never ends can take all the memory of the Mac, and then no limit ends the job.
# guard-app.sh ends an app that takes this much.
most_megabytes=1500
here=$(cd "$(dirname "$0")" && pwd)
guard=
quieter=

clean_up() {
    [ -z "$guard" ] || kill "$guard" 2> /dev/null || true
    [ -z "$quieter" ] || kill "$quieter" 2> /dev/null || true
    # A simulator that stopped answering does not answer here either, and the end of it is not this child's.
    if [ -n "$device" ] && { [ -z "$supervised" ] || [ -s "$state/verdict" ]; }; then
        bounded 40 xcrun simctl shutdown "$device" > /dev/null 2>&1 || true
        # What a shutdown that did not answer left behind.
        bounded 10 pkill -9 -f "CoreSimulator/Devices/$device" || true
        end_the_stopped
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
    [ "$SECONDS" -lt "$budget" ] || gone "the $budget s of this attempt are spent."
    [ "$seconds" -lt "$((budget - SECONDS))" ] || seconds=$((budget - SECONDS))
    bounded "$seconds" "$@"
}

bundle=$(capped 60 plutil -extract CFBundleIdentifier raw -o - "$app/Info.plist")
executable=$(capped 60 plutil -extract CFBundleExecutable raw -o - "$app/Info.plist")

# --- The simulated iPhone -----------------------------------------------------------------------

# quiet: stops the services of iOS that no page needs, which take all of a small Mac, for as long as this script
# runs (quiet-simulator.sh).
quiet() {
    [ -z "$quieter" ] || return 0
    "$here/quiet-simulator.sh" "$device" "$state/stopped.txt" &
    quieter=$!
}

# Makes a simulated iPhone, boots it and gives it the app, as eng/mac/walk-pages.sh does; why each
# step is there stands in that script.
make_device() {
    local sdk choice runtime type version name item
    if [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
        capped 20 dotnet build-server shutdown > /dev/null 2>&1 || true
        capped 10 sudo -n mdutil -a -i off > /dev/null 2>&1 || true
    fi
    if [ ! -f "$state/signed" ]; then
        find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print > "$work/signed.txt"
        while IFS= read -r item; do
            capped 60 codesign --force --sign - --timestamp=none "$item" 2> /dev/null
        done < "$work/signed.txt"
        capped 60 codesign --force --sign - --timestamp=none "$app" 2> /dev/null
        : > "$state/signed"
    fi
    sdk=$(capped 60 xcrun --sdk iphonesimulator --show-sdk-version)
    capped 60 xcrun simctl list -j runtimes > "$work/runtimes.json"
    choice=$(jq -r --arg sdk "$sdk" '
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
        | [.runtime, .type, .version, .name] | join("|")' "$work/runtimes.json")
    [ -n "$choice" ] || fail "the selected Xcode has no iOS simulator runtime with an iPhone that Paneport supports."
    IFS='|' read -r runtime type version name <<< "$choice"
    say "a simulated $name with iOS $version; the SDK is $sdk."
    device=$(capped 120 xcrun simctl create "Paneport native pages" "$type" "$runtime") ||
        gone "no simulated iPhone could be made."
    capped 600 xcrun simctl bootstatus "$device" -b > /dev/null || gone "the simulated iPhone did not start."
    say "the simulator is up after $SECONDS s."
    quiet
    capped 300 xcrun simctl install "$device" "$app" || gone "the app could not be installed."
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
    # The services that the walk left stopped are this script's to end now.
    if [ -f "$device_file.stopped" ]; then
        cat "$device_file.stopped" >> "$state/stopped.txt"
        rm -f "$device_file.stopped"
    fi
else
    make_device
fi
quiet
capped 60 xcrun simctl status_bar "$device" override --time 9:41 --batteryState charged --batteryLevel 100 \
    --cellularBars 4 --wifiBars 3 || say "the status bar keeps the simulator's own values."

# A new iPhone explains typing by sliding in the place of its first keyboard.
capped 60 xcrun simctl spawn "$device" defaults write com.apple.Preferences \
    DidShowContinuousPathIntroduction -bool true || true
capped 60 xcrun simctl spawn "$device" defaults write com.apple.keyboard.ContinuousPath \
    KeyboardContinuousPathEnabled -bool false || true

# --- A page ---------------------------------------------------------------------------------------

signal=
find_signal() {
    local container
    container=$(capped 60 xcrun simctl get_app_container "$device" "$bundle" data 2> /dev/null) || container=
    signal=
    [ -z "$container" ] || signal="$container/Library/Caches/Paneport/native-page.txt"
}

# wait_for <line> <seconds>: the app's line that begins so. A failed line, or an app that the guard ended, ends
# the wait at once.
wait_for() {
    local end=$((SECONDS + $2))
    [ "$end" -le "$budget" ] || end=$budget
    while [ "$SECONDS" -lt "$end" ]; do
        [ ! -f "$work/ran-away" ] || return 1
        [ -n "$signal" ] || find_signal
        if [ -n "$signal" ] && [ -f "$signal" ]; then
            ! grep -q '^failed ' "$signal" || return 1
            ! grep -q "^$1" "$signal" || return 0
        fi
        # Two hundred pages wait here, one after the other, so a whole second each would cost minutes.
        sleep 0.2
    done
    return 1
}

# The size of the texts that the app gets, or empty for the phone's own. It goes to the app alone: when the phone's own
# size changes, iOS draws its screens anew, and in a quiet simulator no app started after that (run 51986667551).
text_size=

# launch <light|dark> <zh|en> <pages> <seconds>: starts the app afresh with these pages, commas between them.
launch() {
    local language=en locale=en_US
    if [ "$2" = zh ]; then
        language=zh-Hans
        locale=zh_Hans_CN
    fi
    capped 60 xcrun simctl ui "$device" appearance "$1" || true
    capped 60 xcrun simctl terminate "$device" "$bundle" > /dev/null 2>&1 || true
    # The last launch's line must not count.
    find_signal
    [ -z "$signal" ] || rm -f "$signal"
    : > "$work/app.txt"
    : > "$work/errors.txt"
    : > "$work/launched"
    set -- "$4" --native-page "$3" -AppleLanguages "($language)" -AppleLocale "$locale"
    [ -z "$text_size" ] || set -- "$@" -UIPreferredContentSizeCategoryName "$text_size"
    capped "$1" xcrun simctl launch --stdout="$work/app.txt" --stderr="$work/errors.txt" "$device" "$bundle" \
        "${@:2}" > /dev/null
}

# shown <page> <light|dark> <zh|en> <seconds>: waits until the app says that the page is on the screen in
# that look and that language.
shown() {
    local language=en
    [ "$3" = en ] || language=zh-Hans
    wait_for "ready $1 $language $2 " "$4"
}

# crashed <file>: whether the app left a crash report since that file was made. It shows only the report's
# exception, termination and frames, because the rest names the machine.
crashed() {
    local report
    # The system writes a report a moment after the crash.
    sleep 3
    report=$(find "$HOME/Library/Logs/DiagnosticReports" -name "$executable-*.ips" -newer "$1" 2> /dev/null |
        tail -n 1) || report=
    [ -n "$report" ] || return 1
    say "the crash report:"
    tail -n +2 "$report" | jq -r '
        .usedImages as $images
        | "exception: \(.exception // {} | [.type, .signal, .subtype] | map(select(. != null)) | join(" "))",
          "termination: \(.termination // {} | [.namespace, .code, .indicator] | map(select(. != null) | tostring) | join(" "))",
          (.threads[.faultingThread // 0].frames // [] | .[0:20][] |
              "  \($images[.imageIndex].name // "?") \(.symbol // "+\(.imageOffset)")")' || true
}

# explain: what the app left behind when a page did not open, and whether that puts the page at fault.
at_fault=
explain() {
    at_fault=simulator
    # The app gives up on a script that does not come for two minutes. Then the Mac was stuck, and no page.
    if [ -n "$signal" ] && grep '^failed ' "$signal" 2> /dev/null | grep -q -v 'The script did not come\.'; then
        at_fault=page
    fi
    {
        tail -n 40 "$work/app.txt"
        tail -n 40 "$work/errors.txt"
        if [ -n "$signal" ] && [ -f "$signal" ]; then
            cat "$signal"
        fi
    } | sed "s|$HOME|~|g"
    if [ -f "$work/ran-away" ]; then
        rm -f "$work/ran-away"
        at_fault=page
    elif crashed "$work/launched"; then
        at_fault=page
    else
        say "there is no crash report. The load of the machine: $(capped 10 sysctl -n vm.loadavg 2> /dev/null || true)"
        # iOS has not started an app that does not run, so what its home screen does says more.
        "$here/guard-app.sh" --show "$executable" || "$here/guard-app.sh" --show SpringBoard || true
    fi
}

# What an attempt before this one left: the pictures that it took, and those of pages that failed.
taken=
failed=
[ ! -f "$state/taken" ] || taken=$(< "$state/taken")
[ ! -f "$state/failed" ] || failed=$(< "$state/failed")

# listed <name> <names, one a line>
listed() {
    case $'\n'"$2"$'\n' in
        *$'\n'"$1"$'\n'*) return 0 ;;
    esac
    return 1
}

# picture <page> <light|dark> <zh|en> <suffix>: takes the picture of the page that the app shows next.
picture() {
    local file="$1-$2-$3$4" seconds=60
    case " $walks " in
        *" $1 "*) seconds=420 ;;
    esac
    shown "$1" "$2" "$3" "$seconds" || return 1
    # The app has given the page a second and a half to come to rest before it said so (NativePageShow).
    sleep 0.2
    capped 60 xcrun simctl io "$device" screenshot --type=png "$pictures/$file.png" > /dev/null 2>&1 ||
        gone "$file is on the screen, and the simulator gives no picture of it."
    echo "$file" >> "$state/taken"
    say "$file: $(grep '^ready ' "$signal" | tail -n 1)"
    rm -f "$signal"
}

# pictures <light|dark> <zh|en> <suffix> <page...>: the pictures of these pages, in one launch. A page that
# reports an error, or before which the app ended, has failed for good (C-0011 section 4), and the others follow
# in a new launch. One that does not come while nothing says why gets a second try, in a launch that begins with
# it, and then the simulator is at fault. A page that --pages leaves out has no picture.
pictures() {
    local look=$1 language=$2 suffix=$3 page tried=
    shift 3
    for page in "$@"; do
        shift
        if listed "$page-$look-$language$suffix" "$taken" || listed "$page-$look-$language$suffix" "$failed"; then
            continue
        fi
        case ",${pages:-$page}," in
            *",$page,"*) set -- "$@" "$page" ;;
        esac
    done
    while [ $# -gt 0 ]; do
        if launch "$look" "$language" "$(IFS=, && printf '%s' "$*")" 120; then
            while [ $# -gt 0 ] && picture "$1" "$look" "$language" "$suffix"; do
                shift
            done
        fi
        [ $# -gt 0 ] || return 0
        say "$1-$look-$language$suffix did not come; what the app left:"
        explain
        if [ "$at_fault" != page ]; then
            if [ "$tried" != "$1" ]; then
                tried=$1
                continue
            fi
            echo "$1-$look-$language$suffix" > "$state/missing-$attempt"
            gone "$1-$look-$language$suffix did not come twice, and nothing says why."
        fi
        echo "$1-$look-$language$suffix" >> "$state/failed"
        failed=$(< "$state/failed")
        # shellcheck disable=SC2086 # One line for all of them.
        [ "$(wc -l < "$state/failed")" -lt 3 ] || fail "three pictures failed, so the others are not tried:" $failed
        shift
    done
}

# --- The pictures ---------------------------------------------------------------------------------

: > "$work/begun"
"$here/guard-app.sh" "$executable" "$most_megabytes" "$work/ran-away" &
guard=$!
# A simulator is slow right after its first boot, so the first launch gets more time and no picture.
if ! { launch light zh shelf 180 && shown shelf light zh 180; }; then
    say "the first launch did not show its page; what the app left:"
    explain
    [ "$at_fault" = page ] || gone "the first launch did not show its page, and nothing says why."
    fail "the app cannot show its first page."
fi
say "the first page is there after $SECONDS s."

# shellcheck disable=SC2086 # The names are words.
pictures light zh '' $upright_pages $landscape_pages
# shellcheck disable=SC2086
pictures dark en '' $upright_pages game-hot-landscape game-menu-landscape game-menu-controller-landscape \
    game-menu-developer-landscape game-keys-landscape game-adjust-landscape game-adjust-one-landscape \
    game-adjust-stick-landscape game-adjust-sends-landscape game-adjust-macro-landscape game-keyboard-landscape \
    game-menu-presets-landscape game-menu-pasted-landscape
# The picture of a walk is the page to which it comes back.
# shellcheck disable=SC2086
pictures light zh '' $walks
text_size=UICTContentSizeCategoryAccessibilityL
pictures light zh -large-text shelf empty covers title title-without-steam-on title-older-download \
    title-out-of-reach waiting-title-sign-in add-program add-unfinished receive-unfinished receive-files \
    receive-changed unzip downloads waiting-downloads-sign-in settings defaults \
    heat-custom first-start sign-in sign-in-download \
    input-check prepare game-end last-run files folder folder-busy game-menu-landscape game-hot-landscape \
    game-adjust-landscape game-adjust-one-landscape game-menu-presets-landscape game-menu-pasted-landscape

printf '%-32s %-12s %s\n' name pixels bytes
for file in "$pictures"/*.png; do
    [ -f "$file" ] || continue
    pixels=$(capped 60 sips -g pixelWidth -g pixelHeight "$file" |
        awk '/pixelWidth/ { w = $2 } /pixelHeight/ { h = $2 } END { print w "x" h }')
    printf '%-32s %-12s %s\n' "$(basename "$file")" "$pixels" "$(stat -f %z "$file")"
done

# shellcheck disable=SC2086 # One line for all of them.
[ -z "$failed" ] || fail "these pictures failed:" $failed
# The app may also have ended after the last page of a launch, where no page came after it to tell. The end of the
# simulator may have ended the app of an attempt before this one, so only reports since this one began count.
! crashed "$work/begun" || fail "every picture is there, but the app ended early after one of them."
say "every picture is there after $SECONDS s."
echo 0 > "$state/verdict"
