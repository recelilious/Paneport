#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the Dock host of src/guest/dockhost with the pinned llvm-mingw (C-0009 section 3,
# docs/design/dock-host.md section 7), as C17 with every warning an error (C-0010 section 3):
#
#   eng/mac/build-dockhost.sh                 dockhost.exe, its variant with the modes --try,
#                                             --second-round and --third-round, its test
#                                             build, the stub client and the unit program of
#                                             tests/win32/dockhost, and the checks
#   eng/mac/build-dockhost.sh --product       dockhost.exe alone and its checks, for the main app
#   eng/mac/build-dockhost.sh --try           the variant with these modes alone and its checks,
#                                             for the device test flavor (dock-host.md section 10);
#                                             together with --product it builds both
#   eng/mac/build-dockhost.sh --check <file>  only the checks of a program that ships
#
# The output goes to $PANEPORT_BUILD_DIR/dockhost/, by default build/dockhost/ in the repository:
# product/dockhost.exe, which the main app bundles; try/dockhost.exe, which the device test flavor
# bundles in its place; and x86_64/ with dockhost.exe, dockhost_try.exe, dockhost_test.exe and dockhost_unit.exe,
# which the runtime cases run, and with a compile_commands.json for eng/mac/check-native-style.sh
# tidy. LLVM_MINGW names llvm-mingw's folder, as
# eng/mac/bootstrap.sh --forks hands it on. The script needs nothing of macOS and also runs in Git
# Bash on Windows and on Linux. Bash 3.2 (C-0010 section 1).

set -euo pipefail

fail() {
    printf 'build-dockhost: %s\n' "$*" >&2
    exit 1
}

# A path as the Windows programs of llvm-mingw read it, on Windows; elsewhere as it is.
native_path() {
    if command -v cygpath > /dev/null 2>&1; then
        cygpath -m "$1"
    else
        printf '%s\n' "$1"
    fi
}

product=false
try=false
all=true
checked=""
while [ $# -gt 0 ]; do
    case $1 in
        --product) product=true all=false ;;
        --try) try=true all=false ;;
        --check)
            checked=${2:?"build-dockhost: --check needs a file"}
            shift
            ;;
        *) fail "unknown option $1." ;;
    esac
    shift
done
[ "$all" = false ] || product=true try=true

[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export line it prints."
repo=$(native_path "$(cd "$(dirname "$0")/../.." && pwd)")
mingw=$(native_path "$LLVM_MINGW")
compiler="$mingw/bin/x86_64-w64-mingw32-clang"
readobj="$mingw/bin/llvm-readobj"
nm="$mingw/bin/llvm-nm"
[ -x "$compiler" ] || [ -x "$compiler.exe" ] ||
    fail "$compiler is missing; LLVM_MINGW does not name an llvm-mingw folder."

build_dir=$(native_path "${PANEPORT_BUILD_DIR:-$repo/build}")
case $build_dir in
    /* | [A-Za-z]:/*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
out="$build_dir/dockhost"
source_dir="$repo/src/guest/dockhost"
test_dir="$repo/tests/win32/dockhost"
checks_dir="$repo/tests/win32/checks"

# The mark that tests/win32/dockhost/test_marker.h leaves in every file of the test implementation.
marker=paneport-dockhost-test-implementation
# Where the program loads. lld's default is 0x140000000, which is the game's
# (docs/design/pseudo-processes.md section 5.2), and the native host keeps up to 320 MiB there.
image_base=0x200000000
game_base=0x140000000
game_size=0x14000000
# What only the device test build holds: the switches of its three modes, the names of the interface
# record's first round (docs/design/dock-interfaces.md section 6), the mark of its reports
# (docs/design/dock-host.md sections 7.5 to 7.7), and a fact and a text of the second and the third
# round.
try_texts=(--try --second-round --third-round --wipe CreateInterface Steam_BGetCallback
    Steam_FreeLastCallback CLIENTENGINE_INTERFACE_VERSION005 "dock-try: " answer-c2
    paneport-second-round e5-seen common/name "Paneport (iPhone)")
# The sources that only the builds with these modes hold.
try_sources=(try report faults object_check candidate round second_round third_round token_id)

# The flags of eng/mac/build-win32-tests.sh, which says why each is there.
cflags=(-std=c17 -O2 -Wall -Wextra -Wpedantic -Werror -Wvla
    -D__USE_MINGW_ANSI_STDIO=0 "-ffile-prefix-map=$repo=." "-ffile-prefix-map=$mingw=llvm-mingw"
    -I "$source_dir")
test_cflags=(-I "$test_dir" -I "$checks_dir" -I "$out/objects")
ldflags=(-Wl,--section-alignment,16384 -Wl,--strip-debug -Wl,--no-insert-timestamp)
program_ldflags=(-municode -Wl,--dynamicbase "-Wl,--image-base=$image_base")
expected_link_warning="ld.lld: warning: /align specified without /driver; image may not run"

# Checks a program that ships and prints what is wrong with it; false when something is:
# - it holds nothing of the test implementation;
# - it has neither the modes --try, --second-round and --third-round nor the candidate port, the
#   rounds of the position tables and the reports of these modes, or, when the second argument is
#   "try", all of them;
# - it is an x86-64 program that keeps off the game's image base and that Windows can move;
# - it imports only kernel32 and the C runtime, and no function with which it could write text,
#   set a variable that a game reads, or start a program, none of which it does, but for the
#   WriteFile of the report in the device test build (C-0007
#   section 5, docs/design/dock-host.md sections 3 and 6);
# - it has a TLS directory, without which Windows never makes the calls of guard.c;
# - it holds no path of this machine (C-0009 section 6).
check_product() {
    local file=$1 variant=${2:-product} name headers imports libraries searched base status=0 local_path forbidden text
    name=$(basename "$file")
    if LC_ALL=C grep -q -a -F -- "$marker" "$file" || LC_ALL=C grep -q -a -F -- pp_stub_ "$file"; then
        echo "build-dockhost: $name holds a test implementation." >&2
        status=1
    fi
    headers=$("$readobj" --file-headers "$file" | tr -d '\r') || return 1
    grep -q 'Machine: IMAGE_FILE_MACHINE_AMD64' <<< "$headers" || {
        echo "build-dockhost: $name is not an x86-64 program." >&2
        status=1
    }
    base=$(awk '$1 == "ImageBase:" { print $2; exit }' <<< "$headers")
    if ! [[ $base =~ ^0x[0-9A-Fa-f]+$ ]]; then
        echo "build-dockhost: could not read the image base of $name." >&2
        status=1
    elif [ "$((base))" -ge "$((game_base))" ] && [ "$((base))" -lt "$((game_base + game_size))" ]; then
        echo "build-dockhost: $name has the image base $base, which belongs to the game." >&2
        status=1
    fi
    if ! grep -q 'IMAGE_DLL_CHARACTERISTICS_DYNAMIC_BASE' <<< "$headers" ||
        grep -q 'IMAGE_FILE_RELOCS_STRIPPED' <<< "$headers" ||
        ! grep -q 'BaseRelocationTableSize: 0x[0-9A-F]*[1-9A-F][0-9A-F]*$' <<< "$headers"; then
        echo "build-dockhost: $name cannot be moved from its image base." >&2
        status=1
    fi
    if ! grep -q 'TLSTableSize: 0x[0-9A-F]*[1-9A-F][0-9A-F]*$' <<< "$headers"; then
        echo "build-dockhost: $name has no TLS directory, so nothing calls its guard." >&2
        status=1
    fi
    imports=$("$readobj" --coff-imports "$file" | tr -d '\r') || return 1
    libraries=$(awk '$1 == "Name:" { print tolower($2) }' <<< "$imports" | sort -u)
    grep -q -x 'kernel32.dll' <<< "$libraries" || {
        echo "build-dockhost: could not read the imports of $name." >&2
        status=1
    }
    if grep -v -x -e 'kernel32.dll' -e 'api-ms-win-crt-[a-z0-9-]*\.dll' <<< "$libraries"; then
        echo "build-dockhost: $name imports more than kernel32 and the C runtime." >&2
        status=1
    fi
    forbidden=$(awk '$1 == "Symbol:" { print $2 }' <<< "$imports" |
        grep -E -e '^(WriteFile(Ex)?|WriteConsole[AW]|OutputDebugString[AW])$' \
            -e '^(SetEnvironment(Variable|Strings)[AW]|_w?putenv(_s)?)$' \
            -e '^(CreateProcess[A-Za-z]*|WinExec|_w?(exec|spawn)[a-z]*|_?w?system)$' || true)
    if [ "$variant" = try ]; then
        forbidden=$(grep -v -x 'WriteFile' <<< "$forbidden" || true)
    fi
    if [ -n "$forbidden" ]; then
        printf 'build-dockhost: %s imports what it must not use: %s\n' "$name" "$forbidden" >&2
        status=1
    fi
    # Callers use this function in conditions, where bash ends nothing at a command that fails, and
    # a search in an empty file finds nothing. So each of these steps has to end the check itself.
    searched=$(mktemp) || {
        echo "build-dockhost: could not make a file to search $name in." >&2
        return 1
    }
    if ! LC_ALL=C tr -d '\000' < "$file" | LC_ALL=C tr '\\' '/' > "$searched" || [ ! -s "$searched" ]; then
        echo "build-dockhost: could not read the text of $name." >&2
        rm -f "$searched"
        return 1
    fi
    # Without its zero bytes, a UTF-16 string of an argument reads as ASCII.
    for text in "${try_texts[@]}"; do
        if LC_ALL=C grep -q -a -F -- "$text" "$searched"; then
            if [ "$variant" != try ]; then
                echo "build-dockhost: $name holds \"$text\" of the device test build." >&2
                status=1
            fi
        elif [ "$variant" = try ]; then
            echo "build-dockhost: $name lacks \"$text\"." >&2
            status=1
        fi
    done
    for local_path in "$repo" "$mingw"; do
        if LC_ALL=C grep -q -a -F -- "$local_path" "$searched"; then
            echo "build-dockhost: $name holds a path of this machine." >&2
            status=1
        fi
    done
    if LC_ALL=C grep -q -a -E -- "/(Users|home|private/var|private/tmp|var/folders|tmp)/" "$searched"; then
        echo "build-dockhost: $name holds the path of a home or temporary folder." >&2
        status=1
    fi
    rm -f "$searched"
    [ "$status" -ne 0 ] || echo "build-dockhost: $variant variant, $name: passes the checks of a program that ships \
(base $base, $(tr '\n' ' ' <<< "$libraries" | sed 's/ $//'))"
    return "$status"
}

# Checks that none of our own objects uses the C runtime's output or a function that writes a file.
# The imports of the finished program cannot tell for the C runtime, because the start-up code of
# the mingw-w64 runtime uses it for reports of its own.
check_objects_are_silent() {
    local object symbols found status=0
    for object in "$@"; do
        symbols=$("$nm" --undefined-only --format=just-symbols "$object" | tr -d '\r') || return 1
        found=$(sed 's/^__imp_//' <<< "$symbols" |
            grep -E -e 'printf|^_?_?f?put(s|c|char|ws|wc|wchar)$|^_?f?write$|^_?w?f?(re)?open(_s)?$|iob_func' \
                -e '^(WriteFile(Ex)?|WriteConsole[AW]|OutputDebugString[AW])$' || true)
        if [ -n "$found" ]; then
            printf 'build-dockhost: %s writes text with %s\n' "$(basename "$object")" "$found" >&2
            status=1
        fi
    done
    return "$status"
}

if [ -n "$checked" ]; then
    [ -f "$checked" ] || fail "$checked does not exist."
    check_product "$checked" || fail "$checked does not pass."
    exit 0
fi

echo "build-dockhost: $("$compiler" --version | head -n 1 | tr -d '\r')"
rm -rf "$out"
mkdir -p "$out/objects" "$out/product" "$out/try" "$out/x86_64"

json_string() {
    local value=$1
    value=${value//\\/\\\\}
    value=${value//\"/\\\"}
    printf '"%s"' "$value"
}

# compile <object> <source> <flag ...> compiles one file and records the command.
database="$out/x86_64/compile_commands.json"
separator="["
compile() {
    local object="$out/objects/$1" source=$2 argument comma=""
    shift 2
    {
        printf '%s\n{\n  "directory": %s,\n  "arguments": [' "$separator" "$(json_string "$repo")"
        for argument in "$compiler" "${cflags[@]}" "$@" -c "$source" -o "$object"; do
            printf '%s%s' "$comma" "$(json_string "$argument")"
            comma=", "
        done
        printf '],\n  "file": %s\n}' "$(json_string "$source")"
    } >> "$database"
    separator=","
    "$compiler" "${cflags[@]}" "$@" -c "$source" -o "$object" ||
        fail "the compile of ${source#"$repo"/} failed."
}

# link <output> <argument ...>: any warning but the one that the 16 KiB alignment always gives
# fails the build.
link() {
    local output=$1 unexpected
    shift
    "$compiler" "${ldflags[@]}" -o "$output" "$@" 2> "$out/objects/link.txt" || {
        cat "$out/objects/link.txt" >&2
        fail "the link of $(basename "$output") failed."
    }
    unexpected=$(tr -d '\r' < "$out/objects/link.txt" | grep -v -x -F -- "$expected_link_warning" || true)
    [ -z "$unexpected" ] || fail "the link of $(basename "$output") printed: $unexpected"
}

# The objects that all builds share: every source but main.c and those of the device test build.
shared=()
for source in "$source_dir"/*.c; do
    name=$(basename "$source" .c)
    case " main candidate_names ${try_sources[*]} " in *" $name "*) continue ;; esac
    compile "$name.o" "$source"
    shared+=("$out/objects/$name.o")
done
if [ "$product" = true ]; then
    compile main.o "$source_dir/main.c"
    link "$out/product/dockhost.exe" "${program_ldflags[@]}" "$out/objects/main.o" "${shared[@]}"
    check_product "$out/product/dockhost.exe" || fail "dockhost.exe must not ship like this."
    check_objects_are_silent "$out/objects/main.o" "${shared[@]}" || fail "dockhost.exe must not ship like this."
fi
if [ "$try" = true ]; then
    # The device test build: the same program with three more modes, without a record too. Of its
    # objects only report.o writes, and only with WriteFile.
    mode=()
    silent=()
    for name in "${try_sources[@]}"; do
        compile "$name.o" "$source_dir/$name.c"
        mode+=("$out/objects/$name.o")
        [ "$name" = report ] || silent+=("$out/objects/$name.o")
    done
    compile candidate_names.o "$source_dir/candidate_names.c"
    compile main_try.o "$source_dir/main.c" -DPANEPORT_DOCK_TRY
    link "$out/try/dockhost.exe" "${program_ldflags[@]}" "$out/objects/main_try.o" "${mode[@]}" \
        "$out/objects/candidate_names.o" "${shared[@]}"
    check_product "$out/try/dockhost.exe" try || fail "the device test build is not right."
    check_objects_are_silent "$out/objects/main_try.o" "${silent[@]}" \
        "$out/objects/candidate_names.o" "${shared[@]}" ||
        fail "the device test build is not right."
    if writes=$(check_objects_are_silent "$out/objects/report.o" 2>&1) ||
        [ "$writes" != "build-dockhost: report.o writes text with WriteFile" ]; then
        fail "report.o has to write with WriteFile and with nothing else: $writes"
    fi
fi
if [ "$all" = false ]; then
    printf '\n]\n' >> "$database"
    exit 0
fi
cp "$out/product/dockhost.exe" "$out/x86_64/dockhost.exe"
cp "$out/try/dockhost.exe" "$out/x86_64/dockhost_try.exe"

# The stub client comes first, because the records of the test build hold its size and hash, and
# the test build holds the libraries themselves.
compile test_output.o "$checks_dir/test_output.c" "${test_cflags[@]}"
compile stub_part.o "$test_dir/stub_part.c" "${test_cflags[@]}"
compile stub_client.o "$test_dir/stub_client.c" "${test_cflags[@]}"
compile stub_session.o "$test_dir/stub_session.c" "${test_cflags[@]}"
compile stub_account.o "$test_dir/stub_account.c" "${test_cflags[@]}"
compile stub_faults.o "$test_dir/stub_faults.c" "${test_cflags[@]}"
compile stub_client_incomplete.o "$test_dir/stub_client.c" "${test_cflags[@]}" -DPP_STUB_INCOMPLETE
link "$out/objects/dock_stub_part.dll" -shared "$out/objects/stub_part.o" \
    "-Wl,--out-implib,$out/objects/libdock_stub_part.a"
for variant in "" _incomplete; do
    link "$out/objects/dock_stub$variant.dll" -shared "$out/objects/stub_client$variant.o" \
        "$out/objects/stub_session.o" "$out/objects/stub_account.o" "$out/objects/stub_faults.o" \
        "$out/objects/test_output.o" "$out/objects/libdock_stub_part.a"
done

# stub_records.h, from the build machine's own SHA-256.
hash_of() {
    if command -v shasum > /dev/null 2>&1; then
        shasum -a 256 < "$1" | cut -d ' ' -f 1
    else
        sha256sum < "$1" | cut -d ' ' -f 1
    fi
}
define_record() {
    local hash
    hash=$(hash_of "$2")
    [ ${#hash} -eq 64 ] || fail "could not hash $2."
    printf '#define %s_SIZE %sU\n' "$1" "$(wc -c < "$2" | tr -d ' ')"
    printf '#define %s_SHA256 {%s}\n' "$1" "$(sed 's/\(..\)/0x\1U, /g; s/, $//' <<< "$hash")"
}
{
    echo "// Generated by eng/mac/build-dockhost.sh."
    define_record PP_STUB "$out/objects/dock_stub.dll"
    define_record PP_STUB_INCOMPLETE "$out/objects/dock_stub_incomplete.dll"
} > "$out/objects/stub_records.h"

compile main_test.o "$source_dir/main.c" "${test_cflags[@]}" -DPANEPORT_DOCKHOST_TEST
compile dockhost_test.o "$test_dir/dockhost_test.c" "${test_cflags[@]}" "--embed-dir=$out/objects"
compile stub_port.o "$test_dir/stub_port.c" "${test_cflags[@]}"
compile stub_names.o "$test_dir/stub_names.c" "${test_cflags[@]}"
compile dockhost_unit.o "$test_dir/dockhost_unit.c" "${test_cflags[@]}"
compile third_unit.o "$test_dir/third_unit.c" "${test_cflags[@]}"
printf '\n]\n' >> "$database"
link "$out/x86_64/dockhost_test.exe" "${program_ldflags[@]}" "$out/objects/main_test.o" \
    "$out/objects/dockhost_test.o" "$out/objects/stub_port.o" "$out/objects/test_output.o" \
    "$out/objects/stub_names.o" "${mode[@]}" "${shared[@]}"
link "$out/x86_64/dockhost_unit.exe" "$out/objects/dockhost_unit.o" "$out/objects/third_unit.o" \
    "$out/objects/test_output.o" "$out/objects/stub_names.o" "${mode[@]}" "${shared[@]}"

# The checks of what ships have to find what they look for: each has to fail on a program that has
# it. The test build holds the test implementation and imports WriteFile, and dockhost_unit.exe has
# lld's own image base.
expect_refusal() {
    local file=$1 reason=$2 output
    if output=$(check_product "$file" 2>&1); then
        fail "the checks of what ships pass $(basename "$file"), so they prove nothing."
    fi
    grep -q -F -- "$reason" <<< "$output" ||
        fail "the checks of what ships refuse $(basename "$file"), but not because it $reason."
}
expect_refusal "$out/x86_64/dockhost_test.exe" "holds a test implementation"
expect_refusal "$out/x86_64/dockhost_test.exe" "imports what it must not use: WriteFile"
expect_refusal "$out/x86_64/dockhost_unit.exe" "which belongs to the game"
expect_refusal "$out/x86_64/dockhost_try.exe" "imports what it must not use: WriteFile"
for text in "${try_texts[@]}"; do
    expect_refusal "$out/x86_64/dockhost_try.exe" "holds \"$text\" of the device test build"
done
if check_product "$out/x86_64/dockhost.exe" try > /dev/null 2>&1; then
    fail "the check of the device test build passes the program that ships, so it proves nothing."
fi
# A tool that fails has to fail the check too, on a program that passes otherwise. Each function
# stands in for the tool in a subshell; the second fails only where the text is made.
if (mktemp() { return 1; }; check_product "$out/x86_64/dockhost.exe") > /dev/null 2>&1; then
    fail "the check of what ships passes without a file to search in."
fi
if (tr() { [ "$1" != '\\' ] && command tr "$@"; }; check_product "$out/x86_64/dockhost.exe") > /dev/null 2>&1; then
    fail "the check of what ships passes without the program's text."
fi
if check_objects_are_silent "$out/objects/test_output.o" 2> /dev/null; then
    fail "the check for text output passes test_output.o, so it proves nothing."
fi
echo "build-dockhost: dockhost.exe, dockhost_try.exe, dockhost_test.exe and dockhost_unit.exe in $out/x86_64"
