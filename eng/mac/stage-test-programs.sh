#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Stages the Win32 test programs for the device test flavor (C-0009 section 4, S4.4.8):
#
#   eng/mac/stage-test-programs.sh
#
# It copies the .exe files that eng/mac/build-win32-tests.sh x86_64 built into
# $PANEPORT_BUILD_DIR/win32/x86_64/ (by default build/win32/x86_64/ in the repository) to
# $PANEPORT_BUILD_DIR/test-programs/, without their linker maps and objects, and those of the
# i686 build that x86_programs names, as x86_<name> (S7.3.3). It writes SHA256SUMS beside them, a
# line of `<hash>  <name>` for each program. tests/device/ bundles that
# folder as test-programs/, and tools/CheckBundle.cs checks the list against the bundle. Bash 3.2
# (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

fail() {
    printf 'stage-test-programs: %s\n' "$*" >&2
    exit 1
}

[ $# -eq 0 ] || fail "usage: eng/mac/stage-test-programs.sh"

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
# The 32-bit programs that show something of their own on a device, those that
# in_turn.exe graphics32 starts among them.
x86_programs="checksum controls cpu_features d3d10_draws d3d10_stream d3d11_calls d3d11_compute d3d11_draws d3d11_edges d3d11_load d3d11_rules d3d11_scenes d3d11_stages d3d11_triangle d3dx_textures direct2d dxgi_calls file_io jit loader_report loader_report_fixed pool smoke threads vectored window"

source_dir="$build_dir/win32/x86_64"
x86_dir="$build_dir/win32/i686"
out="$build_dir/test-programs"
[ -d "$source_dir" ] || fail "$source_dir does not exist; run eng/mac/build-win32-tests.sh x86_64 first."
[ -d "$x86_dir" ] || fail "$x86_dir does not exist; run eng/mac/build-win32-tests.sh i686 first."

hash_of() {
    if command -v shasum > /dev/null 2>&1; then
        shasum -a 256 "$1" | cut -d ' ' -f 1
    else
        sha256sum "$1" | cut -d ' ' -f 1
    fi
}

rm -rf "$out"
mkdir -p "$out"
count=0
: > "$out/SHA256SUMS"
# Copies the program $1 under the name $2 and lists it.
stage() {
    cp "$1" "$out/$2"
    printf '%s  %s\n' "$(hash_of "$out/$2")" "$2" >> "$out/SHA256SUMS"
    count=$((count + 1))
}
for program in "$source_dir"/*.exe; do
    [ -e "$program" ] || fail "$source_dir holds no .exe file."
    stage "$program" "$(basename "$program")"
done
for name in $x86_programs; do
    [ -f "$x86_dir/$name.exe" ] || fail "$x86_dir holds no $name.exe."
    stage "$x86_dir/$name.exe" "x86_$name.exe"
done

echo "stage-test-programs: $count programs and SHA256SUMS in $out"
