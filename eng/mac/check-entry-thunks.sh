#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks that the ARM64EC entry thunks of C++ modules pass the arguments of an x86-64 program on
# as they came (docs/design/graphics-dxmt.md section 4).
#
#   eng/mac/check-entry-thunks.sh <module, object file or folder>...
#   eng/mac/check-entry-thunks.sh --self-test
#
# x86-64 code enters a native function through an entry thunk, and all functions with one
# signature share one, whose name is made of that signature. clang 23.1.5 gives the thunk of a
# function that returns a C++ object of a single pointer in memory, such as a smart pointer with a
# destructor, the name of the thunk of a function that returns a plain pointer or number. The two
# differ: the first takes the address for the result out of the first argument and moves every
# other argument up by one. The linker keeps one of them for both kinds of function, so a call
# from an x86-64 program can reach a function with its arguments shifted. A class that is marked
# [[clang::trivial_abi]] is returned in a register and makes no such thunk.
#
# A thunk of the first kind copies x0, the address for the result, to x8 before it calls the
# function. This script disassembles every thunk that returns an integer or a pointer by its name,
# and fails on one that does so. It reads object files too, because a wrong thunk in one of them is
# only harmless as long as the linker happens to take another. A folder stands for the modules and
# object files anywhere in it. Every finding is printed, and the script exits with 1 when there is
# one, or when it finds no thunk at all. --self-test compiles both kinds of function with the pinned
# llvm-mingw, in the folder entry-thunks of the build folder, and passes only if the check fails on
# the one and passes the other. The tools are those of LLVM_MINGW, from eng/mac/bootstrap.sh
# --forks. Bash 3.2 (C-0010 section 1).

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
compiler="$LLVM_MINGW/bin/arm64ec-w64-mingw32-clang++"
[ -x "$objdump" ] || fail "LLVM_MINGW does not name an llvm-mingw folder: $objdump is missing."

# Prints "thunk" for each entry thunk of a file that returns an integer or a pointer, and
# "shifts <name>" for each of them that is of the other kind. In an object file a thunk lies in a
# section of its own, and llvm-objdump prints its name beside that of the section with
# --show-all-symbols only.
read_thunks() {
    "$objdump" -d --show-all-symbols --no-show-raw-insn "$1" | LC_ALL=C awk '
        { sub(/\r$/, "") }
        /^[0-9a-f]+ <.*>:$/ {
            symbol = $0
            sub(/^[0-9a-f]+ </, "", symbol)
            sub(/>:$/, "", symbol)
            if (!names) before_call = 0
            names = 1
            if (index(symbol, "$ientry_thunk$cdecl$i8$") == 1) {
                before_call = 1
                name = symbol
                print "thunk"
            }
            next
        }
        { names = 0 }
        before_call {
            text = $0
            sub(/^[ \t]*[0-9a-f]+:[ \t]*/, "", text)
            gsub(/[ \t]+/, " ", text)
            if (text ~ /^blr x9/) before_call = 0
            else if (text ~ /^mov x8, x0/) print "shifts " name
        }'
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

# Checks the files, prints the findings and a line of figures; returns 1 when there is a finding.
check_files() {
    local path file lines count name list thunks=0 files=0 findings=0
    for path in "$@"; do
        [ -e "$path" ] || fail "$path does not exist."
    done
    list=$(list_files "$@")
    [ -n "$list" ] || fail "there is no module and no object file in $*."
    while IFS= read -r file; do
        lines=$(read_thunks "$file") || fail "llvm-objdump failed on $file."
        files=$((files + 1))
        count=$(grep -c '^thunk$' <<< "$lines" || true)
        thunks=$((thunks + count))
        while read -r _ name; do
            [ -n "$name" ] || continue
            findings=$((findings + 1))
            say "${file##*/}: $name moves the arguments up by one" >&2
        done <<< "$(grep '^shifts ' <<< "$lines" || true)"
    done <<< "$list"
    say "$thunks entry thunks in $files files, $findings of them wrong"
    [ "$thunks" -gt 0 ] || fail "no entry thunk was found: the files are not ARM64EC, or \
llvm-objdump changed its output."
    [ "$findings" -eq 0 ]
}

self_test() {
    local folder output status
    [ -x "$compiler" ] || fail "LLVM_MINGW does not name an llvm-mingw folder: $compiler is missing."
    folder="${PANEPORT_BUILD_DIR:-$repo/build}/entry-thunks"
    mkdir -p "$folder"
    # A function that returns an object with a destructor beside a plain one of the same three
    # arguments, as in a COM library. ATTRIBUTE marks the class or is empty.
    cat > "$folder/planted.cpp" << 'SOURCE'
struct ATTRIBUTE Owner {
    void *object;
    explicit Owner(void *given);
    ~Owner();
};
Owner make(void *first, void *second, void *third) { return Owner(first ? second : third); }
int plain(int *first, int *second, int *third) { return *first + *second + *third; }
SOURCE
    "$compiler" -O2 -c '-DATTRIBUTE=' -o "$folder/wrong.o" "$folder/planted.cpp" \
        || fail "the self-test could not compile."
    "$compiler" -O2 -c '-DATTRIBUTE=[[clang::trivial_abi]]' -o "$folder/right.o" \
        "$folder/planted.cpp" || fail "the self-test could not compile."

    status=0
    # shellcheck disable=SC2016 # The dollar signs belong to the name of the thunk.
    output=$(check_files "$folder/wrong.o" 2>&1) || status=$?
    if [ "$status" -eq 0 ] \
        || ! grep -qF 'wrong.o: $ientry_thunk$cdecl$i8$i8i8i8 moves the arguments' <<< "$output"; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check did not name the planted thunk. If a newer llvm-mingw gives it a \
name of its own, this check has nothing left to find."
    fi
    status=0
    output=$(check_files "$folder/right.o" 2>&1) || status=$?
    if [ "$status" -ne 0 ]; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check failed on a class that is returned in a register."
    fi
    say "self-test: the planted thunk was named, and the marked class passed"
}

[ $# -gt 0 ] || fail "name at least one module, object file or folder."
if [ "$1" = --self-test ]; then
    [ $# -eq 1 ] || fail "--self-test takes no other argument."
    self_test
    exit 0
fi
check_files "$@"
