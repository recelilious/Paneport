#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Makes the template prefix that the app ships (C-0009 section 4, S4.4.6) with the Wine build
# that the runtime job tested, and checks it (docs/design/runtime-ios.md section 7).
#
#   eng/mac/make-template-prefix.sh [--wine <install>] [--fex <file>] [--out <folder>] [--logs <folder>]
#   eng/mac/make-template-prefix.sh --check <folder>
#   eng/mac/make-template-prefix.sh --self-test <folder>
#
#   --wine       Wine's install, build/wine/install under $PANEPORT_BUILD_DIR by default
#   --fex        FEX's libarm64ecfex.dll, build/fex/install by default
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
# 3. What only a session of one process leaves out: dosdevices/ is removed (the session makes
#    dosdevices/c: itself and maps no drive to the host's root, so the template holds none, and
#    the app's bundle has no use for links), and .update-timestamp says disable, as M4.3 needs.
#    An empty folder gets a file .paneport-keep, which Wine hides, because the app's bundle
#    holds files and no empty folder. A symbolic link anywhere else fails the step.
#    wineboot runs from a clone of Wine's install with FEX's module beside Wine's own, which
#    wineboot copies into system32 where Wine's ARM64EC loader reads it, and it also copies Wine's
#    PE modules there, whose debug sections this step strips with llvm-strip from LLVM_MINGW.
# 4. paneport-template.json: schema 1, the version that eng/template-version.txt holds, the Wine
#    fork's commit that this repository records, and replaceOnUpdate drive_c/windows/.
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
out="$build_dir/prefix-template"
logs="$build_dir/runtime/logs"
mode=make
subject=
while [ $# -gt 0 ]; do
    case "$1" in
        --wine) [ $# -ge 2 ] || fail "--wine needs a value."; wine_install=$2; shift 2 ;;
        --fex) [ $# -ge 2 ] || fail "--fex needs a value."; fex=$2; shift 2 ;;
        --out) [ $# -ge 2 ] || fail "--out needs a value."; out=$2; shift 2 ;;
        --logs) [ $# -ge 2 ] || fail "--logs needs a value."; logs=$2; shift 2 ;;
        --check) [ $# -ge 2 ] || fail "--check needs a folder."; mode=check; subject=$2; shift 2 ;;
        --self-test) [ $# -ge 2 ] || fail "--self-test needs a folder."; mode=self-test; subject=$2; shift 2 ;;
        *) fail "unknown option $1." ;;
    esac
done

for name in wine_install fex out logs subject; do
    value=${!name}
    case $value in
        '' | /*) ;;
        *) printf -v "$name" '%s' "$repo/$value" ;;
    esac
done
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

# Runs the checker on a template folder, with the values of this machine; the output goes to the
# given file. $1 is the folder.
run_check() {
    local folder=$1
    host_values > "$forbid"
    local summary=()
    if [ -n "${GITHUB_STEP_SUMMARY:-}" ] && [ "$mode" != self-test ]; then
        summary=(--summary "$GITHUB_STEP_SUMMARY")
    fi
    HOME="$real_home" dotnet run tools/CheckBundle.cs -- --template "$folder" --forbid-file "$forbid" ${summary[@]+"${summary[@]}"}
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
    plant "the host name of this machine in the registry" template-host-name plant_host_name
    plant "an absolute path of this machine" template-host-path plant_host_path
    plant "a user folder of another name" template-user plant_user_folder
    plant "another user name in the registry" template-user plant_user_name
    plant "a z: drive that maps the host's root" template-link plant_link
    plant "a missing version marker" template-marker plant_marker
    plant "a state file that lets wineboot update the prefix" template-marker plant_state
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
# Wine's ARM64EC loader reads FEX's module by name from C:\windows\system32, where wineboot
# copies the PE modules that it finds beside Wine's own, so the install that runs wineboot is a
# clone with FEX's module among them, as the harness's runtime is (run-harness.sh). The clone is
# cheap on APFS and Wine's install stays as its build left it.
clone="$scratch/wine"
cp -Rc "$wine_install" "$clone" 2> /dev/null || cp -R "$wine_install" "$clone"
cp "$fex" "$clone/lib/wine/aarch64-windows/$fex_name"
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

reg_add() {
    with_timeout 120 "$loader" reg add "$@" /f >> "$log" 2>&1 || fail "reg add for $1 failed."
}
# FEX's module is the emulator of x86-64 code, as Wine reads it from the registry
# (dlls/ntdll/loader.c, load_arm64ec_module), and the null driver is the display driver.
reg_add 'HKLM\Software\Microsoft\Wow64\amd64' /ve /t REG_SZ /d "$fex_name"
reg_add 'HKCU\Software\Wine\Drivers' /v Graphics /t REG_SZ /d null
# The computer name that Wine wrote from the machine's host name, and the host name of the
# network parameters, which Wine wrote from it as well.
reg_add 'HKLM\System\CurrentControlSet\Control\ComputerName\ComputerName' /v ComputerName /t REG_SZ /d PANEPORT
reg_add 'HKLM\System\CurrentControlSet\Services\Tcpip\Parameters' /v Hostname /t REG_SZ /d PANEPORT
reg_add 'HKLM\System\CurrentControlSet\Services\Tcpip\Parameters' /v "NV Hostname" /t REG_SZ /d PANEPORT
with_timeout 120 "$server" -w >> "$log" 2>&1 || true
WINEPREFIX="$out" "$server" -k > /dev/null 2>&1 || true
prefix_for_server=

# A session of one process runs no wineboot and makes the drive links itself, so the template
# holds none, and the bundle holds no link; .update-timestamp says disable, which keeps any later
# wineboot from updating the prefix (single-process-wine.md section 9).
rm -rf "$out/dosdevices"
printf 'disable\n' > "$out/.update-timestamp"
# Whatever else Wine left that is a session's own, such as the server's folder or its log.
rm -rf "$out/.paneport-server"

# wineboot puts a copy of each PE module of Wine's build in drive_c/windows, with the DWARF of the
# build, 1.7 GB of it. The app's own copies of the modules lose their debug sections
# (package-wine-frameworks.sh), and so do these: no section of code or data changes. llvm-mingw's
# llvm-strip comes from LLVM_MINGW, as in the ios job; without it, as on a workstation, the
# template keeps the sections and the step says so.
strip_tool=
if [ -n "${LLVM_MINGW:-}" ] && [ -x "$LLVM_MINGW/bin/llvm-strip" ]; then
    strip_tool="$LLVM_MINGW/bin/llvm-strip"
fi
if [ -n "$strip_tool" ]; then
    before=$(du -sk "$out" | cut -f 1)
    stripped=0
    kept=0
    while IFS= read -r file; do
        if [ "$(head -c 2 "$file")" = MZ ]; then
            if "$strip_tool" --strip-debug "$file" 2> /dev/null; then
                stripped=$((stripped + 1))
            else
                kept=$((kept + 1))
            fi
        fi
    done < <(find "$out/drive_c/windows" -type f)
    say "stripped the debug sections of $stripped PE modules ($kept could not be), $before KiB to $(du -sk "$out" | cut -f 1) KiB"
else
    say "note: llvm-strip is not available (LLVM_MINGW), so the PE modules keep their debug sections"
fi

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

printf '{ "schema": 1, "version": %s, "wineRevision": "%s", "replaceOnUpdate": ["drive_c/windows/"] }\n' \
    "$version" "$revision" > "$out/paneport-template.json"

run_check "$out"
files=$(find "$out" -type f | wc -l | tr -d ' ')
size=$(du -sk "$out" | cut -f 1)
say "template prefix version $version for Wine $revision ready in $(($(date +%s) - started)) s: $files files, $size KiB on disk"
