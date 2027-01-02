#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Prints the cache keys of the builds, runtime and ios jobs (C-0011 section 4) as lines of
# name=key, which the jobs append to $GITHUB_OUTPUT.
#
#   eng/mac/cache-keys.sh
#
# The build tools: their pins in eng/toolchain.json, the pins of the macOS image and of Xcode that
# compile bison from source, and the bootstrap. A fork's build: the fork's
# commit; the pins of the macOS image and of the tools that build the forks; the fork's build
# script; the bootstrap; and select-xcode.sh. A pin that no fork build uses, such as gitleaks',
# is in no key, so that moving it rebuilds nothing. A key names its fork's commit in full; the
# rest is a SHA-256 prefix. The build steps only fetch a fork and call its script, with no option
# or environment of their own: every option that shapes a build lives in the keyed scripts.
# Wine's build also includes src/native/include/paneport/wine_bridge.h, which its key follows
# through the header's SHA-256 in build-wine.sh. The script checks it only when it builds, so it
# is checked here on every run, before any restore: a stale value would keep the key, and the job
# would restore a Wine built against the old header. Both build scripts run
# eng/mac/check-pe-modules.sh on what they built and hold its SHA-256 in the same way, so that a
# build which passed an older check is not restored either. So does build-wine.sh with
# eng/mac/check-unix-locks.sh, which it runs on the sources, and eng/mac/check-process-accessor.sh,
# which it runs on the configured build, and build-dxmt.sh with eng/mac/check-entry-thunks.sh,
# which it runs on what it built. Both builds of Wine's Unix side make the FreeType that they
# link, so their keys cover its pin, eng/mac/build-freetype.sh and eng/freetype/. Wine's build for
# macOS also fetches the font for Chinese, Japanese and Korean letters into its install, so its key
# covers the pin noto-sans-cjk and eng/mac/fetch-cjk-font.sh.
#
# The key wine_ios is the Unix side of the Wine fork for iOS (eng/mac/build-wine-ios.sh): the
# fork's commit, the pins of the forks' builds including the Xcode that holds the iPhoneOS SDK,
# the script, check-process-accessor.sh, which it runs, the list of the libraries that it builds
# (eng/mac/ios-unix-libraries.txt), and the header of the bridge, which that build includes too.
# Bash 3.2 (C-0010 section 1).
#
# The keys llvm_macos and llvm_ios are the static libraries of LLVM 15 that DXMT links
# (eng/mac/build-llvm.sh): the pins of LLVM 15 and of the tools that build them, the script, the
# bootstrap and select-xcode.sh. The key dxmt is DXMT's PE modules for 64-bit and for 32-bit
# programs and its Unix side for macOS (eng/mac/build-dxmt.sh): the fork's commit, the keys of LLVM
# for macOS and of Wine's build, the pins of llvm-mingw and Meson, and the script, which also runs
# check-pe-modules.sh. The key dxmt_ios is the Unix side for iOS, with the keys of LLVM for iOS and
# of wine_ios instead. That build also includes a header of the Wine fork from the install of the
# key wine. It needs no more of that key than the Wine fork's commit, which both DXMT keys hold.
#
# The key template is the template prefix of eng/mac/make-template-prefix.sh (S4.4.6), which the
# builds job makes, the runtime job checks and runs its cases from and the ios job embeds: the Wine
# fork's commit, the template's version in eng/template-version.txt, and a digest of the keys of
# Wine, FEX and DXMT, whose modules system32 holds, of the script, of eng/mac/strip-modules.sh, which
# it runs, and of the list of the names of Windows fonts that it imports. Raising the version by hand
# makes a new template, as does any change of either script, of that list or of one of those builds.
#
# The key kosmickrisp is build/kosmickrisp, Mesa's Vulkan driver for the probe of the device test app
# (eng/mac/build-kosmickrisp.sh): the pins of the macOS image, of Xcode and of the tools that build
# it, the script, which holds the pins of Mesa and of Homebrew's bottles, eng/mesa/, and the probe's
# shaders, whose header the build makes.

set -euo pipefail

cd "$(dirname "$0")/../.."

bridge=$(shasum -a 256 src/native/include/paneport/wine_bridge.h | cut -d ' ' -f 1)
if ! grep -qxF "bridge_sha256=$bridge" eng/mac/build-wine.sh; then
    echo "::error title=Cache keys::src/native/include/paneport/wine_bridge.h has" \
        "changed: update bridge_sha256 in eng/mac/build-wine.sh to its SHA-256, $bridge," \
        "so that Wine's cache key follows it." >&2
    exit 1
fi
pe_check=$(shasum -a 256 eng/mac/check-pe-modules.sh | cut -d ' ' -f 1)
for script in eng/mac/build-wine.sh eng/mac/build-fex.sh eng/mac/build-dxmt.sh; do
    if ! grep -qxF "pe_check_sha256=$pe_check" "$script"; then
        echo "::error title=Cache keys::eng/mac/check-pe-modules.sh has changed: update" \
            "pe_check_sha256 in $script to its SHA-256, $pe_check, so that the cache key of" \
            "that fork's build follows it." >&2
        exit 1
    fi
done
thunk_check=$(shasum -a 256 eng/mac/check-entry-thunks.sh | cut -d ' ' -f 1)
if ! grep -qxF "thunk_check_sha256=$thunk_check" eng/mac/build-dxmt.sh; then
    echo "::error title=Cache keys::eng/mac/check-entry-thunks.sh has changed: update" \
        "thunk_check_sha256 in eng/mac/build-dxmt.sh to its SHA-256, $thunk_check, so that the" \
        "cache key of DXMT's build follows it." >&2
    exit 1
fi
for check in lock_check_sha256:check-unix-locks.sh accessor_check_sha256:check-process-accessor.sh; do
    name=${check%%:*}
    script=eng/mac/${check#*:}
    sum=$(shasum -a 256 "$script" | cut -d ' ' -f 1)
    if ! grep -qxF "$name=$sum" eng/mac/build-wine.sh; then
        echo "::error title=Cache keys::$script has changed: update $name in eng/mac/build-wine.sh" \
            "to its SHA-256, $sum, so that Wine's cache key follows it." >&2
        exit 1
    fi
done
pins() {
    for tool in "$@"; do
        printf '%s ' "$tool"
        if ! plutil -extract "tools.$tool" json -o - eng/toolchain.json; then
            echo "::error title=Cache keys::eng/toolchain.json has no pin for $tool." >&2
            exit 1
        fi
        echo
    done
}
digest() { shasum -a 256 | cut -c1-16; }
tools=$({ pins cmake python llvm-mingw meson ninja bison macos-runner-image xcode; cat eng/mac/bootstrap.sh; } | digest)
forks=$({ pins macos-runner-image xcode llvm-mingw cmake ninja python bison flex
    cat eng/mac/bootstrap.sh eng/mac/select-xcode.sh; } | digest)
# FreeType, which both builds of Wine's Unix side link and make themselves (docs/design/fonts.md).
freetype=$({ pins freetype; cat eng/mac/build-freetype.sh eng/freetype/*.h; } | digest)
# The font that build-wine.sh fetches into Wine's install.
cjk=$({ pins noto-sans-cjk; cat eng/mac/fetch-cjk-font.sh; } | digest)
wine=$({ echo "$forks $freetype $cjk"; cat eng/mac/build-wine.sh eng/release/texts/Wine-fonts.txt; } | digest)
fex=$({ echo "$forks"; cat eng/mac/build-fex.sh; } | digest)
wine_ios=$({ echo "$forks $freetype"; cat eng/mac/build-wine-ios.sh eng/mac/check-process-accessor.sh eng/mac/ios-unix-libraries.txt eng/mac/ios-unix-libraries.sh; echo "$bridge"; } | digest)
llvm=$({ pins llvm-15 macos-runner-image xcode cmake ninja python
    cat eng/mac/build-llvm.sh eng/mac/bootstrap.sh eng/mac/select-xcode.sh; } | digest)
wine_commit=$(git rev-parse HEAD:external/Paneport-wine)
dxmt_commit=$(git rev-parse HEAD:external/Paneport-dxmt)
dxmt=$({ echo "$llvm $wine_commit $wine"; pins llvm-mingw meson; cat eng/mac/build-dxmt.sh; } | digest)
dxmt_ios=$({ echo "$llvm $wine_commit $wine_ios"; pins meson; cat eng/mac/build-dxmt.sh; } | digest)
kosmickrisp=$({ pins macos-runner-image xcode python meson ninja bison flex; cat eng/mac/build-kosmickrisp.sh
    find eng/mesa src/native/host/vulkan/shaders -type f | LC_ALL=C sort | while IFS= read -r file; do
        shasum -a 256 "$file"
    done; } | digest)
template_version=$(tr -d '[:space:]' < eng/template-version.txt)
template=$({ echo "$wine"; echo "$fex"; echo "$dxmt_commit $dxmt"; git rev-parse HEAD:external/Paneport-FEX; cat eng/mac/make-template-prefix.sh eng/mac/strip-modules.sh eng/fonts/windows-font-names.reg; } | digest)
{
    echo "tools=runtime-tools-$tools"
    echo "wine=runtime-wine-$(git rev-parse HEAD:external/Paneport-wine)-$wine"
    echo "fex=runtime-fex-$(git rev-parse HEAD:external/Paneport-FEX)-$fex"
    echo "wine_ios=ios-wine-unix-$(git rev-parse HEAD:external/Paneport-wine)-$wine_ios"
    echo "llvm_macos=runtime-llvm-macos-$llvm"
    echo "llvm_ios=runtime-llvm-ios-$llvm"
    echo "dxmt=runtime-dxmt-$dxmt_commit-$dxmt"
    echo "dxmt_ios=ios-dxmt-unix-$dxmt_commit-$dxmt_ios"
    echo "template=runtime-template-$(git rev-parse HEAD:external/Paneport-wine)-v$template_version-$template"
    echo "kosmickrisp=ios-kosmickrisp-$kosmickrisp"
}
