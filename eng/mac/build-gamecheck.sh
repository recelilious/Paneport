#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the check program of src/guest/gamecheck with the pinned llvm-mingw (C-0009 section 3), as
# C17 with every warning an error (C-0010 section 3):
#
#   eng/mac/build-gamecheck.sh                 gamecheck.exe and gamecheck_test.exe, which adds the
#                                              modes of tests/win32/gamecheck, and the checks
#   eng/mac/build-gamecheck.sh --product       gamecheck.exe alone and its checks, for the app
#   eng/mac/build-gamecheck.sh --check <file>  only the checks of a program that ships
#
# The output goes to $PANEPORT_BUILD_DIR/gamecheck/, by default build/gamecheck/ in the repository:
# product/gamecheck.exe, and x86_64/ with both programs and with a compile_commands.json for
# eng/mac/check-native-style.sh tidy. LLVM_MINGW names llvm-mingw's folder, as
# eng/mac/bootstrap.sh --forks hands it on. The script needs nothing of macOS and also runs in Git
# Bash on Windows and on Linux. It never starts a program that it built. Bash 3.2 (C-0010 section 1).

set -euo pipefail

fail() {
    printf 'build-gamecheck: %s\n' "$*" >&2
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

all=true
checked=""
while [ $# -gt 0 ]; do
    case $1 in
        --product) all=false ;;
        --check)
            checked=${2:?"build-gamecheck: --check needs a file"}
            shift
            ;;
        *) fail "unknown option $1." ;;
    esac
    shift
done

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
out="$build_dir/gamecheck"
source_dir="$repo/src/guest/gamecheck"
test_dir="$repo/tests/win32/gamecheck"

# What only the test program holds: the mark of tests/win32/gamecheck/gamecheck_test.h and the
# switches of its modes.
test_texts=(paneport-gamecheck-test-implementation --picture --layout --parts --self-test --unseen --window
    --shapes --lit --idle --tone)
# The program is the title of its session, so it loads where a game does: at lld's default.
image_base=0x140000000
# The libraries that it may import beside the C runtime.
imported=(kernel32.dll user32.dll d3d11.dll d3dcompiler_47.dll ole32.dll)

# The flags of eng/mac/build-win32-tests.sh, which says why each is there.
cflags=(-std=c17 -O2 -Wall -Wextra -Wpedantic -Werror -Wvla
    -D__USE_MINGW_ANSI_STDIO=0 "-ffile-prefix-map=$repo=." "-ffile-prefix-map=$mingw=llvm-mingw"
    -I "$source_dir")
ldflags=(-Wl,--section-alignment,16384 -Wl,--strip-debug -Wl,--no-insert-timestamp
    -Wl,--dynamicbase "-Wl,--image-base=$image_base")
libraries=(-ld3d11 -ld3dcompiler_47 -ldxguid -luser32 -lole32)
expected_link_warning="ld.lld: warning: /align specified without /driver; image may not run"

# Checks a program that ships and prints what is wrong with it; false when something is:
# - it holds nothing of the test program;
# - it is an x86-64 program that loads where a game does and that Windows can move;
# - it imports only the libraries above and the C runtime, and no function with which it could set a
#   variable or start a program;
# - it holds no path of this machine (C-0009 section 6).
check_product() {
    local file=$1 name headers imports libraries searched base status=0 local_path forbidden text allowed
    name=$(basename "$file")
    headers=$("$readobj" --file-headers "$file" | tr -d '\r') || return 1
    grep -q 'Machine: IMAGE_FILE_MACHINE_AMD64' <<< "$headers" || {
        echo "build-gamecheck: $name is not an x86-64 program." >&2
        status=1
    }
    base=$(awk '$1 == "ImageBase:" { print $2; exit }' <<< "$headers")
    if ! [[ $base =~ ^0x[0-9A-Fa-f]+$ ]] || [ "$((base))" -ne "$((image_base))" ]; then
        echo "build-gamecheck: $name has the image base $base, not $image_base." >&2
        status=1
    fi
    if ! grep -q 'IMAGE_DLL_CHARACTERISTICS_DYNAMIC_BASE' <<< "$headers" ||
        grep -q 'IMAGE_FILE_RELOCS_STRIPPED' <<< "$headers" ||
        ! grep -q 'BaseRelocationTableSize: 0x[0-9A-F]*[1-9A-F][0-9A-F]*$' <<< "$headers"; then
        echo "build-gamecheck: $name cannot be moved from its image base." >&2
        status=1
    fi
    imports=$("$readobj" --coff-imports "$file" | tr -d '\r') || return 1
    libraries=$(awk '$1 == "Name:" { print tolower($2) }' <<< "$imports" | sort -u)
    grep -q -x 'kernel32.dll' <<< "$libraries" || {
        echo "build-gamecheck: could not read the imports of $name." >&2
        status=1
    }
    allowed=$(printf '%s\n' "${imported[@]}")
    if grep -v -x -F -- "$allowed" <<< "$libraries" | grep -v -x 'api-ms-win-crt-[a-z0-9-]*\.dll'; then
        echo "build-gamecheck: $name imports more than it may." >&2
        status=1
    fi
    forbidden=$(awk '$1 == "Symbol:" { print $2 }' <<< "$imports" |
        grep -E -e '^(SetEnvironment(Variable|Strings)[AW]|_w?putenv(_s)?)$' \
            -e '^(CreateProcess[A-Za-z]*|WinExec|_w?(exec|spawn)[a-z]*|_?w?system)$' || true)
    if [ -n "$forbidden" ]; then
        printf 'build-gamecheck: %s imports what it must not use: %s\n' "$name" "$forbidden" >&2
        status=1
    fi
    # Callers use this function in conditions, where bash ends nothing at a command that fails, and
    # a search in an empty file finds nothing. So each of these steps has to end the check itself.
    searched=$(mktemp) || {
        echo "build-gamecheck: could not make a file to search $name in." >&2
        return 1
    }
    if ! LC_ALL=C tr -d '\000' < "$file" | LC_ALL=C tr '\\' '/' > "$searched" || [ ! -s "$searched" ]; then
        echo "build-gamecheck: could not read the text of $name." >&2
        rm -f "$searched"
        return 1
    fi
    # Without its zero bytes, a UTF-16 string reads as ASCII.
    for text in "${test_texts[@]}"; do
        if LC_ALL=C grep -q -a -F -- "$text" "$searched"; then
            echo "build-gamecheck: $name holds \"$text\" of the test program." >&2
            status=1
        fi
    done
    for local_path in "$repo" "$mingw"; do
        if LC_ALL=C grep -q -a -F -- "$local_path" "$searched"; then
            echo "build-gamecheck: $name holds a path of this machine." >&2
            status=1
        fi
    done
    if LC_ALL=C grep -q -a -E -- "/(Users|home|private/var|private/tmp|var/folders|tmp)/" "$searched"; then
        echo "build-gamecheck: $name holds the path of a home or temporary folder." >&2
        status=1
    fi
    rm -f "$searched"
    [ "$status" -ne 0 ] || echo "build-gamecheck: $name passes the checks of a program that ships \
(base $base, $(tr '\n' ' ' <<< "$libraries" | sed 's/ $//'))"
    return "$status"
}

# Checks that none of our own objects opens a file: the program lies in the app bundle and writes
# none. The imports of the finished program cannot tell, because the start-up code of the mingw-w64
# runtime has imports of its own.
check_objects_open_no_file() {
    local object symbols found status=0
    for object in "$@"; do
        symbols=$("$nm" --undefined-only --format=just-symbols "$object" | tr -d '\r') || return 1
        found=$(sed 's/^__imp_//' <<< "$symbols" |
            grep -E -e '^_?w?f?(re)?open(_s)?$' -e '^CreateFile(Mapping)?[AW2]?$' || true)
        if [ -n "$found" ]; then
            printf 'build-gamecheck: %s opens a file with %s\n' "$(basename "$object")" "$found" >&2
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

echo "build-gamecheck: $("$compiler" --version | head -n 1 | tr -d '\r')"
rm -rf "$out"
mkdir -p "$out/objects" "$out/product" "$out/x86_64"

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

# link <output> <object ...>: any warning but the one that the 16 KiB alignment always gives fails
# the build.
link() {
    local output=$1 unexpected
    shift
    "$compiler" "${ldflags[@]}" -o "$output" "$@" "${libraries[@]}" 2> "$out/objects/link.txt" || {
        cat "$out/objects/link.txt" >&2
        fail "the link of $(basename "$output") failed."
    }
    unexpected=$(tr -d '\r' < "$out/objects/link.txt" | grep -v -x -F -- "$expected_link_warning" || true)
    [ -z "$unexpected" ] || fail "the link of $(basename "$output") printed: $unexpected"
}

# The objects that both programs share: every source but main.c.
shared=()
for source in "$source_dir"/*.c; do
    name=$(basename "$source" .c)
    [ "$name" != main ] || continue
    compile "$name.o" "$source"
    shared+=("$out/objects/$name.o")
done
compile main.o "$source_dir/main.c"
link "$out/product/gamecheck.exe" "$out/objects/main.o" "${shared[@]}"
check_product "$out/product/gamecheck.exe" || fail "gamecheck.exe must not ship like this."
check_objects_open_no_file "$out/objects/main.o" "${shared[@]}" || fail "gamecheck.exe must not ship like this."
if [ "$all" = false ]; then
    printf '\n]\n' >> "$database"
    exit 0
fi
cp "$out/product/gamecheck.exe" "$out/x86_64/gamecheck.exe"

compile main_test.o "$source_dir/main.c" -I "$test_dir" -DPANEPORT_GAMECHECK_TEST
tests=()
for source in "$test_dir"/*.c; do
    name=$(basename "$source" .c)
    compile "$name.o" "$source" -I "$test_dir"
    tests+=("$out/objects/$name.o")
done
printf '\n]\n' >> "$database"
link "$out/x86_64/gamecheck_test.exe" "$out/objects/main_test.o" "${tests[@]}" "${shared[@]}"

# The checks of what ships have to find what they look for: each has to fail on a program that has
# it.
expect_refusal() {
    local file=$1 reason=$2 output
    if output=$(check_product "$file" 2>&1); then
        fail "the checks of what ships pass $(basename "$file"), so they prove nothing."
    fi
    grep -q -F -- "$reason" <<< "$output" ||
        fail "the checks of what ships refuse $(basename "$file"), but not because it $reason."
}
for text in "${test_texts[@]}"; do
    expect_refusal "$out/x86_64/gamecheck_test.exe" "holds \"$text\" of the test program"
done
# A tool that fails has to fail the check too, on a program that passes otherwise. Each function
# stands in for the tool in a subshell; the second fails only where the text is made.
if (mktemp() { return 1; }; check_product "$out/x86_64/gamecheck.exe") > /dev/null 2>&1; then
    fail "the check of what ships passes without a file to search in."
fi
if (tr() { [ "$1" != '\\' ] && command tr "$@"; }; check_product "$out/x86_64/gamecheck.exe") > /dev/null 2>&1; then
    fail "the check of what ships passes without the program's text."
fi
if (imported=(kernel32.dll); check_product "$out/x86_64/gamecheck.exe") > /dev/null 2>&1; then
    fail "the check of what ships passes a library that it may not import."
fi
if check_objects_open_no_file "$out/objects/gamecheck_test.o" 2> /dev/null; then
    fail "the check for files passes gamecheck_test.o, so it proves nothing."
fi
echo "build-gamecheck: gamecheck.exe and gamecheck_test.exe in $out/x86_64"
