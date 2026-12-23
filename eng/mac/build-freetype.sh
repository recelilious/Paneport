#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the static library of FreeType that the Unix side of the Wine fork links, for arm64 macOS
# (the harness) or for iOS devices (the app), from FreeType's source release that
# eng/toolchain.json pins as freetype (docs/design/fonts.md section 2).
#
#   eng/mac/build-freetype.sh --platform macos|ios
#
# The library goes to $PANEPORT_BUILD_DIR/freetype/<platform>/libfreetype.a and FreeType's public
# headers to $PANEPORT_BUILD_DIR/freetype/include, by default under build/ in the repository.
# eng/mac/build-wine.sh and eng/mac/build-wine-ios.sh call it, and their cache keys cover it, its
# pin and eng/freetype/ (eng/mac/cache-keys.sh).
#
# FreeType's docs/INSTALL.ANY describes this way of building it: each component is one source file
# that includes the rest, compiled with two headers of the builder's own, which name the modules
# and the options. Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-freetype: %s\n' "$*"
}

fail() {
    printf 'build-freetype: %s\n' "$*" >&2
    exit 1
}

usage="Usage: eng/mac/build-freetype.sh --platform macos|ios"
platform=""
while [ $# -gt 0 ]; do
    case "$1" in
        --platform)
            [ $# -ge 2 ] || fail "--platform needs a value. $usage"
            platform=$2
            shift 2
            ;;
        *) fail "unknown option $1. $usage" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail "this script builds for Apple platforms and needs macOS."
case $platform in
    macos)
        sdk_name=macosx
        target_flags="-arch arm64"
        ;;
    ios)
        sdk_name=iphoneos
        # The target of eng/mac/build-wine-ios.sh.
        target_flags="-target arm64-apple-ios26.0"
        ;;
    *) fail "--platform is macos or ios. $usage" ;;
esac
build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
root="$build_dir/freetype"
out="$root/$platform"
mkdir -p "$root"

pin() {
    plutil -extract "tools.freetype.$1" raw -o - "$repo/eng/toolchain.json" \
        || fail "eng/toolchain.json has no $1 for freetype."
}
version=$(pin version)
url=$(pin downloads.osx-arm64.url)
sha256=$(pin downloads.osx-arm64.sha256)

source="$root/freetype-$version"
if [ ! -f "$source/.complete" ]; then
    archive="$root/freetype-$version.tar.xz"
    say "downloading FreeType $version"
    curl --fail --location --silent --show-error --retry 3 --output "$archive" "$url"
    found=$(shasum -a 256 "$archive" | cut -d ' ' -f 1)
    [ "$found" = "$sha256" ] || fail "the archive's SHA-256 is $found, not the pinned $sha256."
    rm -rf "$source"
    tar -xf "$archive" -C "$root"
    rm -f "$archive"
    touch "$source/.complete"
fi
rm -rf "$root/include"
cp -R "$source/include" "$root/include"

cc=$(xcrun --sdk "$sdk_name" -f clang) || fail "xcrun finds no clang for $sdk_name."
ar=$(xcrun --sdk "$sdk_name" -f ar) || fail "xcrun finds no ar for $sdk_name."
sdk=$(xcrun --sdk "$sdk_name" --show-sdk-path) || fail "xcrun finds no SDK $sdk_name."

# The components: FreeType's base layer with the parts of its interface that Wine calls or that the
# drivers need, and the modules of eng/freetype/paneport-ftmodule.h. ftbase.c includes ftlcdfil.c, so
# that one is not a component of its own.
components="base/ftsystem base/ftinit base/ftdebug base/ftbase base/ftbitmap base/ftglyph
base/ftmm base/ftwinfnt truetype/truetype type1/type1 cff/cff psaux/psaux
psnames/psnames pshinter/pshinter sfnt/sfnt smooth/smooth raster/raster winfonts/winfnt"

rm -rf "$out"
mkdir -p "$out/objects"
# The paths of this machine stay out of the library (C-0009 section 6).
for component in $components; do
    # shellcheck disable=SC2086 # The target's flags are words of their own.
    "$cc" $target_flags -isysroot "$sdk" -c -O2 -Wall \
        "-ffile-prefix-map=$source/=freetype/" "-ffile-prefix-map=$repo/=" \
        -DFT2_BUILD_LIBRARY '-DFT_CONFIG_MODULES_H="paneport-ftmodule.h"' \
        '-DFT_CONFIG_OPTIONS_H="paneport-ftoption.h"' \
        -I "$repo/eng/freetype" -I "$source/include" \
        "$source/src/$component.c" -o "$out/objects/$(basename "$component").o" \
        || fail "$component.c does not compile."
done
# Without times and owners in the archive, two builds give the same bytes.
ZERO_AR_DATE=1 "$ar" rcs "$out/libfreetype.a" "$out"/objects/*.o
rm -rf "$out/objects"

# The symbols are read whole before they are searched, because a pipe into grep -q would end nm
# early under pipefail.
symbols=$(nm -g "$out/libfreetype.a" 2> /dev/null) || fail "nm cannot read the library."
grep -q ' T _FT_Init_FreeType$' <<< "$symbols" || fail "the library does not define FT_Init_FreeType."
for symbol in _inflate _BZ2_bzDecompress _BrotliDecoderDecompress _png_read_info _hb_shape; do
    if grep -q " $symbol\$" <<< "$symbols"; then
        fail "the library names $symbol, of a library that this build leaves out."
    fi
done
say "FreeType $version for $platform: $(wc -c < "$out/libfreetype.a" | tr -d ' ') bytes"
