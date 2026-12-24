#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Cross-builds the Unix side of the Wine fork in external/Paneport-wine for iOS devices
# (S4.4.1): the libraries that eng/mac/ios-unix-libraries.txt lists for it (ntdll.so,
# wineserver.so, win32u.so, ws2_32.so, wineios.so, winecoreaudio.so, opengl32.so, crypt32.so,
# nsiproxy.so, secur32.so and dwrite.so), with Xcode's iPhoneOS SDK and the target
# arm64-apple-ios26.0. Nothing else of Wine is built for iOS: the PE modules and FEX's module are
# the macOS job's files, and the loader has no use in an app (docs/design/runtime-ios.md section 2).
#
#   eng/mac/build-wine-ios.sh --tools <macOS Wine build tree> [--jobs <n>]
#
# The tools tree is a configured build of the same fork commit for macOS, in which
# `make __tooldeps__` has run: Wine's cross-compiling configure needs its winebuild, widl and
# makedep (--with-wine-tools). The build tree goes to $PANEPORT_BUILD_DIR/wine-ios/build and the
# libraries, which the packaging script takes, to $PANEPORT_BUILD_DIR/wine-ios/unix, by default
# under build/ in the repository. Each run starts from an empty build tree. The fork tools come
# from eng/mac/bootstrap.sh --forks: Bison and flex on the PATH, and llvm-mingw's folder in
# LLVM_MINGW. Bash 3.2 (C-0010 section 1). docs/design/runtime-macos-harness.md section 2.2
# describes the build.

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-wine-ios: %s\n' "$*"
}

fail() {
    printf 'build-wine-ios: %s\n' "$*" >&2
    exit 1
}

jobs=$(sysctl -n hw.ncpu 2>/dev/null || echo 4)
tools=""
usage="Usage: eng/mac/build-wine-ios.sh --tools <macOS Wine build tree> [--jobs <n>]"
while [ $# -gt 0 ]; do
    case "$1" in
        --jobs)
            [ $# -ge 2 ] || fail "--jobs needs a number."
            jobs=$2
            shift 2
            ;;
        --tools)
            [ $# -ge 2 ] || fail "--tools needs a folder."
            tools=$2
            shift 2
            ;;
        *) fail "unknown option $1. $usage" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail "this script cross-builds Wine for iOS and needs macOS."
[ -n "$tools" ] || fail "--tools is missing. $usage"
case $tools in
    /*) ;;
    *) fail "--tools must be an absolute path, not $tools." ;;
esac
[ -x "$tools/tools/winebuild/winebuild" ] && [ -x "$tools/tools/makedep" ] \
    || fail "$tools holds no built Wine tools. Configure the fork for macOS there and run: make __tooldeps__"
[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."
[ -x "$LLVM_MINGW/bin/aarch64-w64-mingw32-clang" ] || fail "LLVM_MINGW does not name an llvm-mingw folder."
source="$repo/external/Paneport-wine"
[ -x "$source/configure" ] || fail "the Wine fork is not checked out. Fetch it with: git submodule \
update --init --depth 1 external/Paneport-wine"
case $repo in
    *[[:space:]]*) fail "the repository's path holds a space, which Wine's CFLAGS cannot carry." ;;
esac

# Source paths are mapped to relative ones (C-0009 section 6): configure is called by its full path,
# so __FILE__, which Wine's assertions print, would name this machine's checkout in what the app
# ships, and the release scan fails on that (docs/design/release-engineering.md section 9.7).
maps="-ffile-prefix-map=$repo/="

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
work="$build_dir/wine-ios/build"
out="$build_dir/wine-ios/unix"

# The target of C-0001 section 2: iOS 26.0 is the oldest version the app supports.
target=arm64-apple-ios26.0
sdk=$(xcrun --sdk iphoneos --show-sdk-path) || fail "xcrun finds no iPhoneOS SDK."
cc_path=$(xcrun --sdk iphoneos -f clang) || fail "xcrun finds no clang for the iPhoneOS SDK."
cxx_path=$(xcrun --sdk iphoneos -f clang++) || fail "xcrun finds no clang++ for the iPhoneOS SDK."
case $sdk$cc_path in
    *[[:space:]]*) fail "the paths of the SDK and the compiler hold a space, which Wine's CC cannot carry." ;;
esac

# llvm-mingw first, as in build-wine.sh, for the PE side that configure sets up and that this
# script does not build; the compiler of the Unix side is named in full.
export PATH="$LLVM_MINGW/bin:$PATH"
wine_version=$(sed -n 's/^Wine version //p' "$source/VERSION" 2>/dev/null | head -n 1)
[ -n "$wine_version" ] || fail "external/Paneport-wine/VERSION does not name a Wine version."
say "Wine $wine_version, commit $(git -C "$source" rev-parse --short=12 HEAD)"
say "the Unix side: $("$cc_path" --version | head -n 1), SDK $sdk, target $target"
say "$(bison --version | head -n 1); $(flex --version)"

rm -rf "$work" "$out"
mkdir -p "$work" "$out"

# FreeType, which dwrite.so and win32u.so link statically (docs/design/fonts.md).
freetype="$build_dir/freetype"
"$repo/eng/mac/build-freetype.sh" --platform ios || fail "FreeType could not be built."
cd "$work"

# The options of eng/mac/build-wine.sh, with the libraries that the iPhoneOS SDK lacks or the
# app does not use left out as well. The host triple stays that of macOS, because the fork's
# configure keys every Apple branch on darwin, and the target goes in the compiler's flags,
# where the fork's configure finds it with a compile test of TARGET_OS_IPHONE. A build triple
# that differs from the host's in spelling makes configure treat this as cross-compiling, which
# it would not after running a test program, since the build machine cannot run an iOS one.
# iOS has pipe2 only since version 27, but the SDK links it for iOS 26 too, so configure would take
# it. It is told that there is none, and ntdll uses pipe and fcntl (docs/design/runtime-ios.md
# section 2).
build_triple=aarch64-apple-darwin$(uname -r)
started=$(date +%s)
say "configuring"
if ! "$source/configure" --host=aarch64-apple-darwin --build="$build_triple" \
    --with-wine-tools="$tools" --enable-archs=arm64ec,aarch64,i386 \
    --with-mingw=clang --disable-tests \
    CC="$cc_path -target $target -isysroot $sdk" \
    CXX="$cxx_path -target $target -isysroot $sdk" \
    CFLAGS="-g -O2 $maps -I$repo/src/native/include" LDFLAGS="-Wl,-headerpad_max_install_names" \
    ac_cv_func_pipe2=no \
    --with-freetype=static FREETYPE_CFLAGS="-I$freetype/include" \
    FREETYPE_LIBS="-Wl,-load_hidden,$freetype/ios/libfreetype.a" \
    --without-alsa --without-capi --without-cups --without-dbus \
    --without-ffmpeg --without-fontconfig --without-gettext \
    --without-gettextpo --without-gphoto --without-gnutls --without-gssapi \
    --without-gstreamer --without-hwloc --without-inotify --without-krb5 --without-netapi \
    --without-opencl --without-opengl --without-oss --without-pcap --without-pcsclite \
    --without-pulse --without-sane --without-sdl --without-udev --without-usb \
    --without-v4l2 --without-va --without-vulkan --without-wayland --without-x \
    > configure.log 2>&1; then
    tail -n 60 configure.log >&2
    tail -n 120 config.log >&2
    fail "configure failed; the end of its output and of config.log are above."
fi
grep -E '^configure: (WARNING|NOTICE)' configure.log || true
ios=$(sed -n 's/^checking whether the target is iOS\.\.\. //p' configure.log | head -n 1)
[ "$ios" = yes ] || fail "the fork's configure did not detect iOS (it answered \"${ios:-nothing}\"): the SDK or the target flags are wrong."
if grep -q '^#define HAVE_PIPE2' "$work/include/config.h"; then
    fail "configure took pipe2, which iOS 26 lacks."
fi
say "configured in $(($(date +%s) - started)) s"

# S8.1.2 and S8.1.4: the accessor of a process's record and the test of an ended thread stay at
# their bounds for iOS too, as in build-wine.sh. The key of this build follows the check through
# eng/mac/cache-keys.sh.
accessor_check="$repo/eng/mac/check-process-accessor.sh"
"$accessor_check" --self-test "$work" || fail "the check of the hot paths misses a planted fault; see above."
"$accessor_check" "$work" || fail "what the processes add to the hot paths is over its bound; see above."

# Only the Unix libraries, by name, the ones of eng/mac/ios-unix-libraries.txt that Wine builds. No
# loader, no PE module, no install.
"$repo/eng/mac/ios-unix-libraries.sh" check || fail "eng/mac/ios-unix-libraries.txt is malformed."
targets=$("$repo/eng/mac/ios-unix-libraries.sh" targets | tr '\n' ' ')
targets=${targets% }
[ -n "$targets" ] || fail "eng/mac/ios-unix-libraries.txt names no library for Wine to build."
built=$(date +%s)
say "building $targets with $jobs jobs"
# shellcheck disable=SC2086 # The target names are words of their own.
if ! make -k -j"$jobs" $targets > make.log 2>&1; then
    grep -n -E 'error:|Error [0-9]' make.log | head -n 150 >&2 || true
    tail -n 60 make.log >&2
    fail "make failed; its first errors and the end of its output are above."
fi
say "built in $(($(date +%s) - built)) s"

# Every library must be arm64 code for iOS devices with iOS 26.0 as its oldest version, and
# must name no framework that the iPhoneOS SDK lacks (docs/design/runtime-ios.md section 2). The
# server's library is named wineserver.so and sits in server/.
problems=0
for target_path in $targets; do
    name=$(basename "$target_path")
    cp "$work/$target_path" "$out/$name"
    file="$out/$name"
    architectures=$(lipo -archs "$file") || { say "lipo cannot read $name" >&2; problems=1; continue; }
    build=$(vtool -show-build "$file") || { say "vtool cannot read $name" >&2; problems=1; continue; }
    platform=$(printf '%s\n' "$build" | awk '$1 == "platform" { print $2; exit }')
    minos=$(printf '%s\n' "$build" | awk '$1 == "minos" { print $2; exit }')
    say "$name: $architectures, platform ${platform:-none}, minimum ${minos:-none}, $(wc -c < "$file" | tr -d ' ') bytes"
    [ "$architectures" = arm64 ] || { say "$name holds $architectures, not arm64 alone." >&2; problems=1; }
    [ "$platform" = IOS ] || { say "$name is built for platform ${platform:-none}, not IOS." >&2; problems=1; }
    [ "$minos" = 26.0 ] || { say "$name names the minimum ${minos:-none}, not 26.0." >&2; problems=1; }
    linked=$(otool -L "$file" | tail -n +2 | awk '{ print $1 }')
    printf '%s\n' "$linked" | sed "s|^|build-wine-ios: $name links |"
    if printf '%s\n' "$linked" | grep -E -q 'IOKit|CoreServices|AppKit|UIKit|DiskArbitration|ApplicationServices|CoreAudio\.framework|CoreMIDI'; then
        say "$name links a framework that the iPhoneOS SDK lacks or the app does not use." >&2
        problems=1
    fi
done
[ "$problems" -eq 0 ] || fail "a library is not as the app needs it; see above."

# FreeType's code is inside dwrite.so and win32u.so, each with a copy of its own, which it neither
# exports nor imports. Wine builds either library without it when configure does not find it, so
# each must hold it, which nm shows as a local symbol until the library is stripped.
for name in dwrite.so win32u.so; do
    global=$(nm -g "$out/$name") || fail "nm cannot read $name."
    if grep -q '_FT_' <<< "$global"; then
        fail "$name exports or imports FreeType's symbols instead of holding them."
    fi
    symbols=$(nm "$out/$name") || fail "nm cannot read $name."
    grep -q ' t _FT_Init_FreeType$' <<< "$symbols" || fail "$name does not hold FreeType."
done
grep -q '^#define HAVE_STATIC_FREETYPE 1' "$work/include/config.h" \
    || fail "the fork's configure did not take the static FreeType."

# S4.3.2 on iOS: the server's library holds the five entry points of single-process mode.
for entry in init run connect stop terminate; do
    nm -gU "$out/wineserver.so" | grep -q " ___wine_paneport_server_$entry\$" \
        || fail "wineserver.so does not export __wine_paneport_server_$entry."
done
say "wineserver.so exports the five entry points of single-process mode"
say "ready: $out"
