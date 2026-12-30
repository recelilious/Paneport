#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Prints a line of `<sha256>  <path>` for each program and library that
# eng/mac/build-win32-tests.sh, for both targets, and eng/mac/build-dockhost.sh and
# eng/mac/build-gamecheck.sh with no arguments made:
#
#   eng/mac/hash-programs.sh
#
# The paths are relative to $PANEPORT_BUILD_DIR, by default build/ in the repository, and in one
# order on every system. The builds job of CI passes the list on, and the runtime job compares it
# with the list of the files that it built itself, which are those that its cases run (C-0011
# section 4). The libraries among the objects of the Dock host's test build are left out, because
# dockhost_test.exe holds them. It fails when a folder of these builds holds no program. Bash 3.2
# (C-0010 section 1).

set -euo pipefail

# The locale orders the files of a glob.
export LC_ALL=C

repo=$(cd "$(dirname "$0")/../.." && pwd)

fail() {
    printf 'hash-programs: %s\n' "$*" >&2
    exit 1
}

[ $# -eq 0 ] || fail "usage: eng/mac/hash-programs.sh"

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
cd "$build_dir" || fail "$build_dir does not exist."

hash_of() {
    if command -v shasum > /dev/null 2>&1; then
        shasum -a 256 "$1" | cut -d ' ' -f 1
    else
        sha256sum "$1" | cut -d ' ' -f 1
    fi
}

for folder in dockhost/product dockhost/try dockhost/x86_64 gamecheck/product gamecheck/x86_64 \
    win32/i686 win32/x86_64; do
    found=false
    for file in "$folder"/*.dll "$folder"/*.exe; do
        # A pattern that matches nothing stays as it is written.
        [ -f "$file" ] || continue
        hash=$(hash_of "$file") || fail "could not hash $file."
        printf '%s  %s\n' "$hash" "$file"
        found=true
    done
    [ "$found" = true ] || fail "$folder holds no program; run the build scripts first."
done
