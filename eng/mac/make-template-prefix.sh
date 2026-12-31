#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Makes the template prefix that the app ships (C-0009 section 4, S4.4.6) with the Wine build
# that the runtime job tests, and checks it (docs/design/runtime-ios.md section 7).
#
#   eng/mac/make-template-prefix.sh [--wine <install>] [--fex <file>] [--dxmt <folder>] \
#                                      [--out <folder>] [--logs <folder>]
#   eng/mac/make-template-prefix.sh --check <folder>
#   eng/mac/make-template-prefix.sh --self-test <folder>
#
#   --wine       Wine's install, build/wine/install under $PANEPORT_BUILD_DIR by default
#   --fex        FEX's libarm64ecfex.dll, with its libwow64fex.dll beside it, build/fex/install by
#                default
#   --dxmt       DXMT's PE modules, build/dxmt/install/aarch64-windows by default, with the i386 ones
#                in the folder i386-windows beside it
#   --out        the folder that gets the template, build/prefix-template by default; it is
#                removed first
#   --logs       the folder for wineboot's log, build/runtime/logs by default
#   --check      only check a template that is there, as the end of a make does
#   --self-test  plant a host value of this machine in copies of a template that is there, and
#                pass only if the check fails on each one with the rule that it breaks, and
#                passes on an untouched copy
#
# What it does:
#
# 1. `wineboot --init` makes the prefix, as the harness's runner has always made it, but in a
#    process whose USER is the fixed generic name, paneport, and whose HOME is an empty folder:
#    Wine takes the name of the user folder and the USERNAME of its processes from USER
#    (dlls/ntdll/unix/loader.c, set_home_dir), and links the folders of the user's shell, such as
#    Desktop and Documents, to the real ones under HOME when they exist.
# 2. The registry gets what the harness's template has: FEX's module as the x86-64 emulator and
#    the null display driver; and a fixed computer name, PANEPORT, in place of the machine's host
#    name, which Wine writes at its boot.
#    Wine's fonts that have outlines, and the font for Chinese, Japanese and Korean letters that
#    build-wine.sh puts beside them, go into C:\windows\Fonts, with their names in the registry's
#    list of fonts, which is where DirectWrite looks for the system's fonts (docs/design/fonts.md).
#    The Windows names under which programs ask for a font of those languages go into the user's
#    registry from eng/fonts/windows-font-names.reg.
# 3. What only a session of one process leaves out: dosdevices/ is removed (the session makes
#    dosdevices/c: itself and maps no drive to the host's root, so the template holds none, and
#    the app's bundle has no use for links), and .update-timestamp says disable, as M4.3 needs.
#    An empty folder gets a file .paneport-keep, which Wine hides, because the app's bundle
#    holds files and no empty folder. A symbolic link anywhere else fails the step.
#    wineboot runs from a clone of Wine's install with FEX's two modules beside Wine's own and
#    DXMT's modules in place of Wine's modules of the same names. It copies them, with Wine's PE
#    modules, into system32, where Wine's loader reads them, and a 32-bit process that it starts
#    fills syswow64 with the i386 modules and registers them (S7.3.6). This step strips the debug
#    sections of them all with llvm-strip from LLVM_MINGW. The app holds those modules in
#    wine/aarch64-windows and wine/i386-windows already, and Wine's fonts in wine/fonts, so each file
#    of the template that is byte-identical (SHA-256) to one of them, stripped the same way, is
#    removed and listed in the marker's materialize member, from which the app's installer copies it.
# 4. paneport-template.json: schema 1, the version that eng/template-version.txt holds, the Wine
#    fork's commit that this repository records; what an update of an installed prefix takes from
#    a newer template: replaceOnUpdate, the folders of Wine's own files, and registry, the keys
#    that a prefix from before 32-bit programs lacks (S7.3.6), and the list of fonts and the
#    names above, whose values an older prefix may lack (S8.4.8); and
#    materialize: the files that the installer copies, each as a path in the prefix and its
#    source relative to the bundle's wine folder.
# 5. tools/CheckBundle.cs --template checks the result against eng/bundle-layout.json, with the
#    values of this machine as forbidden strings: its host names, the runner's user name and the
#    paths of its checkout, home and temporary folders. A finding names the file and the rule and
#    never a value.
#
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)
cd "$repo"

say() {
    printf 'make-template-prefix: %s\n' "$*"
}

fail() {
    printf 'make-template-prefix: %s\n' "$*" >&2
    exit 1
}

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
wine_install="$build_dir/wine/install"
fex="$build_dir/fex/install/libarm64ecfex.dll"
dxmt="$build_dir/dxmt/install/aarch64-windows"
out="$build_dir/prefix-template"
logs="$build_dir/runtime/logs"
mode=make
subject=
while [ $# -gt 0 ]; do
    case "$1" in
        --wine) [ $# -ge 2 ] || fail "--wine needs a value."; wine_install=$2; shift 2 ;;
        --fex) [ $# -ge 2 ] || fail "--fex needs a value."; fex=$2; shift 2 ;;
        --dxmt) [ $# -ge 2 ] || fail "--dxmt needs a value."; dxmt=$2; shift 2 ;;
        --out) [ $# -ge 2 ] || fail "--out needs a value."; out=$2; shift 2 ;;
        --logs) [ $# -ge 2 ] || fail "--logs needs a value."; logs=$2; shift 2 ;;
        --check) [ $# -ge 2 ] || fail "--check needs a folder."; mode=check; subject=$2; shift 2 ;;
        --self-test) [ $# -ge 2 ] || fail "--self-test needs a folder."; mode=self-test; subject=$2; shift 2 ;;
        *) fail "unknown option $1." ;;
    esac
done

for name in wine_install fex dxmt out logs subject; do
    value=${!name}
    case $value in
        '' | /*) ;;
        *) printf -v "$name" '%s' "$repo/$value" ;;
    esac
done
fex_wow64="$(dirname "$fex")/libwow64fex.dll"
dxmt_i386="$(dirname "$dxmt")/i386-windows"
real_home=${HOME:-}

scratch=$(mktemp -d "${TMPDIR:-/tmp}/paneport-template.XXXXXX")
cleanup() {
    if [ -n "${prefix_for_server:-}" ] && [ -x "${server:-}" ]; then
        WINEPREFIX="$prefix_for_server" "$server" -k > /dev/null 2>&1 || true
    fi
    rm -rf "$scratch"
}
trap cleanup EXIT

# Runs a command and ends it after the given number of seconds; returns 124 then.
with_timeout() {
    local seconds=$1
    shift
    "$@" &
    local child=$!
    local waited=0
    while kill -0 "$child" 2>/dev/null; do
        if [ "$waited" -ge "$seconds" ]; then
            kill -KILL "$child" 2>/dev/null || true
            wait "$child" 2>/dev/null || true
            return 124
        fi
        sleep 1
        waited=$((waited + 1))
    done
    wait "$child"
}

# --- The values of this machine, which the template must not hold ---------------------------

# The forbidden strings, one for each line, in a file that only this script reads; the checker
# skips strings of fewer than four characters, which would match too much.
forbid="$scratch/forbidden.txt"
host_values() {
    {
        hostname 2> /dev/null || true
        hostname -s 2> /dev/null || true
        scutil --get ComputerName 2> /dev/null || true
        scutil --get LocalHostName 2> /dev/null || true
        scutil --get HostName 2> /dev/null || true
        id -un 2> /dev/null || true
        printf '%s\n' "$real_home" "$repo" "${RUNNER_TEMP:-}" "${TMPDIR:-}"
    } | awk 'length($0) >= 4 && !seen[$0]++'
}

# llvm-mingw's llvm-strip, which takes the debug sections off the PE modules as the app's copies
# lose them; without it, as on a workstation, nothing is stripped and the step says so.
strip_tool=
if [ -n "${LLVM_MINGW:-}" ] && [ -x "$LLVM_MINGW/bin/llvm-strip" ]; then
    strip_tool="$LLVM_MINGW/bin/llvm-strip"
fi

# The PE modules that the bundle's wine/aarch64-windows and wine/i386-windows hold, as the packaging
# script makes them from this Wine install, FEX's modules and DXMT's modules: copies without their
# debug sections, in $bundle_wine, which stands for the bundle's wine folder, and Wine's fonts in
# $bundle_wine/fonts. The template must hold none of them, and the marker's sources name them.
bundle_wine="$scratch/bundle-wine"
prepare_modules() {
    [ -d "$bundle_wine/aarch64-windows" ] && return 0
    [ -f "$fex" ] || fail "FEX is not built; run eng/mac/build-fex.sh."
    [ -f "$dxmt/d3d11.dll" ] || fail "DXMT is not built; run eng/mac/build-dxmt.sh."
    [ -f "$dxmt_i386/d3d11.dll" ] || fail "DXMT's i386 modules are not in $dxmt_i386; run eng/mac/build-dxmt.sh."
    [ -f "$fex_wow64" ] || fail "FEX's module for 32-bit programs is not beside $fex; run eng/mac/build-fex.sh."
    [ -f "$wine_install/share/wine/fonts/tahoma.ttf" ] || fail "Wine's install has no fonts; run eng/mac/build-wine.sh."
    mkdir -p "$bundle_wine"
    cp -R "$wine_install/share/wine/fonts" "$bundle_wine/fonts"
    # DXMT's modules come last and replace Wine's modules of the same names.
    copy_modules aarch64-windows "$wine_install"/lib/wine/aarch64-windows/* "$fex" "$fex_wow64" "$dxmt"/*.dll
    copy_modules i386-windows "$wine_install"/lib/wine/i386-windows/* "$dxmt_i386"/*.dll
}

# Takes the debug sections off the PE module $1, and off an i386 one (machine 0x014c) its symbol
# table too, as package-wine-frameworks.sh does and for its reason: the copies must stay identical.
strip_module() {
    local file=$1 header option=--strip-debug
    header=$(od -An -t u4 -j 60 -N 4 "$file" | tr -d " ")
    if [ "$(od -An -t x1 -j "$((header + 4))" -N 2 "$file" 2> /dev/null | tr -d " ")" = 4c01 ]; then
        option=--strip-all
    fi
    "$strip_tool" "$option" "$file" 2> /dev/null
}

# Copies PE modules into the folder $1 of $bundle_wine, without their debug sections.
copy_modules() {
    local folder="$bundle_wine/$1" module
    shift
    mkdir -p "$folder"
    for module in "$@"; do
        [ -f "$module" ] || continue
        cp -f "$module" "$folder/"
        if [ -n "$strip_tool" ]; then
            strip_module "$folder/$(basename "$module")" || true
        fi
    done
}

# Runs the checker on a template folder, with the values of this machine and against the bundle's
# modules. $1 is the folder.
run_check() {
    local folder=$1
    prepare_modules
    host_values > "$forbid"
    local summary=()
    if [ -n "${GITHUB_STEP_SUMMARY:-}" ] && [ "$mode" != self-test ]; then
        summary=(--summary "$GITHUB_STEP_SUMMARY")
    fi
    HOME="$real_home" dotnet run tools/CheckBundle.cs -- --template "$folder" --wine "$bundle_wine" --forbid-file "$forbid" ${summary[@]+"${summary[@]}"}
}

# --- check and self-test --------------------------------------------------------------------

if [ "$mode" = check ]; then
    [ -d "$subject" ] || fail "there is no template at $subject."
    run_check "$subject"
    say "the template is clean."
    exit 0
fi

if [ "$mode" = self-test ]; then
    [ -d "$subject" ] || fail "there is no template at $subject."
    prepare_modules
    first_module=$(ls "$bundle_wine/aarch64-windows" | head -n 1)
    host=$(hostname -s 2> /dev/null || hostname)
    user=$(id -un)
    [ "${#host}" -ge 4 ] || fail "the host name is too short to plant."
    # Each case: a name, a change to a copy of the template, and the rule that the check must name.
    plant() {
        local name=$1 rule=$2
        local copy="$scratch/copy"
        rm -rf "$copy"
        cp -R "$subject" "$copy"
        "$3" "$copy"
        local output
        local status=0
        output=$(GITHUB_ACTIONS=false run_check "$copy" 2>&1) || status=$?
        if [ "$status" -eq 0 ]; then
            fail "planted: $name passed the check."
        fi
        if ! grep -q ": $rule: " <<< "$output"; then
            printf '%s\n' "$output" >&2
            fail "planted: $name did not fail with $rule."
        fi
        # Only the findings: the tool's other output may name the checkout.
        findings=$(grep ': template-' <<< "$output" || true)
        if grep -q -F -- "$host" <<< "$findings" || { [ "${#user}" -ge 4 ] && grep -q -F -- "$user" <<< "$findings"; }; then
            fail "planted: the finding for $name holds a value of this machine."
        fi
        say "planted: $name failed with $rule, as expected."
    }
    plant_host_name() { printf '"Hostname"="%s"\n' "$host" >> "$1/user.reg"; }
    plant_host_path() { printf 'x=%s/Library/x\n' "/Users/$user" > "$1/drive_c/planted.txt"; }
    plant_user_folder() { mkdir -p "$1/drive_c/users/planted-other"; }
    plant_user_name() { printf '"Profile"="C:\\\\users\\\\planted-other"\n' >> "$1/user.reg"; }
    plant_link() { mkdir -p "$1/dosdevices"; ln -s / "$1/dosdevices/z:"; }
    plant_marker() { rm -f "$1/paneport-template.json"; }
    plant_state() { printf '1700000000\n' > "$1/.update-timestamp"; }
    plant_duplicate() { cp "$bundle_wine/aarch64-windows/$first_module" "$1/drive_c/windows/system32/planted-copy.dll"; }
    plant_missing_source() {
        sed 's|"from": "aarch64-windows/|"from": "aarch64-windows/nosuch-|' "$1/paneport-template.json" > "$1/marker.tmp"
        mv "$1/marker.tmp" "$1/paneport-template.json"
    }
    plant "the host name of this machine in the registry" template-host-name plant_host_name
    plant "an absolute path of this machine" template-host-path plant_host_path
    plant "a user folder of another name" template-user plant_user_folder
    plant "another user name in the registry" template-user plant_user_name
    plant "a z: drive that maps the host's root" template-link plant_link
    plant "a missing version marker" template-marker plant_marker
    plant "a state file that lets wineboot update the prefix" template-marker plant_state
    plant "a second copy of a PE module that the bundle holds" template-duplicate plant_duplicate
    plant "a materialize source that the bundle lacks" template-materialize plant_missing_source
    status=0
    run_check "$subject" > /dev/null 2>&1 || status=$?
    [ "$status" -eq 0 ] || fail "the untouched template did not pass the check."
    say "the untouched template passed, as expected."
    exit 0
fi

# --- make -----------------------------------------------------------------------------------

[ -x "$wine_install/bin/wine" ] || fail "Wine is not built; run eng/mac/build-wine.sh."
fex_name=libarm64ecfex.dll
[ -f "$fex" ] || fail "FEX is not built; run eng/mac/build-fex.sh."
[ -f "$fex_wow64" ] || fail "FEX's module for 32-bit programs is not beside $fex; run eng/mac/build-fex.sh."
[ -f "$dxmt/d3d11.dll" ] || fail "DXMT is not built; run eng/mac/build-dxmt.sh."
[ -f "$dxmt_i386/d3d11.dll" ] || fail "DXMT's i386 modules are not in $dxmt_i386; run eng/mac/build-dxmt.sh."
# Wine's ARM64EC loader reads FEX's module by name from C:\windows\system32, where wineboot
# copies the PE modules that it finds beside Wine's own, so the install that runs wineboot is a
# clone with FEX's modules among them, as the harness's runtime is (run-harness.sh). The clone is
# cheap on APFS and Wine's install stays as its build left it.
clone="$scratch/wine"
cp -Rc "$wine_install" "$clone" 2> /dev/null || cp -R "$wine_install" "$clone"
cp "$fex" "$clone/lib/wine/aarch64-windows/$fex_name"
cp "$fex_wow64" "$clone/lib/wine/aarch64-windows/"
cp -f "$dxmt"/*.dll "$clone/lib/wine/aarch64-windows/"
cp -f "$dxmt_i386"/*.dll "$clone/lib/wine/i386-windows/"
loader="$clone/bin/wine"
server="$clone/bin/wineserver"
mkdir -p "$logs"
log="$logs/template-prefix.log"
: > "$log"

version=$(tr -d ' \r\n' < eng/template-version.txt)
case $version in
    '' | *[!0-9]* | 0*) fail "eng/template-version.txt must hold a positive integer." ;;
esac
revision=$(git rev-parse HEAD:external/Paneport-wine)
case $revision in
    *[!0-9a-f]* | '') fail "the Wine fork's commit could not be read." ;;
esac
[ "${#revision}" -eq 40 ] || fail "the Wine fork's commit could not be read."

# Wine reads USER and HOME for the user, and a template made under the machine's own user would
# name it; no emulator, display driver or Mono installer is wanted (runtime-macos-harness.md
# section 6).
mkdir -p "$scratch/home"
export HOME="$scratch/home"
export USER=paneport
export LOGNAME=paneport
export WINEPREFIX="$out"
export WINEDLLOVERRIDES="mscoree,mshtml=d;winemac.drv=d"
export WINEDEBUG=${WINEDEBUG:-err+all,fixme-all}
unset DISPLAY
prefix_for_server=$out

rm -rf "$out"
say "creating the template prefix with wineboot, as the user paneport"
started=$(date +%s)
status=0
with_timeout 900 "$loader" wineboot --init >> "$log" 2>&1 || status=$?
with_timeout 120 "$server" -w >> "$log" 2>&1 || true
if [ "$status" -ne 0 ] || [ ! -d "$out/drive_c/windows/system32" ]; then
    tail -n 40 "$log" >&2
    fail "wineboot did not create the prefix (status $status); the end of its log is above."
fi
# wineboot starts a 32-bit process for the 32-bit half of the prefix, and goes on when that fails.
if [ ! -f "$out/drive_c/windows/syswow64/kernel32.dll" ]; then
    tail -n 40 "$log" >&2
    fail "wineboot did not fill syswow64, so no 32-bit process ran; the end of its log is above."
fi

reg_add() {
    with_timeout 120 "$loader" reg add "$@" /f >> "$log" 2>&1 || fail "reg add for $1 failed."
}
# FEX's module is the emulator of x86-64 code, as Wine reads it from the registry
# (dlls/ntdll/loader.c, load_arm64ec_module), and the null driver is the display driver.
reg_add 'HKLM\Software\Microsoft\Wow64\amd64' /ve /t REG_SZ /d "$fex_name"
# The emulator of 32-bit programs comes from Wine's own setup file (loader/wine.inf.in of the fork,
# read by dlls/wow64/syscall.c), so that the 32-bit process of wineboot finds it already.
grep -q '^@="libwow64fex.dll"' <<< "$(grep -A 3 -F '[Software\\Microsoft\\Wow64\\x86]' "$out/system.reg")" ||
    fail "the registry of the prefix does not name libwow64fex.dll as the emulator of 32-bit programs."
reg_add 'HKCU\Software\Wine\Drivers' /v Graphics /t REG_SZ /d null
# The computer name that Wine wrote from the machine's host name, and the host name of the
# network parameters, which Wine wrote from it as well.
reg_add 'HKLM\System\CurrentControlSet\Control\ComputerName\ComputerName' /v ComputerName /t REG_SZ /d PANEPORT
reg_add 'HKLM\System\CurrentControlSet\Services\Tcpip\Parameters' /v Hostname /t REG_SZ /d PANEPORT
reg_add 'HKLM\System\CurrentControlSet\Services\Tcpip\Parameters' /v "NV Hostname" /t REG_SZ /d PANEPORT
# The fonts of Wine that have outlines, each under the name that Windows gives its file in the list.
# DirectWrite takes the system's fonts from this list and from nowhere else, and a value without a
# path is a file of C:\windows\Fonts. The bitmap-only fonts, which DirectWrite cannot draw, are left
# out, so that a program that asks for one of them gets Tahoma instead of nothing.
fonts_folder=$(find "$out/drive_c/windows" -maxdepth 1 -type d -iname fonts | head -n 1)
fonts_folder=${fonts_folder:-$out/drive_c/windows/Fonts}
mkdir -p "$fonts_folder"
add_font() {
    cp "$wine_install/share/wine/fonts/$1" "$fonts_folder/$1" || fail "Wine's install has no font $1."
    reg_add 'HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts' /v "$2 (TrueType)" /t REG_SZ /d "$1"
}
add_font tahoma.ttf Tahoma
add_font tahomabd.ttf 'Tahoma Bold'
add_font marlett.ttf Marlett
add_font symbol.ttf Symbol
add_font webdings.ttf Webdings
add_font wingding.ttf Wingdings
# One file with every face of Noto Sans CJK; DirectWrite and GDI take them all from it.
add_font NotoSansCJK-Regular.ttc 'Noto Sans CJK'
# The names of Windows fonts and the family that stands for each (docs/design/fonts.md), from one
# file of the repository. reg import reads the native names right from UTF-16 with a byte order
# mark, whatever the code page of this shell.
names=eng/fonts/windows-font-names.reg
{ printf '\377\376'; iconv -f UTF-8 -t UTF-16LE "$names"; } > "$out/drive_c/paneport-font-names.reg" ||
    fail "$names cannot be turned into UTF-16."
with_timeout 120 "$loader" reg import 'C:\paneport-font-names.reg' >> "$log" 2>&1 ||
    fail "reg import of $names failed."
rm -f "$out/drive_c/paneport-font-names.reg"
with_timeout 120 "$server" -w >> "$log" 2>&1 || true
WINEPREFIX="$out" "$server" -k > /dev/null 2>&1 || true
prefix_for_server=
# reg import reports success although it could not set a value, so the registry that the server
# saved must hold a value for each name of the file.
wanted=$(grep -c '^"' "$names")
found=$(awk 'index($0, "[") == 1 { inside = index($0, "[Software\\\\Wine\\\\Fonts\\\\Replacements]") == 1 }
    inside && index($0, "\"") == 1 { count++ } END { print count + 0 }' "$out/user.reg")
[ "$wanted" -gt 0 ] && [ "$found" -ge "$wanted" ] ||
    fail "the registry of the prefix holds $found of the $wanted names of $names."

# A session of one process runs no wineboot and makes the drive links itself, so the template
# holds none, and the bundle holds no link; .update-timestamp says disable, which keeps any later
# wineboot from updating the prefix (single-process-wine.md section 9).
rm -rf "$out/dosdevices"
printf 'disable\n' > "$out/.update-timestamp"
# Whatever else Wine left that is a session's own, such as the server's folder or its log.
rm -rf "$out/.paneport-server"

# wineboot puts a copy of each PE module of Wine's build in drive_c/windows, with the DWARF of the
# build, 1.7 GB of it. The app's own copies of the modules lose their debug sections
# (package-wine-frameworks.sh), and so do these: no section of code or data changes. The 32-bit
# programs in Program Files (x86) are copies of such modules too. llvm-mingw's
# llvm-strip comes from LLVM_MINGW, as in the ios job; without it, as on a workstation, the
# template keeps the sections and the step says so.
if [ -n "$strip_tool" ]; then
    before=$(du -sk "$out" | cut -f 1)
    stripped=0
    kept=0
    while IFS= read -r file; do
        if [ "$(head -c 2 "$file")" = MZ ]; then
            if strip_module "$file"; then
                stripped=$((stripped + 1))
            else
                kept=$((kept + 1))
            fi
        fi
    done < <(find "$out/drive_c/windows" "$out/drive_c/Program Files (x86)" -type f)
    say "stripped the debug sections of $stripped PE modules ($kept could not be), $before KiB to $(du -sk "$out" | cut -f 1) KiB"
else
    say "note: llvm-strip is not available (LLVM_MINGW), so the PE modules keep their debug sections"
fi

# The app holds every PE module of Wine's build in wine/aarch64-windows and wine/i386-windows
# already, so the template does not hold a second copy of one (S4.4.6): a file of the template that is byte-identical, by
# SHA-256, to a module of the bundle, after both lost their debug sections the same way, is
# removed and listed in the marker's materialize member, and the app's installer copies it from
# the bundle into the prefix. The bundle's modules are the files of the clone's folders, FEX's
# among them, stripped here as package-wine-frameworks.sh strips its copies. The fonts go
# the same way, from the bundle's wine/fonts.
prepare_modules
(cd "$bundle_wine" && shasum -a 256 -- aarch64-windows/* i386-windows/* fonts/*) > "$scratch/bundle-hashes.txt"
find "$out" -type f -exec shasum -a 256 {} + > "$scratch/template-hashes.txt"
# Each line of the template's hashes is "<64 hex digits>  <path>"; a hash of the bundle's files names
# the file relative to its wine folder. The output is one tab-separated line for each file: its path
# in the prefix and its source relative to the bundle's wine folder.
awk -v root="$out/" -v list="$scratch/bundle-hashes.txt" '
    BEGIN {
        while ((getline line < list) > 0) {
            hash = substr(line, 1, 64)
            if (!(hash in source)) source[hash] = substr(line, 67)
        }
    }
    {
        hash = substr($0, 1, 64)
        path = substr($0, 67)
        if ((hash in source) && index(path, root) == 1) {
            printf "%s\t%s\n", substr(path, length(root) + 1), source[hash]
        }
    }' "$scratch/template-hashes.txt" | LC_ALL=C sort > "$scratch/materialize.tsv"
materialized=$(wc -l < "$scratch/materialize.tsv" | tr -d ' ')
if grep -q '["\\]' "$scratch/materialize.tsv"; then
    fail "a path of the template holds a quote or a backslash, which the marker's list cannot carry."
fi
duplicated_bytes=0
while IFS="$(printf '\t')" read -r path from; do
    duplicated_bytes=$((duplicated_bytes + $(wc -c < "$out/$path")))
    rm -f "$out/$path"
done < "$scratch/materialize.tsv"
say "$materialized files are byte-identical to a module or a font of the bundle ($((duplicated_bytes / 1024)) KiB) and are listed in the marker instead"
for folder in aarch64-windows i386-windows; do
    count=$(grep -c "$(printf '\t')$folder/" "$scratch/materialize.tsv" || true)
    [ "$count" -gt 0 ] ||
        fail "no file of the template is identical to a module of the bundle's $folder; the comparison is wrong, or the stripping differs."
    say "$count of them come from wine/$folder"
done
for font in tahoma.ttf tahomabd.ttf NotoSansCJK-Regular.ttc; do
    awk -F'\t' -v from="fonts/$font" '$2 == from { found = 1 } END { exit !found }' \
        "$scratch/materialize.tsv" || fail "the marker does not list $font."
done
materialize_json=$(awk -F'\t' 'BEGIN { printf "[" }
    { printf "%s{ \"path\": \"%s\", \"from\": \"%s\" }", (NR > 1 ? ", " : ""), $1, $2 }
    END { printf "]" }' "$scratch/materialize.tsv")

links=$(cd "$out" && find . -type l | sed 's|^\./||')
if [ -n "$links" ]; then
    printf '%s\n' "$links" | sed 's|^|    link: |' >&2
    fail "the template has symbolic links, which the app's bundle cannot hold; the paths are above."
fi
# The bundle holds files and no empty folder, so each empty folder gets a hidden file.
empty=0
while IFS= read -r folder; do
    : > "$folder/.paneport-keep"
    empty=$((empty + 1))
done < <(find "$out" -type d -empty)
say "$empty empty folders hold a .paneport-keep file"

# The lists are those of eng/bundle-layout.json, which the check compares.
registry_json='[
  { "file": "system.reg", "key": "Software\\Microsoft\\Wow64", "existing": "replace" },
  { "file": "system.reg", "key": "Software\\Wow6432Node", "existing": "keep" },
  { "file": "system.reg", "key": "Software\\Classes\\Wow6432Node", "existing": "keep" },
  { "file": "system.reg", "key": "Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts", "existing": "keep" },
  { "file": "user.reg", "key": "Software\\Wine\\Fonts\\Replacements", "existing": "keep" }
]'
printf '{ "schema": 1, "version": %s, "wineRevision": "%s", "replaceOnUpdate": ["drive_c/windows/", "drive_c/Program Files (x86)/"], "registry": %s, "materialize": %s }\n' \
    "$version" "$revision" "$registry_json" "$materialize_json" > "$out/paneport-template.json"

run_check "$out"
files=$(find "$out" -type f | wc -l | tr -d ' ')
size=$(du -sk "$out" | cut -f 1)
say "template prefix version $version for Wine $revision ready in $(($(date +%s) - started)) s: $files files, $size KiB on disk"
