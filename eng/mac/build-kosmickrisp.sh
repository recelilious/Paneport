#!/bin/bash
# SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds KosmicKrisp, Mesa's Vulkan driver on Metal 4, for the Vulkan probe of the device test app,
# from an unmodified Mesa at a pinned commit. eng/mesa/ holds what the build adds to Mesa.
#
#   eng/mac/build-kosmickrisp.sh [--platform ios|macos] [--jobs <n>]
#
#   ios    the default: the driver for iOS devices twice, kosmickrisp.framework with asserts on and
#          kosmickrisp_fast.framework with asserts off, in build/kosmickrisp/ios/. The programs that
#          compile the driver's OpenCL kernels are built for this Mac first.
#   macos  Mesa's software driver lavapipe for this Mac, as
#          build/kosmickrisp/macos/libvulkan_lvp.dylib: GitHub's Mac has no Metal 4 device, so the
#          probe is tested there against it.
#
# Both also write Mesa's Vulkan headers and the header of the probe's shaders to
# build/kosmickrisp/include, and for ios the list of the Mesa files that were compiled to
# build/kosmickrisp/sources.txt. $PANEPORT_BUILD_DIR, an absolute path, takes the place of build/.
# Sources, build trees, logs and the Python modules are in build/kosmickrisp-work, which each run
# removes first, so that build/kosmickrisp alone is the cache entry.
#
# Meson, Ninja, Python and Bison come from eng/mac/bootstrap.sh --forks, flex from Xcode. LLVM and
# the other libraries of the host programs are Homebrew's bottles, each checked against the hash
# below before it is installed. Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)

say() {
    printf 'build-kosmickrisp: %s\n' "$*"
}

fail() {
    printf 'build-kosmickrisp: %s\n' "$*" >&2
    exit 1
}

jobs=$(sysctl -n hw.ncpu 2>/dev/null || echo 4)
platform=ios
usage="Usage: eng/mac/build-kosmickrisp.sh [--platform ios|macos] [--jobs <n>]"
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
                ios|macos) platform=$2 ;;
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
# The paths go into Meson's files between quotes, through sed.
case $repo$build_dir in
    *[\'\|\&[:space:]]*) fail "the path of the repository or of the build folder holds a quote, a space, | or &." ;;
esac

mesa_url=https://github.com/chaotic-cx/mesa-mirror
mesa_commit=388fffb96de1abc452a656fc4dea4d5733f412ff
mesa_tree=e42191e234de5f2bc4c38cf6a7b215bbda7b4295
# Homebrew's bottles for macOS 27 on arm64 (or for all systems): formula, version, SHA-256.
bottles="llvm 23.1.8 a20be28c43c1ceb0ce2424c8b2b663cf9ae903d354ad42c9abbe96e02c95efa7
spirv-llvm-translator 23.1.5 f8f8d2d4bc688a275328619519c68d2c75562dea89998f9d0b47e197ac893310
spirv-tools 1.4.370.0 4307d253d7645408a3694cf0609bec605edf13225702f30db227c141479df77c
glslang 16.7.0 ba1cb6b9d31e8f0db399f3ce6e9df1fb1fd54c2c4443ca66e99df48f68842cb7
z3 5.5.0 3f701b128694e43b8470d3214d48656055521c99f36c27921e179387e1d7053e
spirv-headers 1.4.370.0 d3e5ce97102ba7c6df8769e68bc32627a1b040a4a0cf6dcb7a9f4dfe02548691"
formulae=$(printf '%s\n' "$bottles" | awk '{ print $1 }')

out="$build_dir/kosmickrisp"
work="$build_dir/kosmickrisp-work"
mesa="$work/mesa"
venv="$work/venv"
logs="$work/logs"
shaders="$repo/src/native/host/vulkan/shaders"

# Nothing of Homebrew may move past a pin, and Python must leave no files in Mesa's source.
export HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_UPGRADE=1 HOMEBREW_NO_INSTALL_CLEANUP=1
export HOMEBREW_NO_INSTALLED_DEPENDENTS_CHECK=1 HOMEBREW_NO_ANALYTICS=1 HOMEBREW_NO_ENV_HINTS=1
export PYTHONDONTWRITEBYTECODE=1 PIP_DISABLE_PIP_VERSION_CHECK=1

for tool in brew meson ninja python3 bison flex pkg-config git; do
    command -v "$tool" > /dev/null || fail "$tool is not on the PATH. Run eng/mac/bootstrap.sh --forks and \
the export lines it prints; brew and pkg-config come from Homebrew."
done
python_pin=$(plutil -extract tools.python.version raw -o - "$repo/eng/toolchain.json") \
    || fail "eng/toolchain.json has no version for python."
[ "$(python3 -c 'import platform; print(platform.python_version())')" = "$python_pin" ] \
    || fail "python3 on the PATH is not the pinned $python_pin. Run eng/mac/bootstrap.sh --forks and the \
export lines it prints."

rm -rf "$work" "${out:?}/$platform" "$out/include" "$out/sources.txt" "$out/copyrights.txt"
mkdir -p "$logs" "$out/$platform" "$out/include"

# Says how long a stage took that began at $2, a time in seconds.
took() {
    say "time: $1 took $(($(date +%s) - $2)) s"
}

# Runs a command into a log file, and shows the first errors and the end of it when it fails.
run() {
    local log=$1 what=$2
    shift 2
    if ! "$@" > "$log" 2>&1; then
        grep -n -E 'error:|ERROR:|Undefined symbols|undefined symbol' "$log" | head -n 40 >&2 || true
        tail -n 60 "$log" >&2
        fail "$what failed; its first errors and the end of its output are above."
    fi
}

fetch_mesa() {
    git init --quiet "$mesa"
    # The checkout must be the bytes of the commit, whatever the Mac's git is set to.
    git -C "$mesa" config core.autocrlf false
    git -C "$mesa" fetch --quiet --depth 1 "$mesa_url" "$mesa_commit" || return 1
    git -C "$mesa" checkout --quiet --detach FETCH_HEAD || return 1
    [ "$(git -C "$mesa" rev-parse HEAD)" = "$mesa_commit" ] || { echo "the fetched commit is not the pinned one"; return 1; }
    [ "$(git -C "$mesa" rev-parse 'HEAD^{tree}')" = "$mesa_tree" ] || { echo "the fetched tree is not the pinned one"; return 1; }
}

# Prints a line for each bottle whose hash in Homebrew's data is not the pinned one.
bottle_differences() {
    # shellcheck disable=SC2086 # The names are words of their own.
    brew info --json=v2 --formula $formulae > "$logs/brew-info.json"
    python3 -I -c '
import json, sys
found = {f["name"]: f for f in json.load(open(sys.argv[1]))["formulae"]}
for line in sys.argv[2].splitlines():
    name, version, pinned = line.split()
    formula = found.get(name)
    if formula is None:
        print(f"{name}: Homebrew knows no such formula")
        continue
    files = formula["bottle"].get("stable", {}).get("files", {})
    bottle = files.get("arm64_golden_gate") or files.get("all") or {}
    current = bottle.get("sha256", "none")
    if current != pinned:
        has = formula["versions"]["stable"]
        print(f"{name}: Homebrew has {has} with {current}, the pin is {version} with {pinned}")
' "$logs/brew-info.json" "$bottles"
}

install_tools() {
    local started differences name version installed
    started=$(date +%s)
    differences=$(bottle_differences)
    if [ -n "$differences" ]; then
        # The image's copy of Homebrew's data can be older than the pins. This renews the data and
        # Homebrew itself, and upgrades no formula.
        say "Homebrew's data differs from the pins; reading it again"
        run "$logs/brew-update.log" "brew update" brew update --quiet
        differences=$(bottle_differences)
    fi
    if [ -n "$differences" ]; then
        printf '%s\n' "$differences" | sed 's/^/build-kosmickrisp: /' >&2
        fail "Homebrew's bottles are not the pinned ones; see above. Nothing was installed."
    fi
    # shellcheck disable=SC2086
    run "$logs/brew.log" "brew install" brew install --formula $formulae
    # A formula that the image had already is not upgraded, so the installed version is checked too.
    while read -r name version _; do
        installed=$(brew list --versions "$name" || true)
        case " $installed " in
            *" $version "* | *" ${version}_"*) ;;
            *) fail "installed is ${installed:-no $name}, but the pin is $name $version." ;;
        esac
    done <<< "$bottles"
    # shellcheck disable=SC2086
    say "what those bottles depend on, as installed: $(brew list --versions $(brew deps --union --formula $formulae) | tr '\n' ';')"
    took "Homebrew" "$started"

    started=$(date +%s)
    run "$logs/venv.log" "making the Python environment" python3 -m venv "$venv"
    run "$logs/pip.log" "pip install" "$venv/bin/pip" install --require-hashes --only-binary :all: --no-deps \
        -r "$repo/eng/mesa/requirements.txt"
    took "the Python modules" "$started"
}

started=$(date +%s)
(fetch_mesa > "$logs/fetch.log" 2>&1 && took "the fetch of Mesa" "$started" >> "$logs/fetch.time") &
fetch=$!
install_tools
if ! wait "$fetch"; then
    tail -n 40 "$logs/fetch.log" >&2
    fail "the fetch of Mesa $mesa_commit failed; see above."
fi
cat "$logs/fetch.time"
say "Mesa at $mesa_commit, for $platform; meson $(meson --version); ninja $(ninja --version)"

llvm=$(brew --prefix llvm)
translator=$(brew --prefix spirv-llvm-translator)
spirv_tools=$(brew --prefix spirv-tools)
spirv_headers=$(brew --prefix spirv-headers)
glslang="$(brew --prefix glslang)/bin/glslang"
[ -x "$llvm/bin/llvm-config" ] || fail "$llvm has no llvm-config."
[ -x "$glslang" ] || fail "$glslang is missing."
# Mesa looks for Python by name, from python3.16 down. The environment's bin comes first on the
# PATH, and Meson's files below name its Python as python3.16, so no other one is taken. LLVM's bin
# folder stays off the PATH: it holds a clang that Meson would take.
export PATH="$venv/bin:$(dirname "$glslang"):$PATH"
# LLVMSPIRVLib and SPIRV-Tools are found through pkg-config, in the folders of their own bottles.
pkg_config_path="$translator/lib/pkgconfig:$spirv_tools/lib/pkgconfig:$spirv_headers/share/pkgconfig"

# Mesa's headers, and the probe's shaders as arrays of SPIR-V words in one header.
make_headers() {
    local started file name symbol header="$out/include/vulkan_probe_shaders.h" found=0
    started=$(date +%s)
    mkdir -p "$out/include/vulkan" "$out/include/vk_video" "$work/spirv"
    cp "$mesa"/include/vulkan/*.h "$out/include/vulkan/"
    cp "$mesa"/include/vk_video/*.h "$out/include/vk_video/"
    {
        printf '// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors\n'
        printf '// %s: MIT\n\n' SPDX-License-Identifier
        printf '// Made by eng/mac/build-kosmickrisp.sh from src/native/host/vulkan/shaders.\n\n'
        printf '#ifndef PANEPORT_VULKAN_PROBE_SHADERS_H\n#define PANEPORT_VULKAN_PROBE_SHADERS_H\n\n'
        printf '#include <stdint.h>\n'
    } > "$header"
    for file in "$shaders"/*.vert "$shaders"/*.frag; do
        [ -f "$file" ] || continue
        found=$((found + 1))
        name=${file##*/}
        symbol="pp_shader_$(printf '%s' "$name" | tr '.-' '__')"
        run "$logs/glslang-$name.log" "glslang on $name" \
            "$glslang" -V --target-env vulkan1.3 -o "$work/spirv/$name.spv" "$file"
        {
            printf '\nstatic const uint32_t %s[] = {\n' "$symbol"
            od -An -v -tx4 "$work/spirv/$name.spv" \
                | awk '{ printf "   "; for (i = 1; i <= NF; i++) printf " 0x%s,", $i; printf "\n" }'
            printf '};\n'
        } >> "$header"
    done
    [ "$found" -gt 0 ] || fail "$shaders holds no .vert or .frag file."
    printf '\n#endif\n' >> "$header"
    say "the shader header holds $found shaders"
    took "the headers" "$started"
}
make_headers

# Writes Meson's native file: where llvm-config and the Python with the modules are.
native_file="$work/native.ini"
printf "[binaries]\nllvm-config = '%s'\npython3.16 = '%s'\n" "$llvm/bin/llvm-config" "$venv/bin/python3" \
    > "$native_file"

# What Mesa offers and no build here wants. Each is named, so that nothing of Homebrew or of the
# Mac is picked up on its own.
common_options="--wrap-mode=nodownload -Dopengl=false -Dgles1=disabled -Dgles2=disabled -Degl=disabled
-Dglx=disabled -Dgbm=disabled -Dplatforms= -Dzstd=disabled -Dzlib=disabled -Dshader-cache=disabled
-Dexpat=disabled -Dxmlconfig=disabled -Dlibunwind=disabled -Dvalgrind=disabled -Dbuild-tests=false
-Dvideo-codecs= -Dvulkan-layers= -Dtools="

# Sets up the build folder $1, with the rest as further arguments, and checks that it took the
# environment's Python.
setup() {
    local tree=$1 name
    shift
    name=$(basename "$tree")
    # shellcheck disable=SC2086 # The options are words of their own.
    run "$logs/$name.setup.log" "Meson's setup of $name" \
        env "PKG_CONFIG_PATH=$pkg_config_path" meson setup $common_options "$@" "$tree" "$mesa"
    grep -q -F "$venv/bin/" "$tree/build.ninja" || fail "the build of $name does not use the Python of $venv."
}

compile() {
    local tree=$1 name started
    shift
    name=$(basename "$tree")
    started=$(date +%s)
    run "$logs/$name.build.log" "the build of $name" ninja -C "$tree" -j "$jobs" "$@"
    took "the build of $name" "$started"
}

# The paths below a home or temporary folder that a file still names, for the log, as in
# eng/mac/build-dxmt.sh. A path of this checkout or of the build folder fails, since no allow-list
# entry can excuse it.
report_paths() {
    local file=$1 label=$2 folder pattern
    LC_ALL=C grep -a -o -i -E '[ -~]{0,40}([a-z]:[\/]+(users|documents and settings)[\/]+[^\/ "<>|:*?]+|/users/[^/ "<>]+|/home/[^/ "<>]+|/var/folders/[^ "<>]+|/private/var/[^ "<>]+)[ -~]{0,40}' "$file" \
        | sort -u | sed "s|^|build-kosmickrisp: $label names a path in: |" || true
    for folder in "$repo" "$build_dir"; do
        pattern=$(printf '%s' "$folder" | sed 's/[.[\*^$()+?{|]/\&/g')
        if LC_ALL=C grep -a -q -E "$pattern" "$file"; then
            LC_ALL=C grep -a -o -E "[ -~]{0,60}$pattern[ -~]{0,100}" "$file" | sort -u \
                | sed "s|^|build-kosmickrisp: $label holds the path of a build folder in: |" >&2 || true
            fail "$label holds the path $folder; see above."
        fi
    done
}

# Reads the platform and the oldest system of a binary into found_platform and found_minos.
read_build_version() {
    local build
    build=$(vtool -show-build "$1")
    found_platform=$(printf '%s\n' "$build" | awk '$1 == "platform" { print $2; exit }')
    found_minos=$(printf '%s\n' "$build" | awk '$1 == "minos" { print $2; exit }')
}

if [ "$platform" = macos ]; then
    tree="$work/build-lvp"
    setup "$tree" --native-file "$native_file" --buildtype=release -Db_ndebug=false \
        -Dvulkan-drivers=swrast -Dgallium-drivers=llvmpipe -Dllvm=enabled -Dspirv-tools=disabled
    compile "$tree" src/gallium/targets/lavapipe/libvulkan_lvp.dylib
    binary="$out/macos/libvulkan_lvp.dylib"
    cp "$tree/src/gallium/targets/lavapipe/libvulkan_lvp.dylib" "$binary"
    read_build_version "$binary"
    [ "$found_platform" = MACOS ] || fail "libvulkan_lvp.dylib is built for ${found_platform:-none}, not MACOS."
    nm -gU "$binary" | awk '$NF == "_vk_icdGetInstanceProcAddr" { found = 1 } END { exit !found }' \
        || fail "libvulkan_lvp.dylib does not export vk_icdGetInstanceProcAddr."
    say "libvulkan_lvp.dylib: $(wc -c < "$binary" | tr -d ' ') bytes"
    otool -L "$binary" | tail -n +2 | awk '{ print $1 }' | sed 's/^/build-kosmickrisp: libvulkan_lvp.dylib links /'
    say "ready: $out"
    exit 0
fi

# The programs that turn the driver's OpenCL kernels into Metal text, for this Mac.
host="$work/build-host"
setup "$host" --native-file "$native_file" --buildtype=release \
    -Dvulkan-drivers=kosmickrisp -Dgallium-drivers= -Dmesa-clc=enabled -Dprecomp-compiler=enabled
compile "$host" src/compiler/clc/mesa_clc src/compiler/spirv/vtn_bindgen2 src/kosmickrisp/clc/kk_clc
export PATH="$host/src/compiler/clc:$host/src/compiler/spirv:$host/src/kosmickrisp/clc:$PATH"

empty="$work/no-pkg-config"
mkdir -p "$empty"
cross_file="$work/ios-cross.ini"
sed -e "s|@PYTHON@|$venv/bin/python3|g" -e "s|@EMPTY@|$empty|g" -e "s|@REPO@|$repo|g" \
    -e "s|@WORK@|$work|g" "$repo/eng/mesa/ios-cross.ini.in" > "$cross_file"

# Checks a framework's binary (docs/design/runtime-ios.md section 2, as the other frameworks of the
# app are checked).
check_binary() {
    local binary=$1 name=$2 id="@rpath/$2.framework/$2" found_platform found_minos
    local undefined strong weak linked foreign
    [ "$(lipo -archs "$binary")" = arm64 ] || fail "$name holds $(lipo -archs "$binary"), not arm64 alone."
    read_build_version "$binary"
    [ "$found_platform" = IOS ] || fail "$name is built for platform ${found_platform:-none}, not IOS."
    [ "$found_minos" = 26.0 ] || fail "$name names the minimum ${found_minos:-none}, not 26.0."
    [ "$(otool -D "$binary" | sed -n '2p')" = "$id" ] || fail "$name has the wrong install name."
    # Each list is read whole before it is searched, because a pipe into grep -q would end its
    # reader early under pipefail.
    linked=$(otool -l "$binary")
    # Mesa reads its build ID from it and gives no instance without it.
    grep -q 'cmd LC_UUID' <<< "$linked" || fail "$name has no LC_UUID."
    ! grep -q 'cmd LC_RPATH' <<< "$linked" || fail "$name has a runner path (LC_RPATH)."
    nm -gU "$binary" | awk '$NF == "_vk_icdGetInstanceProcAddr" { found = 1 } END { exit !found }' \
        || fail "$name does not export vk_icdGetInstanceProcAddr."
    # Mesa's link leaves undefined symbols to dyld. A weak one may stay away, any other would fail
    # the load.
    undefined=$(nm -m -u "$binary")
    strong=$(grep 'dynamically looked up' <<< "$undefined" | grep -v ' weak ' || true)
    weak=$(grep 'dynamically looked up' <<< "$undefined" | grep -c ' weak ' || true)
    if [ -n "$strong" ]; then
        printf '%s\n' "$strong" | head -n 60 >&2
        fail "$name leaves $(grep -c . <<< "$strong") symbols to dynamic lookup that are not weak; see above."
    fi
    say "$name: $weak weak symbols left to dynamic lookup, $(nm -gU "$binary" | grep -c .) exports"
    linked=$(otool -L "$binary" | tail -n +2 | awk '{ print $1 }')
    printf '%s\n' "$linked" | sed "s/^/build-kosmickrisp: $name links /"
    foreign=$(grep -v -x -F "$id" <<< "$linked" | grep -v -E '^(/System/Library/Frameworks/|/usr/lib/)' || true)
    [ -z "$foreign" ] || fail "$name links what an iPhone does not have: $foreign"
    report_paths "$binary" "$name"
    say "$name: $(wc -c < "$binary" | tr -d ' ') bytes"
}

# Builds the driver into the framework $1, with b_ndebug=$2.
build_framework() {
    local name=$1 ndebug=$2 tree="$work/build-$1" library=src/kosmickrisp/vulkan/libvulkan_kosmickrisp.dylib
    local framework="$out/ios/$1.framework" binary
    binary="$framework/$name"
    setup "$tree" --cross-file "$cross_file" --buildtype=release "-Db_ndebug=$ndebug" \
        -Dvulkan-drivers=kosmickrisp -Dgallium-drivers= -Dmesa-clc=system -Dprecomp-compiler=system \
        -Dllvm=disabled -Dspirv-tools=disabled
    compile "$tree" "$library"
    mkdir -p "$framework"
    cp "$tree/$library" "$binary"
    run "$logs/$name.id.log" "install_name_tool on $name" \
        install_name_tool -id "@rpath/$name.framework/$name" "$binary"
    cat > "$framework/Info.plist" << EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleExecutable</key>
  <string>$name</string>
  <key>CFBundleIdentifier</key>
  <string>io.github.recelilious.paneport.${name//_/-}</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>$name</string>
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
    plutil -lint "$framework/Info.plist" > /dev/null || fail "the Info.plist of $name.framework is not valid."
    # install_name_tool invalidated the signature.
    codesign --force --sign - --timestamp=none "$binary" 2> /dev/null || fail "codesign cannot sign $name."
    check_binary "$binary" "$name"
}
build_framework kosmickrisp false
build_framework kosmickrisp_fast true

# The Mesa files that went into the two libraries, for the notices: what Ninja recorded for their
# objects, and the OpenCL kernels, which are inside the libraries as Metal text. mesa_clc's own
# list of what the kernels include is in a depfile that Ninja does not record.
started=$(date +%s)
{
    for tree in "$work/build-kosmickrisp" "$work/build-kosmickrisp_fast"; do
        ninja -C "$tree" -t deps | sed -n 's/^    //p'
        find "$tree/src/kosmickrisp/libkk" "$tree/src/poly" -name '*.d' -exec cat {} + | tr ' \\' '\n\n'
    done
    printf '%s\n' "$mesa"/src/kosmickrisp/libkk/*.cl "$mesa"/src/poly/cl/*.cl
} | sed -n -e "s|^$mesa/||p" -e 's|^\.\./mesa/||p' | sed 's/:$//' | LC_ALL=C sort -u > "$work/sources.all"
while IFS= read -r file; do
    if [ -f "$mesa/$file" ]; then
        printf '%s\n' "$file"
    fi
done < "$work/sources.all" > "$out/sources.txt"
count=$(grep -c . "$out/sources.txt" || true)
[ "$count" -gt 0 ] || fail "no Mesa file is among Ninja's dependencies."
say "$count Mesa source and header files were compiled; the list is sources.txt"
# The tag is put together here, so that the REUSE check does not read this line as a license.
tag="SPDX-License""-Identifier:"
say "their license identifiers, with the number of files:"
while IFS= read -r file; do
    found=$(sed -n "s|.*$tag *||p" "$mesa/$file" | sed 's|[[:space:]]*\*/.*||; s|[[:space:]]*$||' | sort -u | paste -sd + -)
    printf '%s\n' "${found:-none}"
done < "$out/sources.txt" > "$work/licenses"
sort "$work/licenses" | uniq -c | sort -rn | sed 's/^/build-kosmickrisp:   /'
# Their copyright lines, for eng/release/texts/Mesa.txt, which holds them in the app. The words of the
# license texts themselves, such as "the above copyright notice", are left out.
while IFS= read -r file; do
    LC_ALL=C grep -a -i 'copyright' "$mesa/$file" || true
done < "$out/sources.txt" | LC_ALL=C sed -E 's|^[^[:alnum:](]*||; s|[[:space:]]*(\*/)?[[:space:]]*$||' \
    | LC_ALL=C grep -i -E '^(SPDX-FileCopyrightText:|\(c\) *copyright|copyright).*[0-9]{4}' \
    | LC_ALL=C sort -u > "$out/copyrights.txt"
say "$(grep -c . "$out/copyrights.txt" || true) copyright lines; the list is copyrights.txt"
sed 's/^/build-kosmickrisp: notice: /' "$out/copyrights.txt"
# Each file that names a license besides MIT by itself, for the review of the notices.
paste "$out/sources.txt" "$work/licenses" | awk -F "\t" '$2 != "MIT" && $2 != "none" { print "build-kosmickrisp:   " $2 ": " $1 }'
took "the list of sources" "$started"

git -C "$mesa" diff --quiet HEAD || fail "the build changed Mesa's source."
say "ready: $out"
