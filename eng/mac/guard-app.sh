#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Ends an app in the iOS simulator that takes more memory than any of its pages needs, and says what its main
# thread was at:
#
#   eng/mac/guard-app.sh <executable> <megabytes> <file>
#
# An app in a loop that never ends can take all the memory of the Mac. Then the whole job hangs, no limit of
# GitHub's ends it, and its log is lost. So eng/mac/walk-pages.sh and eng/mac/take-native-pictures.sh start this
# script beside the app. It looks every three seconds, for as long as the script that started it lives, and
# writes the megabytes of an app that it ended to the file. The app then counts as one that ended early.
#
#   eng/mac/guard-app.sh --show <executable>
#
# says how much memory a program of the simulator takes now, and what its main thread is at, and fails when it does
# not run. Each call that can hang has a bound.
# Bash 3.2 (C-0010 section 1).

set -uo pipefail

say() {
    printf 'guard-app: %s\n' "$*"
}

# bounded <seconds> <command...>: macOS has no timeout, and an alarm survives exec.
bounded() {
    perl -e 'alarm shift; exec @ARGV' "$@"
}

# The processes of the app, each with its memory in megabytes. An app of the simulator is a process of the Mac.
processes() {
    bounded 20 ps -axo pid=,rss=,comm= | awk -v end="/$executable" '
        length($0) > length(end) && substr($0, length($0) - length(end) + 1) == end { print $1, int($2 / 1024) }'
}

# What the main thread of a process does, from a sample of one second.
stack_of() {
    local file
    file=$(mktemp)
    bounded 30 sample "$1" 1 -mayDie -file "$file" > /dev/null 2>&1
    awk '/^Call graph:/ { shows = 1 } shows && ++lines <= 70 { print substr($0, 1, 220) }' "$file" | sed "s|$HOME|~|g"
    rm -f "$file"
}

if [ $# -eq 2 ] && [ "$1" = --show ]; then
    executable=$2
    found=$(processes)
    if [ -z "$found" ]; then
        say "$executable does not run."
        exit 1
    fi
    while read -r pid megabytes; do
        say "$executable runs with $megabytes MB. Its main thread:"
        stack_of "$pid"
    done <<< "$found"
    exit 0
fi
case "${2:-}" in
    '' | *[!0-9]*)
        echo "usage: eng/mac/guard-app.sh <executable> <megabytes> <file> | --show <executable>" >&2
        exit 2
        ;;
esac
executable=$1
most=$2
file=${3:?}
while kill -0 "$PPID" 2> /dev/null; do
    processes | while read -r pid megabytes; do
        [ "$megabytes" -gt "$most" ] || continue
        echo "$megabytes" > "$file"
        say "the app took $megabytes MB, so it is ended. Its main thread:"
        stack_of "$pid"
        kill -9 "$pid" 2> /dev/null
    done
    sleep 3
done
