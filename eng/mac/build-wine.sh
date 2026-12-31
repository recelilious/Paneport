#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the Wine fork in external/Paneport-wine for arm64 macOS: its Unix side with Xcode's
# clang, and its PE side for arm64ec, aarch64 and i386 with the pinned llvm-mingw (C-0009
# section 3), then installs it and checks the result (S4.2.1, S4.2.2).
#
#   eng/mac/build-wine.sh [--jobs <n>]
#
# The build tree goes to $PANEPORT_BUILD_DIR/wine/build and the install to
# $PANEPORT_BUILD_DIR/wine/install, by default under build/ in the repository. Each run starts
# from an empty build tree. The fork tools come from eng/mac/bootstrap.sh --forks: Bison and
# flex on the PATH, and llvm-mingw's folder in LLVM_MINGW. Bash 3.2 (C-0010 section 1).
# docs/design/runtime-macos-harness.md describes the build.

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-wine: %s\n' "$*"
}

fail() {
    printf 'build-wine: %s\n' "$*" >&2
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
        *) fail "unknown option $1. Usage: eng/mac/build-wine.sh [--jobs <n>]" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail "this script builds Wine for macOS and needs macOS."
[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."
[ -x "$LLVM_MINGW/bin/aarch64-w64-mingw32-clang" ] || fail "LLVM_MINGW does not name an llvm-mingw folder."
source="$repo/external/Paneport-wine"
[ -x "$source/configure" ] || fail "the Wine fork is not checked out. Fetch it with: git submodule \
update --init --depth 1 external/Paneport-wine"

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
work="$build_dir/wine/build"
install="$build_dir/wine/install"

# llvm-mingw first, as the FEX wiki asks for the PE side; Xcode's clang still builds the Unix
# side, because configure asks for it by name.
export PATH="$LLVM_MINGW/bin:$PATH"
wine_version=$(sed -n 's/^Wine version //p' "$source/VERSION" 2>/dev/null | head -n 1)
[ -n "$wine_version" ] || fail "external/Paneport-wine/VERSION does not name a Wine version."
say "Wine $wine_version, commit $(git -C "$source" rev-parse --short=12 HEAD)"
say "the PE side: $(aarch64-w64-mingw32-clang --version | head -n 1)"
say "$(bison --version | head -n 1); $(flex --version)"

# The fork's single-process mode includes the bridge header paneport/wine_bridge.h from this
# repository's src/native/include on its Unix side, which builds with CFLAGS, not with the PE
# side's CROSSCFLAGS (C-0005 section 3). The header's SHA-256 is written here, so that the
# runtime job's cache key, which covers this script, follows the header.
bridge_header="$repo/src/native/include/paneport/wine_bridge.h"
bridge_sha256=844b79800460d554e5101503da30879c15d12f936ab84b0274418d4646e806b9
[ "$(shasum -a 256 "$bridge_header" | cut -d ' ' -f 1)" = "$bridge_sha256" ] \
    || fail "src/native/include/paneport/wine_bridge.h has changed: write its new SHA-256 into \
bridge_sha256 in this script, so that the cache of the Wine build follows it."
case $repo$LLVM_MINGW in
    *[[:space:]]*) fail "the path of the repository or of llvm-mingw holds a space, which Wine's CFLAGS cannot carry." ;;
esac

# Source paths are mapped to relative ones (C-0009 section 6): configure is called by its full path,
# so __FILE__, which Wine's assertions print, would name this machine's checkout in what the app
# ships, and the release scan fails on that (docs/design/release-engineering.md section 9.7).
maps="-ffile-prefix-map=$repo/= -ffile-prefix-map=$LLVM_MINGW=llvm-mingw"

# The checks of the PE modules below are a script of their own, which build-fex.sh runs too. Its
# SHA-256 is written here for the same reason as the bridge header's: a build that passed an
# older check must not be restored from the cache.
pe_check="$repo/eng/mac/check-pe-modules.sh"
pe_check_sha256=22cb98cb633109352e152e002c94fd3aa3530550431ed0e8497cfc69e9da1598
[ "$(shasum -a 256 "$pe_check" | cut -d ' ' -f 1)" = "$pe_check_sha256" ] \
    || fail "eng/mac/check-pe-modules.sh has changed: write its new SHA-256 into pe_check_sha256 \
in this script and in eng/mac/build-fex.sh, so that the caches of the fork builds follow it."

# S8.1.2: in single-process mode several Windows processes share the locks of the Unix libraries,
# which therefore take each one through a helper that counts it (docs/design/pseudo-processes.md
# section 10.1). The check reads the sources, before anything is built. Its self-test runs here too
# and not in a step of the job. Its outcome changes only with the script, whose SHA-256 below
# changes Wine's cache key, and with the runner's image, whose pin the key holds, so a build that
# comes from the cache has passed both.
lock_check="$repo/eng/mac/check-unix-locks.sh"
lock_check_sha256=1e62bea8b7a672cdcd99e91302b1a240ef285b2a9482a265689889d0219be3b9
[ "$(shasum -a 256 "$lock_check" | cut -d ' ' -f 1)" = "$lock_check_sha256" ] \
    || fail "eng/mac/check-unix-locks.sh has changed: write its new SHA-256 into lock_check_sha256 \
in this script, so that the cache of the Wine build follows it."
"$lock_check" --self-test || fail "the check of the locks misses a planted fault; see above."
"$lock_check" "$source" || fail "a Unix library takes a lock that no helper counts; see above."

# The check of what the accessor of a process's record costs, which runs once the build is
# configured, is a script of its own as well, with its SHA-256 here for the same reason.
accessor_check="$repo/eng/mac/check-process-accessor.sh"
accessor_check_sha256=c6e39a1a4fb37c104fa23fc2ca34799fe9ee56bba08e339478f8154c193c3101
[ "$(shasum -a 256 "$accessor_check" | cut -d ' ' -f 1)" = "$accessor_check_sha256" ] \
    || fail "eng/mac/check-process-accessor.sh has changed: write its new SHA-256 into \
accessor_check_sha256 in this script, so that the cache of the Wine build follows it."

# The font for Chinese, Japanese and Korean letters (docs/design/fonts.md), which goes beside Wine's
# fonts in the install at the end: eng/mac/fetch-cjk-font.sh fetches the file that
# eng/toolchain.json pins, unless the build folder holds it already, which a new build of Wine does
# not remove. It comes before the build, so that a host that does not answer costs minutes and not
# the build, which the job saves only when this script passes. Its self-test runs here too and not
# in a step of the job. The key of this build covers the pin and the script.
fetch="$repo/eng/mac/fetch-cjk-font.sh"
"$fetch" --self-test || fail "the fetch of the font misses a planted fault; see above."
"$fetch" "$build_dir/noto-cjk" \
    || fail "the font for Chinese, Japanese and Korean letters is not there; see above."
cjk_font="$build_dir/noto-cjk/NotoSansCJK-Regular.ttc"
[ -f "$cjk_font" ] || fail "the pinned font is not $cjk_font."

stage="$build_dir/wine/stage"
rm -rf "$work" "$install" "$stage"
mkdir -p "$work"
cd "$work"

# FreeType, which dwrite.so, win32u.so and sfnt2fon link statically, with its symbols hidden, so
# that the copy that each library carries is nobody else's (docs/design/fonts.md).
freetype="$build_dir/freetype"
"$repo/eng/mac/build-freetype.sh" --platform macos || fail "FreeType could not be built."

# Beside it only what macOS itself provides is used, so the build is the same on every Mac: the
# optional libraries that would come from Homebrew or similar are left out, and Wine builds its bundled
# copies of the libraries that its PE side needs. The tests of Wine are not built. The Unix
# libraries keep room in their headers for longer install names, because the harness's case of
# the app's layout renames them (eng/mac/package-wine-frameworks.sh).
#
# The prefix is /usr and not the install folder, because appwiz.cpl, mscoree.dll and mshtml.dll keep
# its data folder as a string, which would name this machine's checkout in the app (C-0009 section 6).
# Wine finds its own files relative to the library that runs, so the install moves freely.
started=$(date +%s)
say "configuring"
if ! "$source/configure" --prefix=/usr --enable-archs=arm64ec,aarch64,i386 \
    --with-mingw=clang --disable-tests CFLAGS="-g -O2 $maps -I$repo/src/native/include" \
    CROSSCFLAGS="-g -O2 $maps" \
    --with-freetype=static FREETYPE_CFLAGS="-I$freetype/include" \
    FREETYPE_LIBS="-Wl,-load_hidden,$freetype/macos/libfreetype.a" \
    LDFLAGS="-Wl,-headerpad_max_install_names" \
    --without-alsa --without-capi --without-cups --without-dbus --without-ffmpeg \
    --without-fontconfig --without-gettext --without-gettextpo \
    --without-gphoto --without-gnutls --without-gssapi --without-gstreamer --without-hwloc \
    --without-inotify --without-krb5 --without-netapi --without-opencl --without-oss \
    --without-pcap --without-pcsclite --without-pulse --without-sane --without-sdl \
    --without-udev --without-usb --without-v4l2 --without-va --without-vulkan \
    --without-wayland --without-x > configure.log 2>&1; then
    tail -n 60 configure.log >&2
    tail -n 120 config.log >&2
    fail "configure failed; the end of its output and of config.log are above."
fi
grep -E '^configure: (WARNING|NOTICE)' configure.log || true
# The compiler that configure chose for the Unix side, which is Xcode's, not llvm-mingw's.
unix_cc=$(sed -n 's/^CC = //p' Makefile | head -n 1)
if [ -n "$unix_cc" ]; then
    # shellcheck disable=SC2086 # CC may carry flags after the compiler's name.
    say "the Unix side: $unix_cc, $($unix_cc --version 2>&1 | head -n 1)"
else
    say "the Makefile names no CC for the Unix side"
fi
configured=$(date +%s)
say "configured in $((configured - started)) s"

# S8.1.2 and S8.1.4: the inline accessor that finds the record of the calling thread's process, which
# the hot paths of every Unix library run, and the test of an ended thread at the returns to the
# program stay at their bounds with the compiler and the flags of this build
# (docs/design/pseudo-processes.md sections 4.2 and 10.1).
"$accessor_check" --self-test "$work" || fail "the check of the hot paths misses a planted fault; see above."
"$accessor_check" "$work" || fail "what the processes add to the hot paths is over its bound; see above."

say "building with $jobs jobs"
if ! make -j"$jobs" > make.log 2>&1; then
    grep -n -E 'error:|Error [0-9]' make.log | head -n 40 >&2 || true
    tail -n 60 make.log >&2
    fail "make failed; its first errors and the end of its output are above."
fi
built=$(date +%s)
say "built in $((built - configured)) s"

if ! make install DESTDIR="$stage" > install.log 2>&1; then
    tail -n 40 install.log >&2
    fail "make install failed; the end of its output is above."
fi
mv "$stage/usr" "$install"
rm -rf "$stage"
say "installed in $(($(date +%s) - built)) s into $install"

# S4.2.1: the launcher and the loader start and print the version. bin/wine answers --version in
# ntdll.so, inside its own process, before it would exec the loader, so the loader in
# lib/wine/aarch64-unix, which macOS can refuse for its link alone, runs on its own as well.
for program in bin/wine lib/wine/aarch64-unix/wine; do
    version=$("$install/$program" --version) || fail "the installed $program does not start."
    [ "$version" = "wine-$wine_version" ] \
        || fail "the installed $program reports \"$version\", not wine-$wine_version."
    say "$program reports $version"
done

# The notices carry the copyright line of each font (C-0003 section 5), in a list of our own, since
# the sources are not made of comments that tools/GenerateNotices.cs could take.
for font in "$source"/fonts/*.sfd; do
    notice=$(sed -n 's/^Copyright: //p' "$font" | head -n 1)
    [ -n "$notice" ] && grep -F -q -x "  $notice" "$repo/eng/release/texts/Wine-fonts.txt" \
        || fail "eng/release/texts/Wine-fonts.txt lacks the copyright line of $(basename "$font")."
done
# The fonts of Wine, which the app carries, and FreeType inside dwrite.so and win32u.so, each with
# a copy of its own, which it neither exports nor imports.
for font in tahoma.ttf tahomabd.ttf; do
    [ -f "$install/share/wine/fonts/$font" ] || fail "the install has no share/wine/fonts/$font."
done
# Wine builds either library without FreeType when configure does not find it, so each must hold
# FreeType's code, which nm shows as a local symbol until the library is stripped.
for name in dwrite.so win32u.so; do
    global=$(nm -g "$install/lib/wine/aarch64-unix/$name") || fail "nm cannot read $name."
    if grep -q '_FT_' <<< "$global"; then
        fail "$name exports or imports FreeType's symbols instead of holding them."
    fi
    symbols=$(nm "$install/lib/wine/aarch64-unix/$name") || fail "nm cannot read $name."
    grep -q ' t _FT_Init_FreeType$' <<< "$symbols" || fail "$name does not hold FreeType."
done
grep -q '^#define HAVE_STATIC_FREETYPE 1' "$work/include/config.h" \
    || fail "the fork's configure did not take the static FreeType."
say "dwrite.so and win32u.so hold FreeType, and the install has $(find "$install/share/wine/fonts" -type f | wc -l | tr -d ' ') fonts"

# S4.3.2: single-process mode loads the wineserver as a library from Wine's bin folder, and
# finds its entry points by name.
server_library="$install/bin/wineserver.so"
[ -f "$server_library" ] || fail "bin/wineserver.so is missing."
for entry in init run connect stop terminate; do
    nm -gU "$server_library" | grep -q " ___wine_paneport_server_$entry\$" \
        || fail "bin/wineserver.so does not export __wine_paneport_server_$entry."
done
say "bin/wineserver.so exports the five entry points of single-process mode"

# bin/wine is Wine's launcher, which execs the loader in lib/wine/aarch64-unix as the program's
# process. macOS kills an arm64 executable whose segments are not aligned to its 16 KiB pages.
# It zeroes x18 on every return to user mode, as iOS does, unless the main executable names the
# macOS 12 SDK or an older one. The loader must not name such an SDK: the fork keeps the TEB
# pointer in the thread's TSD, and the cases of multi mode must run under the rule of the device,
# so that a use of x18 that is left in a PE module shows (docs/design/runtime-ios.md section 6).
for loader in "$install/bin/wine" "$install/lib/wine/aarch64-unix/wine"; do
    [ -f "$loader" ] || fail "${loader#"$install/"} is missing."
    name=${loader#"$install/"}
    sdk=$(vtool -show-build "$loader" 2>/dev/null | awk '$1 == "sdk" { print $2 }' | head -n 1)
    # The list is captured first, because a loop over a command substitution ignores its status:
    # an otool that fails or lists nothing would leave nothing to check.
    segments=$(otool -l "$loader" | awk '$1 == "vmaddr" { print $2 }') \
        || fail "otool cannot read the segments of $name."
    [ -n "$segments" ] || fail "otool lists no segment of $name."
    misaligned=0
    for address in $segments; do
        [ $((address % 16384)) -eq 0 ] || misaligned=$((misaligned + 1))
    done
    say "$name: SDK version ${sdk:-unknown}, $misaligned segments not aligned to 16 KiB"
    [ "$misaligned" -eq 0 ] || fail "$name has segments that macOS will not map."
done
case ${sdk%%.*} in
    '' | *[!0-9]*) fail "vtool shows no SDK version of lib/wine/aarch64-unix/wine." ;;
esac
[ "${sdk%%.*}" -ge 13 ] \
    || fail "lib/wine/aarch64-unix/wine names SDK $sdk, so macOS would keep x18 for it, which iOS never does."

# S4.2.2: every module that the build made for a PE architecture is installed in that
# architecture's folder, and a sample of modules has the machine type of its folder. The folders
# are those of the architectures that configure's --enable-archs names: arm64ec and aarch64
# share aarch64-windows, whose libraries are ARM64X files, and i386 has i386-windows. A folder
# that the install left out fails the check.
readobj="$LLVM_MINGW/bin/llvm-readobj"
problems=0
for arch in aarch64-windows i386-windows; do
    folder="$install/lib/wine/$arch"
    if [ ! -d "$folder" ]; then
        say "$arch: the folder is missing" >&2
        problems=1
        continue
    fi
    built_list=$(cd "$work" && find dlls programs -path "*/$arch/*" -type f \
        \( -name '*.dll' -o -name '*.exe' -o -name '*.drv' -o -name '*.sys' -o -name '*.acm' \
        -o -name '*.cpl' -o -name '*.ocx' -o -name '*.tlb' -o -name '*.ax' -o -name '*.ds' \
        -o -name '*.com' -o -name '*.msstyles' -o -name '*.vxd' -o -name '*.dll16' \
        -o -name '*.exe16' -o -name '*.drv16' -o -name '*.mod16' \) -exec basename {} \; | sort -u)
    installed_list=$(cd "$folder" && find . -maxdepth 1 -type f -exec basename {} \; | sort -u)
    missing=$(comm -23 <(printf '%s\n' "$built_list") <(printf '%s\n' "$installed_list") | sed '/^$/d')
    count=$(printf '%s\n' "$installed_list" | sed '/^$/d' | wc -l | tr -d ' ')
    say "$arch: $count modules installed"
    if [ -n "$missing" ]; then
        printf '%s\n' "$missing" | sed "s/^/build-wine: $arch: built but not installed: /" >&2
        problems=1
    fi
    # The 64-bit libraries are hybrid ARM64X files, which hold the ARM64EC code that FEX runs;
    # the programs, such as wineboot.exe, are plain ARM64 and exist for that architecture only.
    samples="ntdll.dll kernel32.dll kernelbase.dll ucrtbase.dll user32.dll"
    programs=""
    case "$arch" in
        aarch64-windows) expected=IMAGE_FILE_MACHINE_ARM64X programs="wineboot.exe" ;;
        i386-windows) expected=IMAGE_FILE_MACHINE_I386 ;;
        *) expected="" ;;
    esac
    # shellcheck disable=SC2086 # The sample names are words of their own.
    for module in $samples $programs; do
        if [ ! -f "$folder/$module" ]; then
            say "$arch: $module is missing" >&2
            problems=1
            continue
        fi
        headers=$("$readobj" --file-headers "$folder/$module")
        machine=$(printf '%s\n' "$headers" | sed -n 's/^ *Machine: \([A-Z0-9_]*\).*/\1/p' | head -n 1)
        # The dump is read whole before it is searched, because a pipe into grep -q would end
        # llvm-readobj early under pipefail.
        load_config=$("$readobj" --coff-load-config "$folder/$module" 2>/dev/null || true)
        hybrid=""
        if [[ $load_config =~ CHPEMetadata(Pointer)?:\ 0x0*[1-9A-Fa-f] ]]; then
            hybrid=", with ARM64EC code (CHPE metadata)"
        fi
        say "$arch: $module is $machine$hybrid"
        wanted=$expected
        case " $programs " in
            *" $module "*) wanted=IMAGE_FILE_MACHINE_ARM64 ;;
        esac
        if [ -n "$wanted" ] && [ "$machine" != "$wanted" ]; then
            say "$arch: $module should be $wanted" >&2
            problems=1
        fi
    done
done
[ "$problems" -eq 0 ] || fail "the installed PE modules are incomplete or of the wrong machine type; see above."

# S4.4.5: no native PE module names x18 or has a TLS directory, since iOS zeroes x18 and the
# fork keeps the TEB pointer in the thread's TSD (docs/design/runtime-ios.md section 6). The one
# function that is allowed saves x18 with the other registers of a context. And no object,
# archive or module holds the symbol of FFmpeg's crc.S for ARM64, which is under the GPL and
# which the fork leaves out (docs/design/runtime-macos-harness.md section 10).
checked=$(date +%s)
"$pe_check" --allow 'ntdll.dll:RtlCaptureContext' \
    --forbid-symbol ff_crc32_aarch64 --objects "$work" "$install/lib/wine/aarch64-windows" \
    || fail "the PE modules failed the checks of eng/mac/check-pe-modules.sh; see above."
say "checked the native PE modules in $(($(date +%s) - checked)) s"

# The font that was fetched before the build goes beside Wine's own.
cp "$cjk_font" "$install/share/wine/fonts/" \
    || fail "the font cannot be put into $install/share/wine/fonts."
say "ready"
