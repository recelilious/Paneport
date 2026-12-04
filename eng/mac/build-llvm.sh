#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the static libraries of LLVM 15 that DXMT's shader converter links, with their headers,
# for arm64 macOS (the harness) and for iOS devices (the app), from LLVM's source release that
# eng/toolchain.json pins as llvm-15 (S5.2.1, docs/design/graphics-dxmt.md).
#
#   eng/mac/build-llvm.sh [--platform macos|ios|all] [--jobs <n>]
#
# The libraries and headers go to $PANEPORT_BUILD_DIR/llvm/install/<platform>, by default under
# build/ in the repository. The iOS build needs the llvm-tblgen of the macOS build, which is
# built first when it is missing. Each build starts from an empty build tree. CMake and Ninja
# come from eng/mac/bootstrap.sh --forks. Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-llvm: %s\n' "$*"
}

fail() {
    printf 'build-llvm: %s\n' "$*" >&2
    exit 1
}

jobs=$(sysctl -n hw.ncpu 2>/dev/null || echo 4)
platforms="macos ios"
usage="Usage: eng/mac/build-llvm.sh [--platform macos|ios|all] [--jobs <n>]"
while [ $# -gt 0 ]; do
    case "$1" in
        --jobs)
            [ $# -ge 2 ] || fail "--jobs needs a number."
            jobs=$2
            shift 2
            ;;
        --platform)
            [ $# -ge 2 ] || fail "--platform needs a value. $usage"
            case "$2" in
                macos|ios) platforms=$2 ;;
                all) platforms="macos ios" ;;
                *) fail "unknown platform $2. $usage" ;;
            esac
            shift 2
            ;;
        *) fail "unknown option $1. $usage" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail "this script builds for Apple platforms and needs macOS."
build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
root="$build_dir/llvm"
install="$root/install"
mkdir -p "$root" "$install"

pin() {
    plutil -extract "tools.llvm-15.$1" raw -o - "$repo/eng/toolchain.json" \
        || fail "eng/toolchain.json has no $1 for llvm-15."
}
version=$(pin version)
url=$(pin downloads.osx-arm64.url)
sha256=$(pin downloads.osx-arm64.sha256)

# The libraries that DXMT's src/airconv/meson.build names in llvm_deps. Nothing else is built.
libraries="LLVMPasses LLVMTarget LLVMObjCARCOpts LLVMCoroutines LLVMipo LLVMInstrumentation
LLVMVectorize LLVMLinker LLVMIRReader LLVMAsmParser LLVMFrontendOpenMP LLVMScalarOpts
LLVMInstCombine LLVMAggressiveInstCombine LLVMTransformUtils LLVMBitWriter LLVMAnalysis
LLVMProfileData LLVMSymbolize LLVMDebugInfoPDB LLVMDebugInfoMSF LLVMDebugInfoDWARF LLVMObject
LLVMTextAPI LLVMMCParser LLVMMC LLVMDebugInfoCodeView LLVMBitReader LLVMCore LLVMRemarks
LLVMBitstreamReader LLVMBinaryFormat LLVMSupport LLVMDemangle"
components=$(printf '%s;' $libraries)llvm-headers

source="$root/llvm-project-$version.src"
if [ ! -f "$source/.complete" ]; then
    archive="$root/llvm-project-$version.src.tar.xz"
    say "downloading LLVM $version"
    curl --fail --location --silent --show-error --retry 3 --output "$archive" "$url"
    [ "$(shasum -a 256 "$archive" | cut -d ' ' -f 1)" = "$sha256" ] \
        || fail "the archive's SHA-256 is $(shasum -a 256 "$archive" | cut -d ' ' -f 1), not the pinned $sha256."
    rm -rf "$source"
    # Only LLVM itself with its LICENSE.TXT, its CMake modules and third-party/.
    tar -xf "$archive" -C "$root" "llvm-project-$version.src/llvm/*" \
        "llvm-project-$version.src/cmake/*" "llvm-project-$version.src/third-party/*"
    rm -f "$archive"
    touch "$source/.complete"
fi

build_one() {
    platform=$1
    tree="$root/build-$platform"
    out="$install/$platform"
    rm -rf "$tree" "$out"
    mkdir -p "$tree" "$out"
    started=$(date +%s)
    if [ "$platform" = macos ]; then
        set -- -DCMAKE_OSX_DEPLOYMENT_TARGET=14.0 -DLLVM_HOST_TRIPLE=arm64-apple-macos14.0
        ninja_targets="llvm-tblgen install-distribution"
    else
        set -- -DCMAKE_SYSTEM_NAME=iOS -DCMAKE_OSX_SYSROOT=iphoneos \
            -DCMAKE_OSX_DEPLOYMENT_TARGET=26.0 -DCMAKE_MACOSX_BUNDLE=OFF \
            -DLLVM_HOST_TRIPLE=arm64-apple-ios26.0 \
            -DLLVM_TABLEGEN="$install/macos/bin/llvm-tblgen"
        ninja_targets="install-distribution"
    fi
    if ! cmake -S "$source/llvm" -B "$tree" -G Ninja "$@" \
        -DCMAKE_OSX_ARCHITECTURES=arm64 -DCMAKE_BUILD_TYPE=Release \
        -DCMAKE_INSTALL_PREFIX="$out" \
        -DCMAKE_C_FLAGS="-ffile-prefix-map=$source/=llvm/" \
        -DCMAKE_CXX_FLAGS="-ffile-prefix-map=$source/=llvm/ -D_LIBCPP_KEEP_TRANSITIVE_INCLUDES_LLVM23" \
        -DLLVM_TARGETS_TO_BUILD="" -DLLVM_ENABLE_PROJECTS="" -DLLVM_ENABLE_ASSERTIONS=OFF \
        -DLLVM_ENABLE_ZLIB=OFF -DLLVM_ENABLE_ZSTD=OFF -DLLVM_ENABLE_LIBXML2=OFF \
        -DLLVM_ENABLE_TERMINFO=OFF -DLLVM_ENABLE_LIBEDIT=OFF -DLLVM_ENABLE_LIBPFM=OFF \
        -DLLVM_ENABLE_Z3_SOLVER=OFF -DLLVM_ENABLE_BACKTRACES=OFF \
        -DLLVM_ENABLE_CRASH_OVERRIDES=OFF -DLLVM_ENABLE_BINDINGS=OFF \
        -DLLVM_INCLUDE_TOOLS=OFF -DLLVM_INCLUDE_TESTS=OFF -DLLVM_INCLUDE_EXAMPLES=OFF \
        -DLLVM_INCLUDE_BENCHMARKS=OFF -DLLVM_INCLUDE_DOCS=OFF -DLLVM_INCLUDE_RUNTIMES=OFF \
        -DLLVM_APPEND_VC_REV=OFF -DLLVM_VERSION_PRINTER_SHOW_HOST_TARGET_INFO=OFF \
        -DLLVM_DISTRIBUTION_COMPONENTS="$components" \
        > "$root/configure-$platform.log" 2>&1; then
        tail -n 80 "$root/configure-$platform.log" >&2
        fail "CMake's configuration for $platform failed; the end of its output is above."
    fi
    configured=$(date +%s)
    say "$platform: configured in $((configured - started)) s"
    # shellcheck disable=SC2086 # The target names are words of their own.
    if ! cmake --build "$tree" --parallel "$jobs" --target $ninja_targets \
        > "$root/build-$platform.log" 2>&1; then
        grep -n -E 'error:' "$root/build-$platform.log" | head -n 40 >&2 || true
        tail -n 60 "$root/build-$platform.log" >&2
        fail "the build for $platform failed; its first errors and the end of its output are above."
    fi
    if [ "$platform" = macos ]; then
        mkdir -p "$out/bin"
        cp "$tree/bin/llvm-tblgen" "$out/bin/llvm-tblgen"
    fi
    for library in $libraries; do
        [ -f "$out/lib/lib$library.a" ] || fail "the build for $platform made no lib$library.a."
    done
    say "$platform: built in $(($(date +%s) - configured)) s, $(du -sh "$out" | cut -f 1)"
}

case " $platforms " in
    *" macos "*) ;;
    *) [ -x "$install/macos/bin/llvm-tblgen" ] || platforms="macos $platforms" ;;
esac
for platform in $platforms; do
    build_one "$platform"
done
say "ready: $install"
