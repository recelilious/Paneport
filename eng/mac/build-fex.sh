#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the two modules of the FEX fork in external/Paneport-FEX with the pinned llvm-mingw
# (C-0009 section 3): libarm64ecfex.dll, the ARM64EC module, which Wine loads as its x86-64
# emulator (S4.2.3, docs/design/runtime-macos-harness.md), and libwow64fex.dll, the WoW64 module,
# an ARM64 image which Wine's WoW64 layer loads as its emulator of 32-bit x86 programs (S7.3.2,
# docs/design/runtime-macos-harness.md section 3). Both are Windows modules, so the harness and the iOS app use the same
# files.
#
#   eng/mac/build-fex.sh [--jobs <n>]
#
# The build trees go to $PANEPORT_BUILD_DIR/fex/build and the modules, with their linker maps, to
# $PANEPORT_BUILD_DIR/fex/install, by default under build/ in the repository. Each run starts
# from empty build trees. The fork tools come from eng/mac/bootstrap.sh --forks: CMake,
# Ninja and Python on the PATH, and llvm-mingw's folder in LLVM_MINGW. The script fetches the
# submodules of FEX that the build needs when they are missing. Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-fex: %s\n' "$*"
}

fail() {
    printf 'build-fex: %s\n' "$*" >&2
    exit 1
}

jobs=$(sysctl -n hw.ncpu 2>/dev/null || echo 4)
while [ $# -gt 0 ]; do
    case "$1" in
        --jobs)
            [ $# -ge 2 ] || fail "--jobs needs a number."
            jobs=$2
            shift 2
            ;;
        *) fail "unknown option $1. Usage: eng/mac/build-fex.sh [--jobs <n>]" ;;
    esac
done

[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."
for triple in arm64ec aarch64; do
    [ -x "$LLVM_MINGW/bin/$triple-w64-mingw32-clang" ] ||
        fail "LLVM_MINGW does not name an llvm-mingw folder."
done
source="$repo/external/Paneport-FEX"
[ -f "$source/CMakeLists.txt" ] || fail "the FEX fork is not checked out. Fetch it with: git \
submodule update --init --depth 1 external/Paneport-FEX"

# The submodules that the MinGW build of FEX needs (docs/design/forks.md section 5.3); the
# others stay unfetched.
needed="External/fmt External/xxhash External/range-v3 External/unordered_dense External/rpmalloc Source/Common/cpp-optparse"
# Every run moves them to the commits that the fork records, which does nothing when they are
# there already, so that a folder left by an earlier fork commit is never built.
say "updating FEX's submodules: $needed"
# shellcheck disable=SC2086 # The submodule paths are words of their own.
git -C "$source" submodule update --init --depth 1 -- $needed

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
trees="$build_dir/fex/build"
install="$build_dir/fex/install"

# The checks of the modules below are a script of their own, which build-wine.sh runs too. Its
# SHA-256 is written here, so that the runtime job's cache key, which covers this script,
# follows it: a build that passed an older check must not be restored from the cache.
pe_check="$repo/eng/mac/check-pe-modules.sh"
pe_check_sha256=22cb98cb633109352e152e002c94fd3aa3530550431ed0e8497cfc69e9da1598
[ "$(shasum -a 256 "$pe_check" | cut -d ' ' -f 1)" = "$pe_check_sha256" ] \
    || fail "eng/mac/check-pe-modules.sh has changed: write its new SHA-256 into pe_check_sha256 \
in this script and in eng/mac/build-wine.sh, so that the caches of the fork builds follow it."

rm -rf "$trees" "$install"
mkdir -p "$trees" "$install"

export PATH="$LLVM_MINGW/bin:$PATH"
commit=$(git -C "$source" rev-parse HEAD)
# A checkout at depth 1 holds no tag, so the version names the fork's base and commit
# (docs/design/forks.md section 11).
version="FEX-2610-paneport-${commit:0:12}"
say "FEX fork at $commit, built as $version"
say "$(arm64ec-w64-mingw32-clang --version | head -n 1)"
say "$(cmake --version | head -n 1); ninja $(ninja --version); $(python3 --version)"

# Source paths are mapped to relative ones (C-0009 section 6), as in build-wine.sh, so that no
# __FILE__ names this machine's folders in the module that the app ships.
maps="-ffile-prefix-map=$repo/= -ffile-prefix-map=$LLVM_MINGW=llvm-mingw"

# Builds one module: $1 is its name without .dll, $2 the triple of llvm-mingw, $3 CMake's target.
build_module() {
    local name=$1 triple=$2 target=$3
    local work="$trees/$name" started configured module
    local configure_log="$build_dir/fex/$name-configure.log" build_log="$build_dir/fex/$name-build.log"
    mkdir -p "$work"
    # Sections are aligned to 16 KiB, the page size of Apple silicon, so that no host page holds
    # both code and writable data. The linker map serves the check of docs/design/forks.md
    # section 9.
    started=$(date +%s)
    if ! cmake -S "$source" -B "$work" -G Ninja \
        -DCMAKE_TOOLCHAIN_FILE="$source/Data/CMake/toolchain_mingw.cmake" \
        -DMINGW_TRIPLE="$triple" -DCMAKE_BUILD_TYPE=Release -DENABLE_LTO=False \
        -DENABLE_ASSERTIONS=False -DBUILD_TESTING=False -DENABLE_JEMALLOC_GLIBC_ALLOC=False \
        -DENABLE_CCACHE=False -DTUNE_CPU=none -DTUNE_ARCH=generic \
        -DOVERRIDE_VERSION="$version" -DOVERRIDE_HASH="$commit" \
        -DPython_EXECUTABLE="$(command -v python3)" \
        -DCMAKE_C_FLAGS="$maps" -DCMAKE_CXX_FLAGS="$maps" \
        -DCMAKE_SHARED_LINKER_FLAGS="-Wl,--section-alignment,16384 -Wl,-Map=$install/$name.map" \
        > "$configure_log" 2>&1; then
        tail -n 80 "$configure_log" >&2
        fail "$name: CMake's configuration failed; the end of its output is above."
    fi
    grep -E 'FEX version|FEX commit|Clang version' "$configure_log" || true
    configured=$(date +%s)
    say "$name: configured in $((configured - started)) s"

    if ! cmake --build "$work" --target "$target" --parallel "$jobs" > "$build_log" 2>&1; then
        grep -n -E 'error:' "$build_log" | head -n 40 >&2 || true
        tail -n 60 "$build_log" >&2
        fail "$name: the build failed; its first errors and the end of its output are above."
    fi
    say "$name: built in $(($(date +%s) - configured)) s"

    module=$(find "$work" -name "$name.dll" -type f | head -n 1)
    [ -n "$module" ] || fail "the build made no $name.dll."
    cp "$module" "$install/$name.dll"

    # The paths below a home folder that the module still names, for the log. Our own sources are
    # mapped, so what is left should come from llvm-mingw's prebuilt C++ runtime, which its own
    # release build compiled (docs/design/release-engineering.md section 9.5).
    LC_ALL=C grep -a -o -E '/Users/[A-Za-z0-9_./+-]+' "$install/$name.dll" | sort -u \
        | sed 's/^/build-fex: names the path /' || true
}

# Checks one module's headers: $1 is its name without .dll, $2 the machine type that llvm-readobj
# must report.
readobj="$LLVM_MINGW/bin/llvm-readobj"
check_headers() {
    local name=$1 expected=$2 headers machine alignment
    # The dump is read whole before it is searched, because a pipe into grep -q would end
    # llvm-readobj early under pipefail.
    headers=$("$readobj" --file-headers "$install/$name.dll")
    machine=$(printf '%s\n' "$headers" | sed -n 's/^ *Machine: \([A-Z0-9_]*\).*/\1/p' | head -n 1)
    alignment=$(printf '%s\n' "$headers" | sed -n 's/^ *SectionAlignment: \([0-9]*\).*/\1/p' | head -n 1)
    [ "$machine" = "$expected" ] \
        || fail "$name.dll has the machine type ${machine:-unknown}, not $expected."
    [ "$alignment" = 16384 ] \
        || fail "$name.dll has the section alignment ${alignment:-unknown}, not 16384."
    say "$name.dll: $machine, sections aligned to $alignment bytes, $(wc -c < "$install/$name.dll" | tr -d ' ') bytes"
}

# Checks the input files of a module's link against the runtime review of docs/design/forks.md
# section 9. lld's map names an archive member without its archive, but mingw-w64 names the
# members of its runtime after their library, as in lib64_libmingwex_a-strtod.o, so those show
# which runtime objects the link took. The maps of these modules named none when they were
# first built, so any one fails the build until the review covers its file.
check_link() {
    local name=$1 map="$install/$1.map" inputs runtime
    [ -r "$map" ] || fail "the link wrote no readable map at $map."
    inputs=$(sed -n -E 's/^[0-9A-Fa-f]+ +[0-9A-Fa-f]+ +[0-9]+ +([^ ].*):\([^)]*\)$/\1/p' "$map" \
        | sed 's|.*/||' | sort -u)
    if [ -z "$inputs" ]; then
        say "the map is not in the expected format; its first lines are:" >&2
        head -n 12 "$map" | sed 's/^/build-fex:   /' >&2
        fail "the map at $map names no input file."
    fi
    say "$name: input files in the map: $(printf '%s\n' "$inputs" | sed '/^$/d' | wc -l | tr -d ' ')"
    runtime=$(printf '%s\n' "$inputs" | grep -E '^lib[a-z0-9]*_lib[a-z0-9_]*_a-' || true)
    if [ -n "$runtime" ]; then
        printf '%s\n' "$runtime" | sed 's/^/build-fex:   mingw-w64 runtime object: /' >&2
        fail "$name: the link took objects of mingw-w64's runtime, which the review of docs/design/forks.md section 9 does not cover for this module."
    fi
    say "$name: no object of mingw-w64's runtime"
}

# S4.4.5: a module's code does not name x18 and the module has no TLS directory, since iOS
# zeroes x18 and FEX takes the TEB from the thread's TSD and from its own thread state
# (docs/design/runtime-ios.md section 6). The two functions that are allowed belong to the
# libc++abi that llvm-mingw ships built: they hold the state of a thrown C++ exception in a
# thread_local variable, and run only when code throws. The module gives that variable no TLS
# directory on any system, so a throw ends the process with or without x18. The symbols named
# after the module's name are allowed for that module too.
check_code() {
    local name=$1 symbol
    shift
    local allowed=(--allow "$name.dll:__cxa_get_globals" --allow "$name.dll:__cxa_get_globals_fast")
    for symbol in "$@"; do
        allowed+=(--allow "$name.dll:$symbol")
    done
    "$pe_check" "${allowed[@]}" "$install/$name.dll" \
        || fail "$name.dll failed the checks of eng/mac/check-pe-modules.sh; see above."
}

# --- The ARM64EC module -----------------------------------------------------------------------

# Each module is checked before the next is built, so that a failed build leaves no module that
# no check has seen.
build_module libarm64ecfex arm64ec-w64-mingw32 arm64ecfex
# llvm-readobj reports an ARM64EC module as IMAGE_FILE_MACHINE_ARM64EC, and the CHPE metadata
# of its load configuration describes its ARM64EC code.
check_headers libarm64ecfex IMAGE_FILE_MACHINE_ARM64EC
load_config=$("$readobj" --coff-load-config "$install/libarm64ecfex.dll")
[[ $load_config =~ CHPEMetadata(Pointer)?:\ 0x0*[1-9A-Fa-f] ]] \
    || fail "libarm64ecfex.dll has no CHPE metadata, so it is not an ARM64EC module."
check_link libarm64ecfex
check_code libarm64ecfex

# --- The WoW64 module -------------------------------------------------------------------------

build_module libwow64fex aarch64-w64-mingw32 wow64fex
check_headers libwow64fex IMAGE_FILE_MACHINE_ARM64

# The functions that Wine's WoW64 layer calls in its emulator (dlls/wow64/syscall.c of the Wine
# fork). It calls those of the first line without a check, so a missing one would be a call
# through a null pointer; a missing one of the others would leave the module without a notice
# that it needs, such as that code changed.
wow64_exports="BTCpuGetBopCode BTCpuGetContext BTCpuProcessInit BTCpuResetToConsistentState BTCpuSetContext BTCpuSimulate __wine_get_unix_opcode
BTCpuFlushInstructionCache2 BTCpuFlushInstructionCacheHeavy BTCpuIsProcessorFeaturePresent BTCpuNotifyMapViewOfSection
BTCpuNotifyMemoryAlloc BTCpuNotifyMemoryDirty BTCpuNotifyMemoryFree BTCpuNotifyMemoryProtect BTCpuNotifyProcessExecuteFlagsChange
BTCpuNotifyReadFile BTCpuNotifyUnmapViewOfSection BTCpuProcessTerm BTCpuThreadInit BTCpuThreadTerm
BTCpuUpdateProcessorInformation"
exports=$("$readobj" --coff-exports "$install/libwow64fex.dll" | sed -n 's/^ *Name: //p')
for name in $wow64_exports; do
    grep -qxF -- "$name" <<< "$exports" || fail "libwow64fex.dll does not export $name, which Wine's WoW64 layer calls."
done
say "libwow64fex.dll exports the $(wc -w <<< "$wow64_exports" | tr -d ' ') functions that Wine's WoW64 layer calls"
check_link libwow64fex
# In the ARM64 module, libunwind's unw_getcontext stores x18 with every other register, and
# nothing reads it back.
check_code libwow64fex unw_getcontext
say "ready"
