#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Runs the interplay suite of tests/Paneport.Interop.Tests (S10.1.4, docs/design/coreclr-signals.md
# section 15) for a number of minutes against the host test library, and prints the summary
# that the run writes: the faults and collections handled, the round trip of a managed thread's
# fault in a guest reservation, and each forced collection's pause (open question 8).
#
#   eng/run-signal-interplay.sh [--minutes N] [--runtime MAJOR] [--library PATH]
#
#   --minutes N       how long the scenarios run at the same time; by default 1. The 60-minute
#                     run of the L10 brief is --minutes 60.
#   --runtime MAJOR   the major version of .NET that the run must use. The script sets
#                     DOTNET_ROLL_FORWARD=LatestMajor, so that the test application, which
#                     targets .NET 11 like the app, also runs on a newer CoreCLR that is
#                     installed beside the pinned SDK, and the suite fails if the runtime it
#                     got is another major version, which also shows whether `dotnet test`
#                     passed the variable on.
#   --library PATH    the host test library; by default
#                     build/native/macos-test/libpaneport_host.dylib, which `cmake --build
#                     --preset macos-test` makes.
#
# The script exits with the result of the test run: 0 only if every test passed.
# Bash 3.2, which macOS ships (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
cd "$repo"

minutes=1
runtime=""
library="$repo/build/native/macos-test/libpaneport_host.dylib"

usage() {
    printf 'usage: %s [--minutes N] [--runtime MAJOR] [--library PATH]\n' "$0" >&2
    exit 2
}

while [ $# -gt 0 ]; do
    case "$1" in
        --minutes)
            [ $# -ge 2 ] || usage
            minutes=$2
            shift 2
            ;;
        --runtime)
            [ $# -ge 2 ] || usage
            runtime=$2
            shift 2
            ;;
        --library)
            [ $# -ge 2 ] || usage
            library=$2
            shift 2
            ;;
        *)
            usage
            ;;
    esac
done

case "$minutes" in
    '' | *[!0-9]*) printf 'run-signal-interplay: --minutes needs a whole number, not "%s".\n' "$minutes" >&2; exit 2 ;;
esac
if [ "$minutes" -lt 1 ]; then
    printf 'run-signal-interplay: --minutes needs at least 1.\n' >&2
    exit 2
fi
case "$runtime" in
    *[!0-9]*) printf 'run-signal-interplay: --runtime needs a major version, not "%s".\n' "$runtime" >&2; exit 2 ;;
esac
if [ ! -f "$library" ]; then
    printf 'run-signal-interplay: %s does not exist; build it with `cmake --preset macos-test` and `cmake --build --preset macos-test`.\n' "$library" >&2
    exit 2
fi

summary=$(mktemp "${TMPDIR:-/tmp}/paneport-interplay.XXXXXX")
trap 'rm -f "$summary"' EXIT

export PANEPORT_HOST_LIBRARY="$library"
export PANEPORT_INTERPLAY_SECONDS=$((minutes * 60))
export PANEPORT_INTERPLAY_SUMMARY="$summary"
if [ -n "$runtime" ]; then
    export DOTNET_ROLL_FORWARD=LatestMajor
    export PANEPORT_INTERPLAY_EXPECT_RUNTIME="$runtime"
fi

printf 'run-signal-interplay: %s minute(s)%s\n' "$minutes" "${runtime:+, expecting .NET $runtime}"

status=0
dotnet test tests/Paneport.Interop.Tests/Paneport.Interop.Tests.csproj -c Release \
    --fail-skips on --filter-class "*Interplay*" || status=$?

if [ -s "$summary" ]; then
    printf '\nSummary of the run:\n'
    cat "$summary"
fi
if [ "$status" -ne 0 ]; then
    printf 'run-signal-interplay: the run failed (exit code %s).\n' "$status" >&2
fi
exit "$status"
