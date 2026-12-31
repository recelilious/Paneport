#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Lays out the Wine runtime of an app bundle (C-0009 section 4, S4.4.2): each Unix library of
# the Wine fork as a framework of its own, Wine's PE modules with FEX's module, Wine's NLS files and
# Wine's fonts.
#
#   eng/mac/package-wine-frameworks.sh --unix <folder> --pe <folder> --nls <folder> \
#       --fonts <folder> --identifier <bundle identifier> --out <folder> [--pe32 <folder>] [--fex <file>] \
#       [--dxmt <folder>] \
#       [--dxmt-unix <folder>] [--strip <llvm-strip>] [--template <folder>] [--platform ios|macos]
#
#   --unix    a folder of <module>.so files, such as eng/mac/build-wine-ios.sh's, or the
#             lib/wine/aarch64-unix folder of a macOS install together with its wineserver.so
#   --pe      the folder of the PE modules, such as lib/wine/aarch64-windows of a Wine install
#   --pe32    the folder of the i386 PE modules, lib/wine/i386-windows of the same install, for
#             32-bit programs (S7.3.6); without it the tree has none
#   --nls     the folder of the NLS files, share/wine/nls of an install
#   --fonts   the folder of Wine's own fonts, share/wine/fonts of an install
#   --fex     FEX's libarm64ecfex.dll, which goes among the PE modules; its libwow64fex.dll, the
#             module for 32-bit programs, must be beside it and goes with it
#   --dxmt    the folder of DXMT's PE modules, build/dxmt/install/aarch64-windows, which replace
#             Wine's modules of the same names; with --pe32, the folder i386-windows beside it must
#             hold the i386 ones, which replace those of --pe32 (S7.0.4)
#   --dxmt-unix  the folder of DXMT's winemetal.so for the platform, which joins those of --unix
#   --strip   llvm-strip of the pinned llvm-mingw, which removes the debug sections of the PE
#             modules in the copies (about 1.6 GB of 748 ARM64 modules)
#   --template  the template prefix that eng/mac/make-template-prefix.sh made, which becomes
#             wine/prefix-template (S4.4.6); without it the tree has none
#   --out     the folder that gets the tree below; it is removed first
#   --platform  the platform that the libraries must be built for: ios, the default, expects
#             iOS devices with iOS 26.0 as the oldest version; macos is for the harness's tree of
#             the same shape (docs/design/runtime-macos-harness.md section 5.5)
#
# The result, which the app embeds as Frameworks/ and wine/ (docs/design/ios-app-head.md
# section 11):
#
#   <out>/Frameworks/wine_<module>.framework/wine_<module> and Info.plist, one for each library
#   <out>/wine/aarch64-windows/    the PE modules, ARM64 and ARM64X, with FEX's two and DXMT's
#   <out>/wine/i386-windows/       the i386 PE modules, with --pe32, and DXMT's among them
#   <out>/wine/nls/                the NLS files
#   <out>/wine/fonts/              Wine's fonts (docs/design/fonts.md)
#   <out>/wine/prefix-template/    the template prefix, with --template
#
# The Wine build links each library as @rpath/<module>.so with the run path @loader_path/. Here
# the install name becomes @rpath/wine_<module>.framework/wine_<module>, each dependency on
# another library of the folder is changed the same way, and the one run path is
# @loader_path/.., the folder of the frameworks, so that every library finds its siblings
# wherever its loader sits and the app's own run paths do not matter. install_name_tool needs
# room in the header of each library, which the builds' -headerpad_max_install_names gives; each
# binary is signed ad hoc again after the change, and eng/mac/sign-adhoc.sh signs the frameworks
# as part of the app. Bash 3.2 (C-0010 section 1).

set -euo pipefail

say() {
    printf 'package-wine-frameworks: %s\n' "$*"
}

fail() {
    printf 'package-wine-frameworks: %s\n' "$*" >&2
    exit 1
}

usage="Usage: eng/mac/package-wine-frameworks.sh --unix <folder> --pe <folder> --nls <folder> --fonts <folder> --identifier <id> --out <folder> [--pe32 <folder>] [--fex <file>] [--dxmt <folder>] [--dxmt-unix <folder>] [--strip <llvm-strip>] [--template <folder>] [--platform ios|macos]"
unix=""
pe=""
pe32=""
nls=""
fonts=""
template=""
dxmt=""
dxmt_unix=""
fex=""
strip=""
identifier=""
out=""
platform=ios
while [ $# -gt 0 ]; do
    [ $# -ge 2 ] || fail "$1 needs a value. $usage"
    case "$1" in
        --unix) unix=$2 ;;
        --pe) pe=$2 ;;
        --pe32) pe32=$2 ;;
        --nls) nls=$2 ;;
        --fonts) fonts=$2 ;;
        --template) template=$2 ;;
        --fex) fex=$2 ;;
        --dxmt) dxmt=$2 ;;
        --dxmt-unix) dxmt_unix=$2 ;;
        --strip) strip=$2 ;;
        --identifier) identifier=$2 ;;
        --out) out=$2 ;;
        --platform) platform=$2 ;;
        *) fail "unknown option $1. $usage" ;;
    esac
    shift 2
done
[ -n "$unix" ] && [ -n "$pe" ] && [ -n "$nls" ] && [ -n "$fonts" ] && [ -n "$identifier" ] && [ -n "$out" ] \
    || fail "an option is missing. $usage"
case $platform in
    ios) wanted_platform=IOS ;;
    macos) wanted_platform=MACOS ;;
    *) fail "--platform is ios or macos, not $platform." ;;
esac
[ "$(uname -s)" = Darwin ] || fail "this script needs macOS."
[ -d "$unix" ] || fail "$unix is not a folder."
[ -d "$pe" ] || fail "$pe is not a folder."
[ -z "$pe32" ] || [ -d "$pe32" ] || fail "$pe32 is not a folder."
[ -d "$nls" ] || fail "$nls is not a folder."
[ -d "$fonts" ] || fail "$fonts is not a folder."
fex_wow64=""
if [ -n "$fex" ]; then
    fex_wow64="$(dirname "$fex")/libwow64fex.dll"
    [ -f "$fex" ] || fail "$fex is not a file."
    [ -f "$fex_wow64" ] || fail "$fex has no libwow64fex.dll beside it."
fi
dxmt_i386=""
if [ -n "$dxmt" ]; then
    [ -f "$dxmt/d3d11.dll" ] || fail "$dxmt holds no d3d11.dll."
    if [ -n "$pe32" ]; then
        dxmt_i386="$(dirname "$dxmt")/i386-windows"
        [ -f "$dxmt_i386/d3d11.dll" ] || fail "$dxmt has no i386-windows/d3d11.dll beside it, which --pe32 needs."
    fi
fi
[ -z "$dxmt_unix" ] || [ -f "$dxmt_unix/winemetal.so" ] || fail "$dxmt_unix holds no winemetal.so."
[ -z "$template" ] || [ -f "$template/paneport-template.json" ] || fail "$template is no template prefix: it has no paneport-template.json."
[ -z "$strip" ] || [ -x "$strip" ] || fail "$strip is not a program."
case $identifier in
    *[!A-Za-z0-9.-]* | '') fail "the bundle identifier $identifier has a character that one may not." ;;
esac
case $out in
    /*) ;;
    *) out="$PWD/$out" ;;
esac
case $out in
    / | */. | */..) fail "--out would remove $out, which is no folder of its own." ;;
esac

modules=""
for library in "$unix"/*.so ${dxmt_unix:+"$dxmt_unix/winemetal.so"}; do
    [ -f "$library" ] || continue
    modules="$modules $(basename "$library" .so)"
done
[ -n "$modules" ] || fail "$unix holds no .so library."
say "libraries:$modules"

rm -rf "$out"
mkdir -p "$out/Frameworks" "$out/wine/aarch64-windows" "$out/wine/nls" "$out/wine/fonts"

problems=0
problem() {
    printf 'package-wine-frameworks: %s\n' "$*" >&2
    problems=$((problems + 1))
}

for module in $modules; do
    framework="$out/Frameworks/wine_$module.framework"
    binary="$framework/wine_$module"
    mkdir -p "$framework"
    if [ "$module" = winemetal ] && [ -n "$dxmt_unix" ]; then
        cp "$dxmt_unix/$module.so" "$binary"
    else
        cp "$unix/$module.so" "$binary"
    fi
    chmod 755 "$binary"

    if ! install_name_tool -id "@rpath/wine_$module.framework/wine_$module" "$binary" 2> "$out/tool.err"; then
        cat "$out/tool.err" >&2
        fail "install_name_tool cannot set the install name of $module.so: the library needs -headerpad_max_install_names at its link."
    fi
    # Each dependency on a library of the build, which the build names @rpath/<module>.so.
    dependencies=$(otool -L "$binary" | tail -n +2 | awk '{ print $1 }' | sed -n 's|^@rpath/\(.*\)\.so$|\1|p')
    for dependency in $dependencies; do
        case " $modules " in
            *" $dependency "*) ;;
            *) fail "$module.so depends on @rpath/$dependency.so, which is not among the libraries." ;;
        esac
        install_name_tool -change "@rpath/$dependency.so" \
            "@rpath/wine_$dependency.framework/wine_$dependency" "$binary" 2> "$out/tool.err" \
            || { cat "$out/tool.err" >&2; fail "install_name_tool cannot change $module.so's dependency $dependency."; }
    done
    # The one run path is the folder of the frameworks.
    otool -l "$binary" | awk '$1 == "cmd" { rpath = ($2 == "LC_RPATH") } rpath && $1 == "path" { print $2 }' |
        while IFS= read -r existing; do
            install_name_tool -delete_rpath "$existing" "$binary" 2> /dev/null || true
        done
    install_name_tool -add_rpath "@loader_path/.." "$binary" 2> "$out/tool.err" \
        || { cat "$out/tool.err" >&2; fail "install_name_tool cannot add the run path to $module.so."; }
    rm -f "$out/tool.err"

    cat > "$framework/Info.plist" << EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleExecutable</key>
  <string>wine_$module</string>
  <key>CFBundleIdentifier</key>
  <string>$identifier.wine.${module//_/-}</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>wine_$module</string>
  <key>CFBundlePackageType</key>
  <string>FMWK</string>
  <key>CFBundleShortVersionString</key>
  <string>1.0.0</string>
  <key>CFBundleVersion</key>
  <string>1</string>
  <key>CFBundleSupportedPlatforms</key>
  <array>
    <string>iPhoneOS</string>
  </array>
  <key>MinimumOSVersion</key>
  <string>26.0</string>
</dict>
</plist>
EOF
    plutil -lint "$framework/Info.plist" > /dev/null || fail "the Info.plist of wine_$module.framework is not valid."

    # install_name_tool invalidated the signature; a binary that macOS arm64 loads needs one.
    codesign --force --sign - --timestamp=none "$binary" 2> /dev/null || fail "codesign cannot sign wine_$module."

    # What the app needs of each library (docs/design/runtime-ios.md section 2).
    architectures=$(lipo -archs "$binary") || fail "lipo cannot read wine_$module."
    [ "$architectures" = arm64 ] || problem "wine_$module holds $architectures, not arm64 alone."
    build=$(vtool -show-build "$binary") || fail "vtool cannot read wine_$module."
    found_platform=$(printf '%s\n' "$build" | awk '$1 == "platform" { print $2; exit }')
    found_minos=$(printf '%s\n' "$build" | awk '$1 == "minos" { print $2; exit }')
    [ "$found_platform" = "$wanted_platform" ] \
        || problem "wine_$module is built for platform ${found_platform:-none}, not $wanted_platform."
    if [ "$platform" = ios ] && [ "$found_minos" != 26.0 ]; then
        problem "wine_$module names the minimum ${found_minos:-none}, not 26.0."
    fi
    if [ "$(otool -D "$binary" | sed -n '2p')" != "@rpath/wine_$module.framework/wine_$module" ]; then
        problem "wine_$module has the install name $(otool -D "$binary" | sed -n '2p')."
    fi
    # The lists are read whole before they are searched, because a pipe into grep -q would end
    # its reader early under pipefail.
    linked=$(otool -L "$binary" | tail -n +2 | awk '{ print $1 }')
    leftover=$(grep -E '^@rpath/[^/]*\.so$' <<< "$linked" || true)
    [ -z "$leftover" ] || problem "wine_$module still links $leftover."
    if [ "$platform" = ios ] && grep -E -q 'IOKit|CoreServices|AppKit|DiskArbitration|ApplicationServices|CoreAudio\.framework|CoreMIDI' <<< "$linked"; then
        problem "wine_$module links a framework that the iPhoneOS SDK lacks or the app does not use."
    fi
    # The app loads each library with dlopen and links none, so an initializer is no problem.
    # It is reported all the same, since it would be one if a library were ever linked in.
    commands=$(otool -l "$binary")
    if grep -q '__mod_init_func' <<< "$commands"; then
        say "note: wine_$module has static initializers (__mod_init_func)."
    fi
done

# The PE modules and the import libraries and files that the install keeps beside them: only the
# modules go in. FEX's modules go beside the ARM64 ones, where Wine's loader finds them by name.
pe_count=0
skipped=0
# Copies the PE modules of the folder $1 into the folder $2, with one cp for all of them, which clones
# each file (-c) where the volume can: with a cp for each, the 1,580 modules took 20 s.
copy_modules() {
    local from=$1 to=$2 file
    local modules=()
    mkdir -p "$to"
    for file in "$from"/*; do
        [ -f "$file" ] || continue
        case "$file" in
            *.dll | *.exe | *.drv | *.sys | *.acm | *.cpl | *.ocx | *.tlb | *.ax | *.ds | *.com | *.msstyles | *.vxd | *.mod16 | *.dll16 | *.exe16 | *.drv16)
                modules+=("$file")
                ;;
            *) skipped=$((skipped + 1)) ;;
        esac
    done
    [ ${#modules[@]} -gt 0 ] || fail "$from holds no PE module."
    cp -c "${modules[@]}" "$to/"
    pe_count=$((pe_count + ${#modules[@]}))
}
folders=(aarch64-windows)
copy_modules "$pe" "$out/wine/aarch64-windows"
if [ -n "$pe32" ]; then
    folders+=(i386-windows)
    copy_modules "$pe32" "$out/wine/i386-windows"
fi
if [ -n "$fex" ]; then
    cp "$fex" "$out/wine/aarch64-windows/libarm64ecfex.dll"
    cp "$fex_wow64" "$out/wine/aarch64-windows/libwow64fex.dll"
    pe_count=$((pe_count + 2))
fi
# DXMT's modules replace those that came from Wine's build; winemetal.dll is new.
replace_modules() {
    local from=$1 to=$2 file
    for file in "$from"/*.dll; do
        [ -f "$to/$(basename "$file")" ] || pe_count=$((pe_count + 1))
        cp -f "$file" "$to/"
    done
}
[ -z "$dxmt" ] || replace_modules "$dxmt" "$out/wine/aarch64-windows"
[ -z "$dxmt_i386" ] || replace_modules "$dxmt_i386" "$out/wine/i386-windows"
say "$pe_count PE modules, with i386 ones: $([ -n "$pe32" ] && echo yes || echo no), with FEX's: $([ -n "$fex" ] && echo yes || echo no), with DXMT's: $([ -n "$dxmt" ] && echo yes || echo no); $skipped other files left out"

# The debug sections of the PE modules, which hold DWARF, are most of their size (1.6 GB for the
# 748 modules of a Wine build, which an app cannot carry). With --strip, the tool removes them
# from the copies: no section that holds code or data, and no table that the loader reads, is
# touched. An i386 module loses its symbol table too, which nothing reads at run time: there clang
# names a variable of a function <function>@<bytes of arguments>.<variable>, which has the form of
# an e-mail address, and tools/ScanPackage.cs found hundreds of them. strip_module of
# make-template-prefix.sh does the same, since the template's copies must stay identical to these.
# A module that the tool cannot strip stays whole, and is named. The tool runs on as many modules at once
# as the Mac has cores: one after the other, they took 40 s.
strip_modules='tool=$1 option=$2
shift 2
for file in "$@"; do
    "$tool" "$option" "$file" 2> /dev/null || printf "%s\n" "${file##*/}"
done'
if [ -n "$strip" ]; then
    cores=$(getconf _NPROCESSORS_ONLN)
    for folder in "${folders[@]}"; do
        before=$(du -sk "$out/wine/$folder" | cut -f 1)
        option=--strip-debug
        [ "$folder" != i386-windows ] || option=--strip-all
        modules=("$out/wine/$folder"/*)
        kept=$(printf '%s\0' "${modules[@]}" |
            xargs -0 -n 16 -P "$cores" bash -c "$strip_modules" strip_modules "$strip" "$option" | sort)
        stripped=$((${#modules[@]} - $(grep -c . <<< "$kept" || true)))
        say "stripped the debug sections of $stripped PE modules of $folder, $before KiB to $(du -sk "$out/wine/$folder" | cut -f 1) KiB"
        [ -z "$kept" ] || say "note: the tool could not strip: ${kept//$'\n'/ }"
    done
fi
for folder in "${folders[@]}"; do
    for module in ntdll.dll kernel32.dll kernelbase.dll ucrtbase.dll user32.dll; do
        [ -f "$out/wine/$folder/$module" ] || problem "the PE modules of $folder lack $module."
    done
done

# The NLS files that ntdll and the server open by name.
cp "$nls"/*.nls "$out/wine/nls/" 2> /dev/null || fail "$nls holds no .nls file."
for file in locale.nls l_intl.nls sortdefault.nls c_437.nls; do
    [ -f "$out/wine/nls/$file" ] || problem "the NLS files lack $file."
done
say "$(find "$out/wine/nls" -type f | wc -l | tr -d ' ') NLS files"

# Wine's own fonts, from which the installer puts the outline fonts into the prefix, where
# DirectWrite finds them; win32u takes the bitmap fonts from this folder by their names
# (docs/design/fonts.md section 4).
for file in "$fonts"/*.ttf "$fonts"/*.fon; do
    [ -f "$file" ] || continue
    cp "$file" "$out/wine/fonts/"
done
for file in tahoma.ttf tahomabd.ttf; do
    [ -f "$out/wine/fonts/$file" ] || problem "the fonts lack $file."
done
say "$(find "$out/wine/fonts" -type f | wc -l | tr -d ' ') fonts"

# The template prefix, a copy that keeps every file, the hidden ones among them: the app's
# project bundles the folder as it finds it (S4.4.6). The script that made the template left no
# link in it, and the copy fails on one.
if [ -n "$template" ]; then
    cp -R "$template" "$out/wine/prefix-template"
    if [ -n "$(find "$out/wine/prefix-template" -type l)" ]; then
        problem "the template prefix holds a symbolic link."
    fi
    say "the template prefix: $(find "$out/wine/prefix-template" -type f | wc -l | tr -d ' ') files, $(du -sk "$out/wine/prefix-template" | cut -f 1) KiB"
fi

say "sizes: Frameworks $(du -sk "$out/Frameworks" | cut -f 1) KiB$(for folder in "${folders[@]}"; do printf ', wine/%s %s KiB' "$folder" "$(du -sk "$out/wine/$folder" | cut -f 1)"; done), wine/nls $(du -sk "$out/wine/nls" | cut -f 1) KiB, wine/fonts $(du -sk "$out/wine/fonts" | cut -f 1) KiB"
[ "$problems" -eq 0 ] || fail "$problems problems; see above."
say "ready: $out"
