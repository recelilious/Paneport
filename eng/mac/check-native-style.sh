#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks our own C, Objective-C and C++ code with the pinned clang-format and clang-tidy
# (C-0010 section 3, C-0011 section 2), the first of each on PATH: those that
# eng/mac/bootstrap.sh --native installs, or for the Win32 test programs llvm-mingw's, which
# find its MinGW headers and come from the same LLVM release, as the runtime job checks with
# tools/CheckToolchain.cs --llvm. The root .clang-format and .clang-tidy hold the rules.
#
#   eng/mac/check-native-style.sh format [file ...]
#       clang-format in check mode, on every such file of src/, tests/ and tools/ that git
#       tracks or would add, or on the files given.
#   eng/mac/check-native-style.sh tidy <build folder> ...
#       clang-tidy on every source file of src/native, src/guest, tests/native, tests/runtime
#       and tests/win32 in the compile database of each build folder, which CMake writes when it
#       configures a preset, and eng/mac/build-win32-tests.sh, eng/mac/build-dockhost.sh and
#       eng/mac/build-gamecheck.sh write for the Win32 programs.
#
# Exit codes: 0 nothing to report, 1 a finding, 2 a usage error, a failing git, or an empty list of
# files to check; the tidy mode likewise exits with 2 when a database lists no file of ours.
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

cd "$(dirname "$0")/../.."

usage() {
    echo "usage: eng/mac/check-native-style.sh format [file ...] | tidy <build folder> ..." >&2
    exit 2
}

[ $# -ge 1 ] || usage
mode=$1
shift

case "$mode" in
    format)
        if [ $# -gt 0 ]; then
            files=("$@")
        else
            # The list comes from a command substitution, not a process substitution, so that a
            # failing git fails the check: the exit status of a process substitution is lost.
            listing=$(git ls-files --cached --others --exclude-standard -- \
                'src/*.c' 'src/*.h' 'src/*.m' 'src/*.mm' 'src/*.cpp' \
                'tests/*.c' 'tests/*.h' 'tests/*.m' 'tests/*.mm' 'tests/*.cpp' \
                'tools/*.c' 'tools/*.h' 'tools/*.cpp') || {
                echo "git ls-files failed, so the files to check are not known." >&2
                exit 2
            }
            files=()
            while IFS= read -r file; do
                files+=("$file")
            done <<< "$listing"
        fi
        # src/ and tests/ hold C, Objective-C and C++ files, so an empty list means that the listing
        # went wrong, not that there is nothing to check.
        if [ ${#files[@]} -eq 0 ] || [ -z "${files[0]}" ]; then
            echo "No file to check, but the repository holds some: the file list is empty." >&2
            exit 2
        fi
        echo "clang-format: $(clang-format --version)"
        echo "Checking ${#files[@]} files."
        clang-format --dry-run --Werror "${files[@]}"
        echo "Every file is formatted."
        ;;
    tidy)
        [ $# -ge 1 ] || usage
        echo "clang-tidy: $(clang-tidy --version | grep 'version' | head -n 1)"
        # As many clang-tidy at once as the machine has cores, with two files each: a single one for all
        # files took 6.5 minutes of the runtime job and 4 of the native one. What one of them finds is
        # printed in one piece, so that the findings of two never mix, and one that ends without a word,
        # as when the system kills it, is named with its files.
        cores=$(getconf _NPROCESSORS_ONLN)
        analyze='build=$1; shift; found=$(clang-tidy --quiet -p "$build" "$@" 2>&1); result=$?
if [ -n "$found" ]; then printf "%s\n" "$found"
elif [ "$result" -ne 0 ]; then printf "clang-tidy ended with status %s on: %s\n" "$result" "$*"
fi
exit "$result"'
        status=0
        for build in "$@"; do
            database="$build/compile_commands.json"
            [ -f "$database" ] || { echo "$database does not exist; configure the preset first." >&2; exit 2; }
            # CMake writes each entry's file on a line of its own. The generated sources of the
            # header test live in the build folder and are left out.
            files=()
            while IFS= read -r file; do
                files+=("$file")
            done < <(sed -n 's/^ *"file": "\(.*\)",\{0,1\}$/\1/p' "$database" \
                | grep -e '/src/native/' -e '/src/guest/' -e '/tests/native/' -e '/tests/runtime/' -e '/tests/win32/' \
                | grep -v '/build/' | sort -u)
            [ ${#files[@]} -gt 0 ] || { echo "$database lists no source file of ours." >&2; exit 2; }
            echo "Analyzing ${#files[@]} files with $database, up to $cores at once."
            printf '%s\0' "${files[@]}" | xargs -0 -n 2 -P "$cores" bash -c "$analyze" analyze "$build" || status=1
        done
        [ "$status" -eq 0 ] && echo "clang-tidy reports nothing."
        exit "$status"
        ;;
    *)
        usage
        ;;
esac
