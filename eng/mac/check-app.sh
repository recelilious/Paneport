#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks a signed app bundle of the ios job (S1.3.2, S1.3.3, S1.3.9, S1.3.10, S2.2.5).
#
#   eng/mac/check-app.sh <app> <main|test>
#
# - Info.plist: the bundle identifier of D3, the flavor's display name, iOS 26.0, the scene
#   delegate, every key of C-0009 section 4 with its value, the entry that permits the background
#   download task (M7.1), which both flavors share, and the languages of the app's texts:
#   CFBundleDevelopmentRegion en and CFBundleLocalizations en and zh-Hans (app-shell.md section 5.1).
# - The app icon (docs/design/app-icon.md): Info.plist names AppIcon, and Assets.car holds it in
#   layers for the light, the dark and the tinted look.
# - The executable: arm64 code only, linked against @rpath/paneport_host.framework/paneport_host
#   with @executable_path/Frameworks among its run paths, and exporting Mono's
#   mono_set_crash_chaining for the import of Paneport.Interop (S2.2.5).
# - Frameworks/paneport_host.framework: present, with the bundle identifier derived from D3, and
#   the host build of the flavor: no pp_test_ export in the main app, the test exports in the
#   device test flavor.
# - Frameworks/wine_<module>.framework for each module of eng/mac/ios-unix-libraries.txt, which
#   are ntdll, wineserver, win32u, ws2_32, wineios, winecoreaudio, opengl32, crypt32, nsiproxy,
#   secur32, dwrite and winemetal (S4.4.2, S5.1.1, S5.2.1, S6.2.1, and L8 for dwrite): the
#   identifier derived from D3, arm64 code for iOS with iOS 26.0 as the oldest version, the install
#   name of the framework, dependencies only on frameworks of the bundle, the one run path
#   @loader_path/.., and no link from the executable; and the PE modules and NLS files that a
#   session starts from in wine/.
# - Signatures: every one ad hoc, with no team identifier, none merely the linker's, and each
#   verifies; no provisioning profile in the bundle.
# - Entitlements: exactly com.apple.developer.kernel.increased-memory-limit, set to the Boolean
#   true, and com.apple.developer.kernel.extended-virtual-addressing, set to it, as well when
#   PANEPORT_EXTENDED_VIRTUAL_ADDRESSING is true, the switch that eng/mac/sign-adhoc.sh reads
#   (C-0009 section 4).
#
# Every problem is reported before the script fails. Bash 3.2 (C-0010 section 1).

set -euo pipefail

if [ $# -ne 2 ] || { [ "$2" != main ] && [ "$2" != test ]; }; then
    echo "usage: eng/mac/check-app.sh <app> <main|test>" >&2
    exit 2
fi
app=$1
flavor=$2

bundle_id=io.github.recelilious.paneport
framework_id=$bundle_id.host
if [ "$flavor" = main ]; then
    display_name=Paneport
else
    display_name="Paneport Test"
fi

problems=0
problem() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::error title=App bundle::$*"
    fi
    echo "check-app: $*" >&2
    problems=$((problems + 1))
}

value() {
    plutil -extract "$2" raw -o - "$1" 2>/dev/null || echo "(none)"
}

expect() {
    found=$(value "$1" "$2")
    [ "$found" = "$3" ] || problem "$(basename "$(dirname "$1")")/$(basename "$1") sets $2 to $found, not $3."
}

echo "Checking $app ($flavor)"
[ -d "$app" ] || { problem "$app is not an app bundle."; exit 1; }
plist="$app/Info.plist"
plutil -lint "$plist" >/dev/null || problem "$plist is not a valid property list."

expect "$plist" CFBundleIdentifier "$bundle_id"
expect "$plist" CFBundleDisplayName "$display_name"
expect "$plist" MinimumOSVersion 26.0
expect "$plist" UIDeviceFamily.0 1
expect "$plist" UIApplicationSceneManifest.UISceneConfigurations.UIWindowSceneSessionRoleApplication.0.UISceneDelegateClassName \
    PaneportSceneDelegate
expect "$plist" LSApplicationCategoryType public.app-category.games
# The languages of the texts, in which iOS shows its own controls inside the app.
expect "$plist" CFBundleDevelopmentRegion en
expect "$plist" CFBundleLocalizations.0 en
expect "$plist" CFBundleLocalizations.1 zh-Hans
expect "$plist" CFBundleLocalizations.2 "(none)"
for key in LSSupportsGameMode GCSupportsGameMode CADisableMinimumFrameDurationOnPhone UIFileSharingEnabled \
    LSSupportsOpeningDocumentsInPlace; do
    expect "$plist" "$key" true
done
# The background download task (library-and-downloads.md section 13). Its identifier is the bundle
# identifier of the installed app and .download, and sideloading tools append to the bundle identifier,
# so the only entry is the wildcard that covers both. Both flavors share it with the bundle identifier.
expect "$plist" BGTaskSchedulerPermittedIdentifiers.0 "$bundle_id.*"
expect "$plist" BGTaskSchedulerPermittedIdentifiers.1 "(none)"
# The app icon, with the layers from which iOS draws each of its looks.
expect "$plist" CFBundleIcons.CFBundlePrimaryIcon.CFBundleIconName AppIcon
icon_looks=$(xcrun assetutil --info "$app/Assets.car" 2>/dev/null \
    | jq -r '[.[] | select(.AssetType == "IconImageStack" and .Name == "AppIcon") | .Appearance] | sort | join(" ")' || true)
[ "$icon_looks" = "ISAppearanceTintable UIAppearanceDark UIAppearanceLight" ] \
    || problem "Assets.car holds the layers of AppIcon for the looks ${icon_looks:-(none)}, not for light, dark and tinted."
short_version=$(value "$plist" CFBundleShortVersionString)
build_number=$(value "$plist" CFBundleVersion)
echo "Version: $short_version ($build_number)"
[[ "$short_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || problem "CFBundleShortVersionString is $short_version, not MAJOR.MINOR.PATCH."
[[ "$build_number" =~ ^[0-9]+$ ]] || problem "CFBundleVersion is $build_number, not an integer."

executable="$app/$(value "$plist" CFBundleExecutable)"
[ -f "$executable" ] || problem "the bundle has no executable $executable."
if [ -f "$executable" ]; then
    if architectures=$(lipo -archs "$executable"); then
        [ "$architectures" = arm64 ] || problem "the executable holds $architectures, not arm64 alone."
    else
        problem "lipo cannot read the executable's architectures."
    fi
    otool -L "$executable" | grep -F -q "@rpath/paneport_host.framework/paneport_host" \
        || problem "the executable does not link @rpath/paneport_host.framework/paneport_host."
    otool -l "$executable" | awk '$1 == "path" { print $2 }' | grep -F -x -q "@executable_path/Frameworks" \
        || problem "the executable's run paths lack @executable_path/Frameworks."
    # Paneport.Interop imports mono_set_crash_chaining from __Internal, the main program, so Mono,
    # linked into the executable, must export it there (docs/design/signals.md section 5). awk
    # reads the whole list, so pipefail cannot see a reader that stopped early.
    nm -gU "$executable" | awk '$NF == "_mono_set_crash_chaining" { found = 1 } END { exit !found }' \
        || problem "the executable does not export mono_set_crash_chaining, which Paneport.Interop imports from __Internal."
fi

framework="$app/Frameworks/paneport_host.framework"
if [ -f "$framework/paneport_host" ]; then
    expect "$framework/Info.plist" CFBundleIdentifier "$framework_id"
    test_exports=$(nm -gU "$framework/paneport_host" | awk '{ print $NF }' | grep -c '^_pp_test_' || true)
    if [ "$flavor" = main ] && [ "$test_exports" -ne 0 ]; then
        problem "the main app embeds a host with $test_exports test exports; it must embed the ios-device build."
    elif [ "$flavor" = test ] && [ "$test_exports" -eq 0 ]; then
        problem "the device test flavor embeds a host without test exports; it must embed the ios-device-test build."
    fi
    echo "Host framework: $test_exports test exports."
else
    problem "the bundle has no Frameworks/paneport_host.framework."
fi

# The Wine runtime (S4.4.2, docs/design/runtime-ios.md section 2): each Unix library of the fork
# as a framework of its own, with the identifier derived from D3 (the module's name with - for
# _), arm64 code for iOS devices with iOS 26.0 as the oldest version, the install name of its
# framework, every dependency on another of them in Frameworks/, and the one run path
# @loader_path/... The executable links none of them: the app loads them with dlopen.
# The modules are those of eng/mac/ios-unix-libraries.txt, the list that the build and the harness
# read too; the helper also fails when eng/bundle-layout.json names other frameworks.
"$(dirname "$0")/ios-unix-libraries.sh" check || problem "the list of the Unix libraries of the app is not consistent."
wine_modules=$("$(dirname "$0")/ios-unix-libraries.sh" names | tr '\n' ' ')
executable_links=""
if [ -f "$executable" ]; then
    executable_links=$(otool -L "$executable" || true)
fi
for module in $wine_modules; do
    wine_framework="$app/Frameworks/wine_$module.framework"
    wine_binary="$wine_framework/wine_$module"
    if [ ! -f "$wine_binary" ]; then
        problem "the bundle has no Frameworks/wine_$module.framework/wine_$module."
        continue
    fi
    expect "$wine_framework/Info.plist" CFBundleIdentifier "$bundle_id.wine.${module//_/-}"
    expect "$wine_framework/Info.plist" CFBundleExecutable "wine_$module"
    expect "$wine_framework/Info.plist" CFBundlePackageType FMWK
    expect "$wine_framework/Info.plist" MinimumOSVersion 26.0
    if architectures=$(lipo -archs "$wine_binary"); then
        [ "$architectures" = arm64 ] || problem "wine_$module holds $architectures, not arm64 alone."
    else
        problem "lipo cannot read wine_$module."
    fi
    build=$(vtool -show-build "$wine_binary" 2>/dev/null || true)
    wine_platform=$(awk '$1 == "platform" { print $2; exit }' <<< "$build")
    wine_minos=$(awk '$1 == "minos" { print $2; exit }' <<< "$build")
    [ "$wine_platform" = IOS ] || problem "wine_$module is built for platform ${wine_platform:-none}, not IOS."
    [ "$wine_minos" = 26.0 ] || problem "wine_$module names the minimum ${wine_minos:-none}, not 26.0."
    [ "$(otool -D "$wine_binary" | sed -n '2p')" = "@rpath/wine_$module.framework/wine_$module" ] \
        || problem "wine_$module has another install name than @rpath/wine_$module.framework/wine_$module."
    wine_links=$(otool -L "$wine_binary" | tail -n +2 | awk '{ print $1 }')
    for dependency in $(grep -E '^@rpath/' <<< "$wine_links" || true); do
        [ -f "$app/Frameworks/${dependency#@rpath/}" ] \
            || problem "wine_$module links $dependency, which is not in Frameworks/."
    done
    wine_rpaths=$(otool -l "$wine_binary" | awk '$1 == "cmd" { rpath = ($2 == "LC_RPATH") } rpath && $1 == "path" { print $2 }')
    [ "$wine_rpaths" = "@loader_path/.." ] || problem "the run paths of wine_$module are not exactly @loader_path/..."
    if grep -F -q "wine_$module" <<< "$executable_links"; then
        problem "the executable links wine_$module, which the app loads with dlopen."
    fi
done
# The PE modules and NLS files that the session starts from, FEX's modules among the PE ones, and the
# fonts that the prefix gets from the bundle. The i386 modules are those of 32-bit programs (S7.3.6).
for file in wine/aarch64-windows/ntdll.dll wine/aarch64-windows/kernel32.dll \
    wine/aarch64-windows/kernelbase.dll wine/aarch64-windows/win32u.dll \
    wine/aarch64-windows/ws2_32.dll wine/aarch64-windows/wineios.drv \
    wine/aarch64-windows/libarm64ecfex.dll wine/aarch64-windows/libwow64fex.dll \
    wine/i386-windows/ntdll.dll wine/i386-windows/kernel32.dll \
    wine/i386-windows/kernelbase.dll wine/i386-windows/win32u.dll \
    wine/i386-windows/wineios.drv \
    wine/i386-windows/d3d11.dll wine/i386-windows/dxgi.dll \
    wine/i386-windows/d3d10core.dll wine/i386-windows/winemetal.dll \
    wine/aarch64-windows/d3d11.dll wine/aarch64-windows/dxgi.dll \
    wine/aarch64-windows/d3d10core.dll wine/aarch64-windows/winemetal.dll \
    wine/nls/locale.nls wine/nls/l_intl.nls wine/nls/sortdefault.nls \
    wine/fonts/tahoma.ttf wine/fonts/tahomabd.ttf wine/fonts/NotoSansCJK-Regular.ttc; do
    [ -f "$app/$file" ] || problem "the bundle has no $file."
done
echo "Wine runtime: $(find "$app/wine/aarch64-windows" -type f 2> /dev/null | wc -l | tr -d ' ') ARM64 and $(find "$app/wine/i386-windows" -type f 2> /dev/null | wc -l | tr -d ' ') i386 PE modules, $(find "$app/wine/nls" -type f 2> /dev/null | wc -l | tr -d ' ') NLS files."

[ ! -e "$app/embedded.mobileprovision" ] || problem "the bundle holds a provisioning profile."

# Every signed item of the bundle: the app, and each framework or library it embeds.
signed=("$app")
if [ -d "$app/Frameworks" ]; then
    while IFS= read -r item; do
        signed+=("$item")
    done < <(find "$app/Frameworks" -mindepth 1 -maxdepth 1 \( -name '*.framework' -o -name '*.dylib' \) | sort)
fi
for item in "${signed[@]}"; do
    details=$(codesign -dv "$item" 2>&1 || true)
    if ! grep -F -q "Signature=adhoc" <<< "$details"; then
        problem "$(basename "$item") is not signed ad hoc."
    fi
    if ! grep -F -q "TeamIdentifier=not set" <<< "$details"; then
        problem "$(basename "$item") names a team identifier."
    fi
    if grep -F -q "linker-signed" <<< "$details"; then
        problem "$(basename "$item") carries only the linker's signature."
    fi
    codesign --verify --strict "$item" 2>/dev/null || problem "the signature of $(basename "$item") does not verify."
done

# The keys in jq's order, which sorts them, each followed by a space.
expected_keys="com.apple.developer.kernel.increased-memory-limit "
if [ "${PANEPORT_EXTENDED_VIRTUAL_ADDRESSING:-false}" = true ]; then
    expected_keys="com.apple.developer.kernel.extended-virtual-addressing $expected_keys"
fi

entitlements=$(mktemp)
trap 'rm -f "$entitlements"' EXIT
if codesign -d --entitlements - --xml "$app" > "$entitlements" 2>/dev/null && [ -s "$entitlements" ]; then
    if keys=$(plutil -convert json -o - "$entitlements" | jq -r 'keys[]' | tr '\n' ' '); then
        echo "Entitlements: $keys"
        [ "$keys" = "$expected_keys" ] || problem "the app's entitlements are ${keys% }, not exactly ${expected_keys% }."
        # iOS honors these entitlements only as Booleans, and jq -r would print the text "true"
        # as it prints the Boolean, so jq tests the value itself.
        for key in $expected_keys; do
            plutil -convert json -o - "$entitlements" | jq -e --arg key "$key" '.[$key] == true' > /dev/null \
                || problem "$key is not the Boolean true."
        done
    else
        problem "the app's entitlements cannot be read as a property list."
    fi
else
    problem "the app's signature holds no entitlements."
fi

if [ "$problems" -ne 0 ]; then
    echo "check-app: $problems problems in $app." >&2
    exit 1
fi
echo "$app passes."
