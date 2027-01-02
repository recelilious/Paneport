#!/bin/bash
# SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Waits until GitHub's Mac is no longer busy with itself:
#
#   eng/mac/wait-for-idle-mac.sh [--limit <seconds>] [--load <number>]
#
#   --limit   the longest wait, 360 seconds by default
#   --load    the wait ends when the load of the last minute is below this whole number, 8 by default
#
# GitHub hands a Mac out right after its start, and macOS has work of its own for minutes then. A simulated
# iPhone that starts meanwhile adds some 260 services on three cores, and the Mac can stop answering. Of 32 walks
# that began 3 to 5 minutes after their job, at a load of 17 to 42, 16 were slow, failed or lost the Mac. Of 25
# that began half an hour after it, at a load of 2 to 7, three were (2026-12-29 to 2027-01-01).
#
# It prints the load and the busiest processes at the start and at the end. It fails nothing: when the limit
# passes, or the load cannot be read, the job goes on as if it had not waited. On any other machine it does
# nothing. Bash 3.2 (C-0010 section 1).

set -uo pipefail
export LC_ALL=C

limit=360
enough=8
while [ $# -gt 0 ]; do
    case "$1" in
        --limit | --load)
            case "${2:-}" in
                '' | *[!0-9]*)
                    echo "wait-for-idle-mac: $1 takes a whole number." >&2
                    exit 2
                    ;;
            esac
            if [ "$1" = --limit ]; then limit=$2; else enough=$2; fi
            shift 2
            ;;
        *)
            echo "usage: eng/mac/wait-for-idle-mac.sh [--limit <seconds>] [--load <number>]" >&2
            exit 2
            ;;
    esac
done

say() {
    printf 'wait-for-idle-mac: %s\n' "$*"
}

# The three loads as sysctl gives them, "{ 3.91 4.20 5.70 }", and the whole part of the first.
loads=
load=
read_load() {
    local first
    loads=$(sysctl -n vm.loadavg 2> /dev/null) || return 1
    read -r _ first _ <<< "$loads"
    load=${first%%.*}
    case "$load" in
        '' | *[!0-9]*) return 1 ;;
    esac
}

# The busiest processes. The first table of top has no figures for the processor yet, so the second counts.
# On a Mac that stands still top may never come back, so it gets 20 seconds.
show_busiest() {
    local table pid passed=0
    table=$(mktemp) || return 0
    top -l 2 -s 2 -n 8 -o cpu -stats pid,command,cpu,time,mem > "$table" 2> /dev/null &
    pid=$!
    while [ "$passed" -lt 20 ] && kill -0 "$pid" 2> /dev/null; do
        sleep 1
        passed=$((passed + 1))
    done
    kill -9 "$pid" 2> /dev/null
    wait "$pid" 2> /dev/null
    awk '/^PID/ { tables++ } tables == 2' "$table"
    rm -f "$table"
}

if [ "${GITHUB_ACTIONS:-}" != true ] || [ "${RUNNER_ENVIRONMENT:-}" != github-hosted ]; then
    say "this is not GitHub's Mac, so there is nothing to wait for."
    exit 0
fi

if ! read_load; then
    say "the load could not be read, so there is no wait."
    exit 0
fi
say "the load is $loads; the wait ends below $enough or after $limit s. The busiest processes:"
show_busiest
while [ "$load" -ge "$enough" ] && [ "$SECONDS" -lt "$limit" ]; do
    sleep 5
    read_load || break
done
say "waited $SECONDS s; the load is $loads. The busiest processes:"
show_busiest
exit 0
