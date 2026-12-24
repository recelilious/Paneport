#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks that the ARM64EC thunks of C++ modules pass on the arguments of a call as they came
# (docs/design/graphics-dxmt.md section 4).
#
#   eng/mac/check-entry-thunks.sh [--allow <thunk>]... <module, object file or folder>...
#   eng/mac/check-entry-thunks.sh --self-test
#
# x86-64 code enters a native function through an entry thunk, and leaves native code through an
# exit thunk. All functions of one signature share one, whose name is made of that signature, and
# the linker keeps one for each name. clang 23.1.5 gives some signatures one name although their
# thunks differ. The worst case is a function that returns a C++ object of a single pointer in
# memory, such as a smart pointer with a destructor: its thunk has the name of that of a function
# that returns a plain pointer or number, but takes the address for the result out of the first
# argument and moves every other argument up by one. A class that is marked [[clang::trivial_abi]]
# is returned in a register and makes no such thunk.
#
# The checks:
#
#   1. No thunk whose name says that it returns an integer or a pointer passes the address for a
#      result, that is, copies x0 to x8 before the call in an entry thunk, or x8 to x0 in an exit
#      thunk. This finds a wrong thunk also where the compiler met both kinds of function in one
#      file and kept one thunk.
#   2. No two object files hold one name with different code, whichever the linker would take.
#      --allow leaves out one name, for functions that no x86-64 program calls.
#   3. Every module has an entry thunk, and the object files together have a thunk, or their
#      names are gone and nothing was checked.
#
# An object file that was compiled with -marm64x is ARM64 code outside and holds a whole ARM64EC
# object file in its section .obj.arm64ec, which llvm-objdump does not disassemble. The script
# takes that one out with llvm-objcopy, into the folder entry-thunks of the build folder, and
# reads it in place of the outer one.
#
# A folder stands for the modules (.dll) and object files (.obj and .o) anywhere in it. Every
# finding is printed, and the script exits with 1 when there is one. --self-test compiles planted
# functions with the pinned llvm-mingw and -marm64x, as DXMT is built, in the same folder, and
# passes only if each check finds its fault and the marked class passes. The tools are those of
# LLVM_MINGW, from eng/mac/bootstrap.sh --forks. Bash 3.2 (C-0010 section 1).

set -euo pipefail
repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'check-entry-thunks: %s\n' "$*"
}

fail() {
    printf 'check-entry-thunks: %s\n' "$*" >&2
    exit 1
}

[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."
objdump="$LLVM_MINGW/bin/llvm-objdump"
objcopy="$LLVM_MINGW/bin/llvm-objcopy"
[ -x "$objdump" ] && [ -x "$objcopy" ] \
    || fail "LLVM_MINGW does not name an llvm-mingw folder: $objdump or $objcopy is missing."
scratch="${PANEPORT_BUILD_DIR:-$repo/build}/entry-thunks"
mkdir -p "$scratch"
scratch=$(cd "$scratch" && pwd)

# Prints one line for each thunk of the file $1: its name, the file, whether it passes the address
# for a result, and its code without the addresses of the instructions, each after a tab. In an
# object file a thunk lies in a section of its own, and llvm-objdump prints its name beside that of
# the section with --show-all-symbols only.
read_thunks() {
    local code=$1 sections
    sections=$("$objdump" -h "$1") || return 1
    case $sections in
        *' .obj.arm64ec '*)
            code="$scratch/inner.obj"
            "$objcopy" --dump-section ".obj.arm64ec=$code" "$1" "$scratch/outer.obj" || return 1
            ;;
    esac
    "$objdump" -d -r --show-all-symbols --no-show-raw-insn "$code" \
        | LC_ALL=C awk -v file="${1##*/}" '
        function finish() {
            if (name != "") printf "%s\t%s\t%s\t%s\n", name, file, result ? "result" : "-", code
            name = ""
        }
        { sub(/\r$/, "") }
        /^[0-9a-f]+ <.*>:$/ {
            symbol = $0
            sub(/^[0-9a-f]+ </, "", symbol)
            sub(/>:$/, "", symbol)
            if (!names) finish()
            names = 1
            if (symbol ~ /^\$i(entry|exit)_thunk\$/) {
                name = symbol
                code = ""
                result = called = 0
            }
            next
        }
        { names = 0 }
        /^Disassembly of section / { finish() }
        name != "" && NF {
            text = $0
            sub(/^[ \t]*[0-9a-f]+:[ \t]*/, "", text)
            sub(/[ \t]*<.*>$/, "", text)
            gsub(/[ \t]+/, " ", text)
            code = code text ";"
            if (text ~ /^blr /) called = 1
            if (!called && text ~ (name ~ /^\$ientry/ ? "^mov x8, x0$" : "^mov x0, x8$")) result = 1
        }
        END { finish() }'
}

# The files that the arguments stand for, one on each line.
list_files() {
    local path
    for path in "$@"; do
        if [ -d "$path" ]; then
            find "$path" -type f \( -name '*.dll' -o -name '*.obj' -o -name '*.o' \)
        else
            printf '%s\n' "$path"
        fi
    done | LC_ALL=C sort
}

# Checks the files with the allowed names in $1, one on each line. Prints the findings and a line
# of figures, and returns 1 when there is a finding.
check_files() {
    local allowed=$1 path file lines list objects="" findings="" modules=0 count=0
    shift
    for path in "$@"; do
        [ -e "$path" ] || fail "$path does not exist."
    done
    list=$(list_files "$@")
    [ -n "$list" ] || fail "there is no module and no object file in $*."
    while IFS= read -r file; do
        lines=$(read_thunks "$file") || fail "llvm-objdump failed on $file."
        count=$((count + 1))
        findings+=$(LC_ALL=C awk -F '\t' '
            $1 ~ /^\$i(entry|exit)_thunk\$cdecl\$i8\$/ && $3 == "result" {
                printf "%s: %s moves the arguments up by one\n", $2, $1
            }' <<< "$lines")$'\n'
        case $file in
            *.dll)
                modules=$((modules + 1))
                case $lines in
                    *"\$ientry_thunk\$"*) ;;
                    *) findings+="${file##*/}: no entry thunk has a name, so nothing was checked"$'\n' ;;
                esac
                ;;
            *) [ -z "$lines" ] || objects+="$lines"$'\n' ;;
        esac
    done <<< "$list"
    findings+=$(LC_ALL=C awk -F '\t' '
        NR == FNR { allowed[$0] = 1; next }
        $1 == "" || $1 in allowed { next }
        !($1 in code) { code[$1] = $4; first[$1] = $2; next }
        code[$1] != $4 && !(($1, $4) in told) {
            told[$1, $4] = 1
            printf "%s has other code in %s than in %s\n", $1, $2, first[$1]
        }' <(printf '%s\n' "$allowed") <(printf '%s' "$objects"))
    [ -n "$objects" ] || [ "$modules" -eq "$count" ] \
        || findings+=$'\n'"no thunk has a name in the object files, so nothing was checked in them"
    findings=$(LC_ALL=C sed '/^$/d' <<< "$findings")
    [ -z "$findings" ] || while IFS= read -r file; do say "$file" >&2; done <<< "$findings"
    say "$count files, $modules of them modules, with $(cut -f 1 <<< "$objects" | LC_ALL=C sort -u \
        | grep -c . || true) names of thunks in the object files"
    [ -z "$findings" ]
}

self_test() {
    local folder=$scratch compiler native output
    compiler="$LLVM_MINGW/bin/arm64ec-w64-mingw32-clang++"
    native="$LLVM_MINGW/bin/aarch64-w64-mingw32-clang++"
    [ -x "$compiler" ] && [ -x "$native" ] \
        || fail "LLVM_MINGW does not name an llvm-mingw folder: $compiler or $native is missing."
    # A function that returns an object with a destructor beside a plain one of the same three
    # arguments, as in a COM library, the two kinds of an object of two pointers, and a call of
    # another module's function that returns an object with a destructor. ATTRIBUTE marks the
    # class or is empty, and PART chooses what a file holds.
    cat > "$folder/planted.cpp" << 'SOURCE'
struct ATTRIBUTE Owner {
    void *object;
    explicit Owner(void *given);
    ~Owner();
};
struct Range {
    void *first;
    void *last;
};
struct OwnedRange : Range {
    OwnedRange(void *given_first, void *given_last);
    ~OwnedRange();
};
#if PART == 1
Owner make(void *first, void *second, void *third) { return Owner(first ? second : third); }
int plain(int *first, int *second, int *third) { return *first + *second + *third; }
#elif PART == 2
Range range(void *first, void *second) { return {second, first}; }
#elif PART == 3
OwnedRange owned_range(void *first, void *second) { return OwnedRange(second, first); }
#elif PART == 4
Owner (*outside)(void *first, void *second, void *third);
void *call_outside(void *first) { return outside(first, first, first).object; }
#endif
SOURCE
    plant() {
        "$1" ${5:+"$5"} -O2 -c "-DATTRIBUTE=$2" "-DPART=$3" -o "$folder/$4" "$folder/planted.cpp" \
            || fail "the self-test could not compile."
    }
    # Runs the check on the files after $1, the finding that it wants, and $2, the allowed name.
    must_find() {
        local wanted=$1 allowed=$2
        shift 2
        if output=$(cd "$folder" && check_files "$allowed" "$@" 2>&1) \
            || ! grep -qF -e "$wanted" <<< "$output"; then
            printf '%s\n' "$output" >&2
            fail "self-test: the check did not say: $wanted. If a newer llvm-mingw names its thunks \
apart, this part has nothing left to find."
        fi
    }
    must_pass() {
        local allowed=$1
        shift
        output=$(cd "$folder" && check_files "$allowed" "$@" 2>&1) || {
            printf '%s\n' "$output" >&2
            fail "self-test: the check failed on $*, which are right."
        }
    }
    plant "$compiler" '' 1 wrong.o -marm64x
    plant "$compiler" '' 1 wrong_plain.o
    plant "$compiler" '' 4 wrong_call.o -marm64x
    plant "$compiler" '[[clang::trivial_abi]]' 1 right.o -marm64x
    plant "$compiler" '[[clang::trivial_abi]]' 4 right_call.o -marm64x
    plant "$compiler" '' 2 range.o -marm64x
    plant "$compiler" '' 3 owned.o -marm64x
    plant "$native" '' 2 nameless.dll
    plant "$native" '' 2 nameless.o
    # shellcheck disable=SC2016 # The dollar signs belong to the names of the thunks.
    {
        must_find 'wrong.o: $ientry_thunk$cdecl$i8$i8i8i8 moves the arguments up by one' '' wrong.o
        must_find 'wrong_plain.o: $ientry_thunk$cdecl$i8$i8i8i8 moves the arguments up by one' '' \
            wrong_plain.o
        must_find 'wrong_call.o: $iexit_thunk$cdecl$i8$i8i8i8 moves the arguments up by one' '' \
            wrong_call.o
        must_find '$ientry_thunk$cdecl$m16$i8i8 has other code in range.o than in owned.o' '' \
            range.o owned.o
        must_pass '$ientry_thunk$cdecl$m16$i8i8' range.o owned.o
    }
    must_find 'nameless.dll: no entry thunk has a name' '' nameless.dll right.o
    must_find 'no thunk has a name in the object files' '' nameless.o
    must_pass '' right.o right_call.o range.o nameless.o
    say "self-test: each planted fault was named, and the right files passed"
}

allowed=""
while [ "${1:-}" = --allow ]; do
    [ $# -ge 2 ] || fail "--allow needs the name of a thunk."
    allowed+="$2"$'\n'
    shift 2
done
[ $# -gt 0 ] || fail "name at least one module, object file or folder."
if [ "$1" = --self-test ]; then
    [ $# -eq 1 ] && [ -z "$allowed" ] || fail "--self-test takes no other argument."
    self_test
    exit 0
fi
check_files "$allowed" "$@"
