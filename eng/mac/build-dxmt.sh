#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds DXMT, which implements Direct3D 10 and 11 on Metal, from the fork in
# external/Paneport-dxmt (S5.2.1, docs/design/graphics-dxmt.md).
#
#   eng/mac/build-dxmt.sh [--platform macos|ios] [--jobs <n>]
#
#   macos  the PE modules d3d11.dll, dxgi.dll, d3d10core.dll and winemetal.dll, as ARM64X files
#          for 64-bit programs and as i386 files for 32-bit ones (S7.0.4), with their linker maps,
#          and the Unix side winemetal.so for macOS, which serves both. Needs Wine's install in
#          $PANEPORT_BUILD_DIR/wine/install and LLVM 15 for macOS (eng/mac/build-llvm.sh). They go
#          to $PANEPORT_BUILD_DIR/dxmt/install/aarch64-windows, i386-windows and aarch64-unix.
#   ios    only the Unix side winemetal.so, for iOS devices. Needs the Unix side of Wine for iOS
#          in $PANEPORT_BUILD_DIR/wine-ios/unix (eng/mac/build-wine-ios.sh), the headers of Wine's
#          install in $PANEPORT_BUILD_DIR/wine/install, since the build for iOS installs none, and
#          LLVM 15 for iOS. It goes to $PANEPORT_BUILD_DIR/dxmt-ios/unix.
#
# $PANEPORT_BUILD_DIR is build/ in the repository by default. Each run starts from an empty build
# tree. The fork tools come from eng/mac/bootstrap.sh --forks: Meson, Ninja and Python on the
# PATH, and llvm-mingw's folder in LLVM_MINGW. Xcode's Metal toolchain compiles DXMT's own Metal
# functions. The script fetches the fork's submodule of DirectX headers. Bash 3.2 (C-0010
# section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-dxmt: %s\n' "$*"
}

fail() {
    printf 'build-dxmt: %s\n' "$*" >&2
    exit 1
}

jobs=$(sysctl -n hw.ncpu 2>/dev/null || echo 4)
platform=macos
usage="Usage: eng/mac/build-dxmt.sh [--platform macos|ios] [--jobs <n>]"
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
                macos|ios) platform=$2 ;;
                *) fail "unknown platform $2. $usage" ;;
            esac
            shift 2
            ;;
        *) fail "unknown option $1. $usage" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail "this script builds for Apple platforms and needs macOS."
source="$repo/external/Paneport-dxmt"
[ -f "$source/meson.build" ] || fail "the DXMT fork is not checked out. Fetch it with: git \
submodule update --init --depth 1 external/Paneport-dxmt"
build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
llvm="$build_dir/llvm/install/$platform"
wine="$build_dir/wine/install"
[ -f "$llvm/lib/libLLVMCore.a" ] || fail "LLVM 15 is not built for $platform. Run: eng/mac/build-llvm.sh --platform $platform"
xcrun metal --version > /dev/null 2>&1 \
    || fail "Xcode has no Metal toolchain. Install it with: xcodebuild -downloadComponent MetalToolchain"

# The other submodules of the fork stay unfetched (docs/design/forks.md section 7).
git -C "$source" submodule update --init --depth 1 -- include/native/directx

commit=$(git -C "$source" rev-parse HEAD)
say "DXMT fork at $commit, for $platform"

# xcrun metal records the absolute path of each Metal source in the AIR that the shader converter
# embeds, whatever path Meson gives it, and the scan of the apps fails on this checkout's path
# (C-0009 section 6). So Meson builds from a copy of the fork in a fixed folder that names no
# machine and is the same on every one; two builds of DXMT on one Mac cannot run at once. The
# version that DXMT prints still comes from the fork's history, through GIT_DIR.
copy=/tmp/paneport-dxmt-source
git_dir=$(git -C "$source" rev-parse --absolute-git-dir)
rm -rf "$copy"
mkdir -p "$copy"
(cd "$source" && tar --exclude .git -cf - .) | (cd "$copy" && tar -xf -)
say "meson $(meson --version); ninja $(ninja --version); $(xcrun metal --version | head -n 1)"

pe_check="$repo/eng/mac/check-pe-modules.sh"
# eng/mac/cache-keys.sh looks for this line as it is, without an indent.
pe_check_sha256=22cb98cb633109352e152e002c94fd3aa3530550431ed0e8497cfc69e9da1598
thunk_check="$repo/eng/mac/check-entry-thunks.sh"
# The same line for the check that only DXMT needs, the one C++ module that x86-64 programs call.
thunk_check_sha256=579d534419d94b34ab9d9233f7df65ad1d1b10fac6b62c6d5d6fbf288b8111cc

if [ "$platform" = macos ]; then
    [ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."
    for target in arm64ec i686; do
        [ -x "$LLVM_MINGW/bin/$target-w64-mingw32-clang" ] || fail "LLVM_MINGW does not name an llvm-mingw folder."
    done
    [ -x "$wine/bin/winebuild" ] || fail "Wine is not built. Run: eng/mac/build-wine.sh"
    # As in eng/mac/build-fex.sh: the script's hash makes the cache key follow the checks below.
    [ "$(shasum -a 256 "$pe_check" | cut -d ' ' -f 1)" = "$pe_check_sha256" ] \
        || fail "eng/mac/check-pe-modules.sh has changed: write its new SHA-256 into pe_check_sha256 \
in this script, in eng/mac/build-fex.sh and in eng/mac/build-wine.sh, so that the caches of the \
fork builds follow it."
    [ "$(shasum -a 256 "$thunk_check" | cut -d ' ' -f 1)" = "$thunk_check_sha256" ] \
        || fail "eng/mac/check-entry-thunks.sh has changed: write its new SHA-256 into \
thunk_check_sha256 in this script, so that the cache of DXMT's build follows it."
    work="$build_dir/dxmt/build"
    work_i386="$build_dir/dxmt/build-i386"
    out="$build_dir/dxmt/install"
    export PATH="$LLVM_MINGW/bin:$PATH"
    # The Unix side is built for the Mac that builds, so this sets its oldest macOS.
    export MACOSX_DEPLOYMENT_TARGET=14.0
    set -- --cross-file "$source/build-arm64ec.txt" "-Dwine_install_path=$wine"
else
    wine_unix="$build_dir/wine-ios/unix"
    [ -f "$wine_unix/ntdll.so" ] || fail "the Unix side of Wine for iOS is not built. Run: eng/mac/build-wine-ios.sh"
    [ -d "$wine/include/wine" ] || fail "Wine's headers are not installed. Run: eng/mac/build-wine.sh"
    work="$build_dir/dxmt-ios/build"
    out="$build_dir/dxmt-ios/unix"
    set -- --cross-file "$source/build-ios.txt" "-Dwine_ios_unix_path=$wine_unix" \
        "-Dwine_install_path=$wine"
fi

# This checkout's folders are mapped out of what the compilers write (C-0009 section 6): the scan of
# the apps fails on the job's checkout, which the absolute paths of LLVM's installed headers and of
# the Wine headers carry. An argument on Meson's command line replaces the cross file's value of the
# same option, so the cross file's own arguments come first. The Unix side for macOS is built for
# the build machine, whose options carry the prefix build.
case $repo$LLVM_MINGW in
    *[\'[:space:]]*) fail "the path of the repository or of llvm-mingw holds a quote or a space." ;;
esac
map="'-ffile-prefix-map=$repo/='"
cross_args() {
    local value
    value=$(sed -n "s/^$1 = \[\(.*\)\]\$/\1/p" "$2")
    [ -n "$value" ] || fail "$2 sets no $1, which this script extends."
    printf '%s' "$value"
}
if [ "$platform" = macos ]; then
    tools="'-ffile-prefix-map=$LLVM_MINGW=llvm-mingw'"
    # The 32-bit side's cross file sets no arguments of its own.
    ! grep -E '^c(pp)?_args' "$source/build-win32.txt" \
        || fail "$source/build-win32.txt sets arguments, which this script would replace."
    args_i386="[$map, $tools]"
    set -- "$@" "-Dc_args=[$(cross_args c_args "$source/build-arm64ec.txt"), $map, $tools]" \
        "-Dcpp_args=[$(cross_args cpp_args "$source/build-arm64ec.txt"), $map, $tools]" \
        "-Dbuild.c_args=[$map]" "-Dbuild.cpp_args=[$map]"
else
    # At -O3 the compiler joins the static variables of a file into one, _MergedGlobals, and their
    # names are gone. eng/mac/check-unix-state.sh needs them.
    names="'-mno-global-merge'"
    set -- "$@" "-Dc_args=[$(cross_args c_args "$source/build-ios.txt"), $map, $names]" \
        "-Dcpp_args=[$(cross_args cpp_args "$source/build-ios.txt"), $map, $names]"
fi

# Sets up and builds the copy of the fork in the folder $1, with the rest as Meson's arguments. The
# logs are $1.setup.log and $1.build.log, beside the folder.
build_tree() {
    local folder=$1 started
    shift
    rm -rf "$folder"
    mkdir -p "$folder"
    started=$(date +%s)
    if ! GIT_DIR="$git_dir" meson setup "$@" --buildtype release "$folder" "$copy" > "$folder.setup.log" 2>&1; then
        tail -n 60 "$folder.setup.log" >&2
        fail "Meson's setup of $(basename "$folder") failed; the end of its output is above."
    fi
    # Which link arguments Meson's tests refused, since a refused one is left out without a word.
    grep -E 'supports link arguments? .*: NO' "$folder.setup.log" | sed 's/^/build-dxmt: /' || true
    if ! GIT_DIR="$git_dir" ninja -C "$folder" -j "$jobs" > "$folder.build.log" 2>&1; then
        grep -n -E 'error:|undefined symbol|Undefined symbols' "$folder.build.log" | head -n 60 >&2 || true
        tail -n 40 "$folder.build.log" >&2
        fail "$(basename "$folder") failed; its first errors and the end of its output are above."
    fi
    say "$(basename "$folder"): built in $(($(date +%s) - started)) s"
}

rm -rf "$out"
mkdir -p "$out"
build_tree "$work" "$@" "-Dnative_llvm_path=$llvm"
if [ "$platform" = macos ]; then
    # Only PE modules: the Unix side above serves 32-bit programs too, through a second call table.
    build_tree "$work_i386" --cross-file "$source/build-win32.txt" "-Dwine_install_path=$wine" \
        "-Dc_args=$args_i386" "-Dcpp_args=$args_i386" "-Dbuild.c_args=[$map]" "-Dbuild.cpp_args=[$map]"
fi

# The paths below a home or temporary folder that a file still names, for the log, as in
# eng/mac/build-fex.sh. What is left comes from llvm-mingw's prebuilt C++ runtime and mingw-w64's
# runtime, which llvm-mingw's own release build compiled on a GitHub runner; the scan of the apps
# decides (docs/design/release-engineering.md section 9.5). A path of this checkout fails, with
# the text around it, since no allow-list entry can excuse it.
report_paths() {
    local file=$1 label=$2 pattern
    LC_ALL=C grep -a -o -i -E '[ -~]{0,40}([a-z]:[\/]+(users|documents and settings)[\/]+[^\/ "<>|:*?]+|/users/[^/ "<>]+|/home/[^/ "<>]+|/var/folders/[^ "<>]+|/private/var/[^ "<>]+)[ -~]{0,40}' "$file" \
        | sort -u | sed "s|^|build-dxmt: $label names a path in: |" || true
    pattern=$(printf '%s' "$repo" | sed 's/[.[\*^$()+?{|]/\&/g')
    if LC_ALL=C grep -a -q -E "$pattern" "$file"; then
        LC_ALL=C grep -a -o -E "[ -~]{0,60}$pattern[ -~]{0,100}" "$file" | sort -u \
            | sed "s|^|build-dxmt: $label holds this checkout's path in: |" >&2 || true
        fail "$label holds this checkout's path $repo; see above."
    fi
}

# winemetal.so: arm64 code for the platform, and an install name that package-wine-frameworks.sh
# can change.
check_unix() {
    local file=$1 expected_platform=$2 expected_minos=$3 build found minos
    [ "$(lipo -archs "$file")" = arm64 ] || fail "winemetal.so holds $(lipo -archs "$file"), not arm64 alone."
    build=$(vtool -show-build "$file")
    found=$(printf '%s\n' "$build" | awk '$1 == "platform" { print $2; exit }')
    minos=$(printf '%s\n' "$build" | awk '$1 == "minos" { print $2; exit }')
    [ "$found" = "$expected_platform" ] || fail "winemetal.so is built for platform ${found:-none}, not $expected_platform."
    [ "$minos" = "$expected_minos" ] || fail "winemetal.so names the minimum ${minos:-none}, not $expected_minos."
    otool -D "$file" | grep -qx '@rpath/winemetal.so' || fail "winemetal.so's install name is not @rpath/winemetal.so."
    say "winemetal.so: platform $found, minimum $minos, $(wc -c < "$file" | tr -d ' ') bytes"
    otool -L "$file" | tail -n +2 | awk '{ print $1 }' | sed 's/^/build-dxmt: winemetal.so links /'
}

# The library of DXMT's own Metal functions, in winemetal.so: its platform and oldest system, and
# the AIR and Metal language versions of each function (docs/design/graphics-dxmt.md section 3).
# The numbers are little-endian: the header's are the platform, the library's version, the type,
# the system and its version; those of a VERS tag are its size, AIR 2.6 and Metal 3.1.
check_shader_library() {
    local file=$1 header=$2 library
    library=$(find "$work" -name dxmt_command.metallib | head -n 1)
    [ -n "$library" ] || fail "the build made no dxmt_command.metallib."
    perl -e '
        use strict;
        my ($library, $module, $header) = @ARGV;
        my ($bytes, $holder) = map { local $/; open(my $in, "<:raw", $_) or die "cannot read $_\n"; <$in> } $library, $module;
        die "its header is " . unpack("H32", $bytes) . ", not $header\n" if unpack("H32", $bytes) ne $header;
        my @versions = map { unpack("H*", $_) } $bytes =~ /VERS(.{10})/gs;
        die "it has no function with a version\n" if !@versions;
        for (@versions) { die "a function has the versions $_\n" if $_ ne "08000200060003000100"; }
        die "winemetal.so does not hold it\n" if index($holder, $bytes) < 0;
        printf "build-dxmt: the shader library names Metal 3.1 and AIR 2.6 in %d functions\n", scalar @versions;
    ' "$library" "$file" "$header" || fail "DXMT's shader library is not the recorded one; see above."
}

if [ "$platform" = ios ]; then
    cp "$work/src/winemetal/unix/winemetal.so" "$out/winemetal.so"
    check_unix "$out/winemetal.so" IOS 26.0
    check_shader_library "$out/winemetal.so" 4d544c42010002000700008211000000
    report_paths "$out/winemetal.so" winemetal.so
    say "ready: $out"
    exit 0
fi

mkdir -p "$out/aarch64-unix"
cp "$work/src/winemetal/unix/winemetal.so" "$out/aarch64-unix/winemetal.so"
check_unix "$out/aarch64-unix/winemetal.so" MACOS 14.0
check_shader_library "$out/aarch64-unix/winemetal.so" 4d544c4201800200070000810e000000
report_paths "$out/aarch64-unix/winemetal.so" winemetal.so

# DXMT's Unix side finds the functions of the display driver by this name in the process.
nm -gU "$wine/lib/wine/aarch64-unix/wineios.so" | grep ' _iosdrv_metal_functions$' > /dev/null \
    || fail "wineios.so does not export iosdrv_metal_functions."

# The objects that the review of docs/design/forks.md section 9 covers: public domain, but for
# cinitexe.o, dllmain.o and uuid.o, which are under ZPL-2.1, and gdtoa's objects under its notice,
# which the statically linked C++ library takes with the printf family of mingw-w64. Another one
# needs its notice first.
reviewed=" libmingw32_a-cinitexe.o libmingw32_a-gccmain.o libmingw32_a-pseudo-reloc-list.o \
libmingw32_a-pseudo-reloc.o libmingwex_a-arm64ec_icall.o libmingwex_a-chpe.o libmingwex_a-dllmain.o \
libmingwex_a-loadcfg.o libmingwex_a-mingw_cfguard_support.o libucrt_extra_a-ucrt___local_stdio_printf_options.o \
libucrt_extra_a-ucrt_fprintf.o libucrt_extra_a-ucrt_snprintf.o libucrt_extra_a-ucrt_swprintf.o \
libucrt_extra_a-ucrt_vfprintf.o libuuid_a-uuid.o \
libmingwex_a-mingw_fprintf.o libmingwex_a-mingw_snprintf.o libmingwex_a-mingw_vfprintf.o \
libmingwex_a-mingw_vsnprintf.o libmingwex_a-mingw_pformat.o \
libmingwex_a-dmisc.o libmingwex_a-dtoa.o libmingwex_a-g__fmt.o libmingwex_a-g_dfmt.o \
libmingwex_a-g_ffmt.o libmingwex_a-g_xfmt.o libmingwex_a-gdtoa.o libmingwex_a-gethex.o \
libmingwex_a-gmisc.o libmingwex_a-hd_init.o libmingwex_a-hexnan.o libmingwex_a-misc.o \
libmingwex_a-smisc.o libmingwex_a-strtodg.o libmingwex_a-strtodnrp.o libmingwex_a-strtof.o \
libmingwex_a-strtopx.o libmingwex_a-sum.o libmingwex_a-ulp.o \
libmingwex_a-btowc.o libmingwex_a-wctob.o libmingwex_a-wcstof.o libmingwex_a-wcstold.o \
libmingwex_a-mingw_wcstold.o libucrt_extra_a-ucrt___local_stdio_scanf_options.o \
libucrt_extra_a-ucrt_sscanf.o libucrt_extra_a-ucrt_vsnprintf.o "
# Those that only the i386 modules take: the toolchain's start-up objects, which the ARM64X modules
# must not have, since they reach the TEB through x18; and, because the i386 C++ library calls
# mingw-w64's own printf and scanf families, more of those. mingw_sformat.o, mingw_sscanf.o and
# mingw_vsscanf.o are under ZPL-2.1, the others in the public domain.
reviewed_i386="$reviewed dllcrt2.o crtbegin.o crtend.o libmingw32_a-crtdll_atexit_register.o \
libmingw32_a-mingw_dll_ctors_dtors.o libmingw32_a-mingw_helpers.o libmingw32_a-natstart.o \
libmingwex_a-mingw_sformat.o libmingwex_a-mingw_sscanf.o libmingwex_a-mingw_vsscanf.o \
libmingwex_a-mingw_swprintf.o libmingwex_a-mingw_vswprintf.o libmingwex_a-mingw_wpformat.o \
libucrt_extra_a-ceilf.o libucrt_extra_a-ucrt_ms_fwprintf.o "

readobj="$LLVM_MINGW/bin/llvm-readobj"
# Copies the PE modules of a build into the install, with their linker maps, and checks them.
#   $1  the folder of the install, whose name is also that of Wine's modules beside which they go
#   $2  the build's folder          $3  the machine type      $4  the section alignment
#   $5  what the names of the maps start with                 $6  the runtime objects to accept
check_modules() {
    local folder=$1 build=$2 wanted_machine=$3 wanted_alignment=$4 prefix=$5 accepted=$6
    local module name file map headers machine alignment imports import inputs objects object
    local runtime="" unreviewed=""
    mkdir -p "$out/$folder"
    for module in d3d11:d3d11 dxgi:dxgi d3d10:d3d10core winemetal:winemetal; do
        name=${module#*:}
        file="$out/$folder/$name.dll"
        map="$out/$prefix$name.map"
        cp "$build/src/${module%%:*}/$name.dll" "$file"
        cp "$build/src/${module%%:*}/$name.map" "$map"
        report_paths "$file" "$folder/$name.dll"
        headers=$("$readobj" --file-headers "$file")
        machine=$(printf '%s\n' "$headers" | sed -n 's/^ *Machine: \([A-Z0-9_]*\).*/\1/p' | head -n 1)
        alignment=$(printf '%s\n' "$headers" | sed -n 's/^ *SectionAlignment: \([0-9]*\).*/\1/p' | head -n 1)
        [ "$machine" = "$wanted_machine" ] \
            || fail "$folder/$name.dll has the machine type ${machine:-unknown}, not $wanted_machine."
        [ "$alignment" = "$wanted_alignment" ] \
            || fail "$folder/$name.dll has the section alignment ${alignment:-unknown}, not $wanted_alignment."
        # Wine takes a module of its own folders only with this signature, which winebuild --builtin
        # writes after the DOS header.
        [ "$(dd if="$file" bs=1 skip=64 count=16 2> /dev/null)" = "Wine builtin DLL" ] \
            || fail "$folder/$name.dll is not marked as a builtin of Wine."
        # A module may import only what Wine or DXMT itself has. The C++ runtime is linked in.
        imports=$("$readobj" --coff-imports "$file" | sed -n 's/^ *Name: \(.*\.[A-Za-z]*\)$/\1/p' | tr '[:upper:]' '[:lower:]' | sort -u)
        [ -n "$imports" ] || fail "$folder/$name.dll imports nothing, or llvm-readobj changed its output."
        say "$folder/$name.dll imports $(printf '%s' "$imports" | tr '\n' ' ')"
        for import in $imports; do
            case "$import" in
                api-ms-win-crt-*) ;;
                *) [ -f "$wine/lib/wine/$folder/$import" ] || [ -f "$build/src/${import%.dll}/$import" ] \
                    || fail "$folder/$name.dll imports $import, which neither Wine nor DXMT has." ;;
            esac
        done
        # As in eng/mac/build-fex.sh: the members of mingw-w64's runtime that the link took, and its
        # start-up objects, which lie beside the libraries.
        inputs=$(sed -n -E 's/^[0-9A-Fa-f]+ +[0-9A-Fa-f]+ +[0-9]+ +([^ ].*):\([^)]*\)$/\1/p' "$map" \
            | sed 's|.*/||' | sort -u)
        [ -n "$inputs" ] || fail "the linker map of $folder/$name.dll names no input file."
        runtime="$runtime
$(printf '%s\n' "$inputs" | grep -E '^(lib[a-z0-9]*_lib[a-z0-9_]*_a-.*|(dll)?crt[a-z0-9]*\.o)$' || true)"
        say "$folder/$name.dll: $machine, $(wc -c < "$file" | tr -d ' ') bytes, $(printf '%s\n' "$inputs" | wc -l | tr -d ' ') input files"
    done
    objects=$(printf '%s\n' "$runtime" | sed '/^$/d' | sort -u)
    for object in $objects; do
        case "$accepted" in
            *" ${object#lib*_} "*) ;;
            *) unreviewed="$unreviewed $object" ;;
        esac
    done
    [ -z "$unreviewed" ] || fail "the links of $folder took objects of mingw-w64's runtime that the \
review of docs/design/forks.md section 9 does not cover:$unreviewed."
    say "objects of mingw-w64's runtime in $folder: $(printf '%s\n' "$objects" | wc -l | tr -d ' '), all reviewed:"
    printf '%s\n' "$objects" | sed 's/^/build-dxmt:   /'
}
check_modules aarch64-windows "$work" IMAGE_FILE_MACHINE_ARM64X 16384 "" "$reviewed"
# Wine's own i386 modules have the section alignment 4096 too.
check_modules i386-windows "$work_i386" IMAGE_FILE_MACHINE_I386 4096 i386- "$reviewed_i386"

# The rules of docs/design/runtime-ios.md section 6 for the modules that run natively: no use of x18
# and no TLS directory. FEX translates the i386 ones, whose TLS works as on Windows. The
# function that is allowed belongs to the libunwind that llvm-mingw ships built: it saves the whole
# register context, x18 among it, and reads nothing through it.
"$pe_check" --allow 'd3d11.dll:unw_getcontext' --allow 'dxgi.dll:unw_getcontext' \
    --allow 'd3d10core.dll:unw_getcontext' "$out/aarch64-windows" \
    || fail "DXMT's PE modules failed the checks of eng/mac/check-pe-modules.sh; see above."

# An x86-64 program must reach DXMT's functions with its arguments in their places, in the modules
# and in every object file, of which the linker takes one or another. The check proves itself first.
# The two names allowed stand for different code, but only functions inside DXMT and libc++ have
# them: with the first, ArgumentEncodingContext's access and flushCommands beside a stream's
# seekoff, and with the second a map and std::format. No x86-64 program calls one.
"$thunk_check" --self-test || fail "eng/mac/check-entry-thunks.sh failed its self-test; see above."
# shellcheck disable=SC2016 # The dollar signs belong to the names of the thunks.
"$thunk_check" --allow '$ientry_thunk$cdecl$m16$i8i8i8i8' --allow '$ientry_thunk$cdecl$v$i8m16' \
    "$out/aarch64-windows" "$work/src" "$work/libs" \
    || fail "a thunk of DXMT does not fit every function of its name; see above. When it moves the \
arguments, mark the class that the functions return with [[clang::trivial_abi]]."
say "ready: $out"
