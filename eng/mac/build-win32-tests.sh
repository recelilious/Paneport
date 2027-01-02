#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Builds the Win32 test programs of tests/win32 with the pinned llvm-mingw (C-0009 section 3),
# as C17 with every compiler warning an error (C-0010 section 3) and every link warning an error
# but one that the link of a 16 KiB-aligned image always prints, for one target:
#
#   eng/mac/build-win32-tests.sh <target>
#
#   <target>  x86_64 or i686. The i686 build leaves out shared_data.exe, steam_token.exe, seh.exe,
#             console.exe, engine_addresses.exe and constant_rows.exe, the structured exception
#             handling check and the check of function tables (S7.3.1).
#
# The programs of tests/win32/programs, and the libraries of tests/win32/libraries that some
# cases put beside their program, go to $PANEPORT_BUILD_DIR/win32/<target>/, by default
# build/win32/<target>/ in the repository, with a linker map beside each one and a
# compile_commands.json that eng/mac/check-native-style.sh tidy reads. LLVM_MINGW names
# llvm-mingw's folder, as eng/mac/bootstrap.sh --forks hands it on. The script also runs on Linux
# and in Git Bash on Windows, with llvm-mingw for that system, because it needs nothing of macOS.
# It prints the SHA-256 value of each program, so that a build on another system can be compared
# with that of a CI log (check 5 of M7.3). A compile or a link that fails does not stop the
# script: it goes on and fails after the last program, so that one run lists every problem, which
# matters for a target whose code paths had no build before (S7.3.1). Bash 3.2 (C-0010 section 1).

set -euo pipefail

# The locale orders the files of a glob, and the checks are linked in that order, so one locale
# for every system keeps the bytes of the programs the same.
export LC_ALL=C

repo=$(cd "$(dirname "$0")/../.." && pwd)

fail() {
    printf 'build-win32-tests: %s\n' "$*" >&2
    exit 1
}

[ $# -eq 1 ] || fail "usage: eng/mac/build-win32-tests.sh <target>, where <target> is x86_64 or \
i686."
target=$1
# What the headers of a program must say of its target, and the image base of the two loader
# programs (S7.3.1). loader_base is the linker's default for the target, 0x140000000 for 64-bit
# programs and 0x400000 for 32-bit ones; loader_report_fixed.exe and fixed_hold.exe (S8.1.7) name
# it on the link, so that a change of the default cannot move the fixed-base image.
case "$target" in
    x86_64)
        expected_machine=IMAGE_FILE_MACHINE_AMD64
        loader_base=0x140000000
        ;;
    i686)
        expected_machine=IMAGE_FILE_MACHINE_I386
        loader_base=0x400000
        ;;
    *) fail "unknown target $target; the targets are x86_64 and i686." ;;
esac

# Why a program or a check, named without its extension, has no build for the target, or nothing
# when it has one (S7.3.1).
#
# i686, engine_addresses.exe: it asks for blocks of addresses that only 64-bit code can name.
#
# i686, constant_rows.exe: it times work of the graphics chip, for which DXMT makes the same shaders
# out of the same bytecode for both targets, so one build measures it.
#
# i686, shared_data.exe: its thunks are those of the x64 ntdll, and the thunks of the i386 ntdll
# have another form. Its check is still compiled into every program, with an i686 branch that fails
# and names M7.3, so that all programs link the same objects.
#
# i686, jit_unwind_check.c: the function tables of generated code, which 32-bit Windows does not
# have. jit.exe runs its other checks for i686 (S7.3.3).
#
# i686, seh_check.c, seh.exe and console.exe: seh_check.c uses __try, __except and __finally, and
# clang's backend stops on them for i686-w64-mingw32 with "assembler label
# 'L__ehtable$<function>' can not be undefined", as LLVM bug 25379 reports for i686-pc-windows-gnu;
# the first CI run of this build showed it with llvm-mingw's clang 23.1.5. The check is left out,
# and with it the two programs that call it. How 32-bit programs are tested for exception handling
# is for M7.3 to decide (S7.3.3 or S7.3.4); this stage does not work around the error.
skip_reason() {
    case "$target:$1" in
        i686:engine_addresses)
            echo "only 64-bit code can ask for its sizes of addresses."
            ;;
        i686:constant_rows)
            echo "one build measures the graphics chip's work, which is the same for both."
            ;;
        i686:shared_data)
            echo "its checks are for 64-bit programs."
            ;;
        i686:jit_unwind_check)
            echo "32-bit Windows has no function tables."
            ;;
        i686:steam_token)
            echo "it calls an export that only the 64-bit ntdll of the Wine fork has."
            ;;
        i686:seh_check)
            echo "clang cannot compile __try, __except and __finally for i686-w64-mingw32."
            ;;
        i686:seh | i686:console | i686:sections_large)
            echo "it runs the structured exception handling check, which has no i686 build."
            ;;
        i686:game_imports)
            echo "it names its imports as x86-64 programs do."
            ;;
    esac
}

[ -n "${LLVM_MINGW:-}" ] || fail "LLVM_MINGW is not set. Run eng/mac/bootstrap.sh --forks and the \
export line it prints."
compiler="$LLVM_MINGW/bin/$target-w64-mingw32-clang"
windres="$LLVM_MINGW/bin/$target-w64-mingw32-windres"
readobj="$LLVM_MINGW/bin/llvm-readobj"
[ -x "$compiler" ] || fail "$compiler is missing; LLVM_MINGW does not name an llvm-mingw folder."
[ -x "$windres" ] || fail "$windres is missing; LLVM_MINGW does not name an llvm-mingw folder."
[ -x "$readobj" ] || fail "$readobj is missing; LLVM_MINGW does not name an llvm-mingw folder."

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
out="$build_dir/win32/$target"
rm -rf "$out"
mkdir -p "$out/objects"

# UCRT formats the output, not mingw-w64's own printf, as for the C program of the runtime review
# in docs/design/forks.md section 9. The programs carry no debug info: the runtime objects of
# llvm-mingw hold the paths of the machine that built them, and ours would hold this one's, so
# the link drops it, and __FILE__ names our sources relative to the repository and llvm-mingw's
# headers under "llvm-mingw". A check after the link fails on any path of a home or temporary
# folder (C-0009 section 6). Sections are aligned to 16 KiB, the page size of Apple silicon, so
# that no host page holds both code and writable data (docs/design/runtime-macos-harness.md).
# sections.exe, sections_large.exe and game_imports.exe (L6) have the 4 KiB of the programs that
# players run, because what lies together in a host page then is what they test.
cflags=(-std=c17 -O2 -Wall -Wextra -Wpedantic -Werror -Wvla
    -D__USE_MINGW_ANSI_STDIO=0 "-ffile-prefix-map=$repo=." "-ffile-prefix-map=$LLVM_MINGW=llvm-mingw"
    -I "$repo/tests/win32/checks")
# ntdll's import library is linked because shared_data.exe calls three of ntdll's syscall
# exports through its imports, as programs that skip kernel32 do. gdi32 is linked for window.exe;
# the linker drops it from the others, which import nothing of it. Without a link time in the
# header, two builds of one commit with one llvm-mingw give the same bytes, which lets the runtime
# job check that the programs it runs are those of the builds job, which the ios job bundles
# (S4.0.3).
ldflags=(-Wl,--strip-debug -Wl,--no-insert-timestamp -lntdll -lgdi32)
# lld warns on every link that /align without /driver may give an image that does not run. The
# alignment is intended, for the reason above; any other link warning fails the build.
expected_link_warning="ld.lld: warning: /align specified without /driver; image may not run"

# The paths of this machine that no program may hold. HOME may be unset or empty, as in a
# stripped environment, and an empty or root HOME would match every program, so it counts only
# when it names a folder below the root.
local_paths=("$repo" "$LLVM_MINGW")
if [ -n "${HOME:-}" ] && [ "${HOME:-}" != / ]; then
    local_paths+=("$HOME")
fi
# Git Bash hands the compiler and the linker the Windows form of a path, C:/<folder> for
# /c/<folder>, so that is the form in which a program would hold it.
if command -v cygpath > /dev/null 2>&1; then
    for local_path in "${local_paths[@]}"; do
        local_paths+=("$(cygpath -m "$local_path")")
    done
fi

# The problems found so far. A compile or a link that fails is recorded, not fatal, and the script
# fails after the last program, with the list.
problems=0
problem_list=""
problem() {
    problems=$((problems + 1))
    problem_list="$problem_list  - $*"$'\n'
    printf 'build-win32-tests: %s\n' "$*" >&2
}

echo "build-win32-tests: $("$compiler" --version | head -n 1), target $target-w64-mingw32"

checks=()
for source in "$repo"/tests/win32/checks/*.c; do
    name=$(basename "$source" .c)
    reason=$(skip_reason "$name")
    if [ -n "$reason" ]; then
        echo "build-win32-tests: checks/$name.c is not built for $target: $reason"
        continue
    fi
    checks+=("$source")
done
programs=()
for source in "$repo"/tests/win32/programs/*.c; do
    name=$(basename "$source" .c)
    reason=$(skip_reason "$name")
    if [ -n "$reason" ]; then
        echo "build-win32-tests: $name.exe is not built for $target: $reason"
        continue
    fi
    programs+=("$source")
done

libraries=("$repo"/tests/win32/libraries/*.c)
# What text.exe has beyond its program's file, the modes for Chinese, Japanese and Korean letters
# among it. It is linked into that program alone.
text_sources=("$repo"/tests/win32/text/*.c)
sources=("${checks[@]}" "${programs[@]}" "${libraries[@]}" "${text_sources[@]}")

# A JSON string: backslashes and double quotes escaped, as the folders of a checkout may hold them.
json_string() {
    local value=$1
    value=${value//\\/\\\\}
    value=${value//\"/\\\"}
    printf '"%s"' "$value"
}

# Every source compiles once; compile_commands.json records the arguments of each command,
# with each member on a line of its own, as CMake writes it and eng/mac/check-native-style.sh
# reads it. As many compile at once as the machine has cores. What a compile prints goes into a file
# beside its object, and one that fails leaves a second file there, because a job in the background
# cannot add to the problems of this shell. Bash 3.2 cannot wait for any one job, so the loop looks.
cores=$(getconf _NPROCESSORS_ONLN)
database="$out/compile_commands.json"
printf '[\n' > "$database"
first=true
for source in "${sources[@]}"; do
    relative=${source#"$repo"/}
    object="$out/objects/$(printf '%s' "$relative" | tr '/' '_' | sed 's/\.c$/.o/')"
    # -fms-extensions gives __try, __except and __finally to tests/win32/checks/seh_check.c and
    # tests/win32/checks/jit_unwind_check.c, the only files that need them. With it,
    # clang-tidy's readability-duplicate-include reports includes that are not repeated, so no
    # other file gets it. Neither has an i686 build.
    flags=("${cflags[@]}")
    case "$source" in
        */seh_check.c | */jit_unwind_check.c) flags+=(-fms-extensions) ;;
    esac
    if [ "$first" = true ]; then
        first=false
    else
        printf ',\n' >> "$database"
    fi
    {
        printf '{\n  "directory": %s,\n  "arguments": [' "$(json_string "$repo")"
        separator=""
        for argument in "$compiler" "${flags[@]}" -c "$source" -o "$object"; do
            printf '%s%s' "$separator" "$(json_string "$argument")"
            separator=", "
        done
        printf '],\n  "file": %s\n}' "$(json_string "$source")"
    } >> "$database"
    while [ "$(jobs -rp | wc -l)" -ge "$cores" ]; do
        sleep 0.02
    done
    { "$compiler" "${flags[@]}" -c "$source" -o "$object" > "$object.txt" 2>&1 || : > "$object.failed"; } &
done
wait
printf '\n]\n' >> "$database"
for source in "${sources[@]}"; do
    relative=${source#"$repo"/}
    object="$out/objects/$(printf '%s' "$relative" | tr '/' '_' | sed 's/\.c$/.o/')"
    [ ! -f "$object.txt" ] || cat "$object.txt" >&2
    # Without the object it failed too, whatever ended it before it could say so.
    if [ -e "$object.failed" ] || [ ! -f "$object" ]; then
        problem "the compile of $relative failed."
    fi
    rm -f "$object.txt" "$object.failed"
done

# end_cases.c and thread_places.c need user32 and gdi32, which every program that links them loads,
# so only the two programs that use them do (S8.1.4).
shared_objects=()
end_objects=()
for source in "${checks[@]}"; do
    relative=${source#"$repo"/}
    object="$out/objects/$(printf '%s' "$relative" | tr '/' '_' | sed 's/\.c$/.o/')"
    case "$relative" in
        */end_cases.c | */thread_places.c) end_objects+=("$object") ;;
        *) shared_objects+=("$object") ;;
    esac
done

text_objects=()
for source in "${text_sources[@]}"; do
    relative=${source#"$repo"/}
    text_objects+=("$out/objects/$(printf '%s' "$relative" | tr '/' '_' | sed 's/\.c$/.o/')")
done

# Every program links every other check, so none links while a check is missing.
for object in "${shared_objects[@]}" "${end_objects[@]}"; do
    if [ ! -f "$object" ]; then
        printf 'build-win32-tests: the problems found (%d):\n%s' "$problems" "$problem_list" >&2
        fail "no program was linked, because a check did not compile."
    fi
done

# The headers that llvm-readobj read back from the program that is being checked, and three ways
# to ask them: the first word after "<name>:" on the first line that starts with that name,
# whether a flag is listed, as "<name> (0x<value>)", and how many lists of flags there are, as
# "Characteristics [ (0x<value>)": the file header has one, and the optional header has the one
# of the DLL characteristics. A flag that is absent from a list that is there is a finding; a list
# that is not there means that the headers were not read, and the flags prove nothing.
headers=""
header_value() {
    awk -v key="$1:" '$1 == key { print $2; exit }' <<< "$headers"
}
has_flag() {
    grep -q -E -- "^ *$1 [(]0x[0-9A-Fa-f]+[)]\$" <<< "$headers"
}
count_lists() {
    grep -c -E -- "^ *Characteristics \\[" <<< "$headers" || true
}
# What a number in the headers looks like, in hexadecimal or in decimal, for the arithmetic below.
number_pattern='^(0[xX][0-9A-Fa-f]+|[0-9]+)$'

# macOS has shasum, and Linux and Git Bash have sha256sum.
hash_of() {
    if command -v shasum > /dev/null 2>&1; then
        shasum -a 256 "$1" | cut -d ' ' -f 1
    else
        sha256sum "$1" | cut -d ' ' -f 1
    fi
}

# The link of the last program that failed with errors, so that a program that fails with the
# same errors, as every program does when a check needs a symbol that is missing, does not
# print them again.
failed_log=""
failed_name=""
# The libraries come first, because missing_dll.exe is linked against one of them.
for source in "${libraries[@]}" "${programs[@]}"; do
    name=$(basename "$source" .c)
    # A library is linked from its own object alone, without the checks and their output, and is
    # otherwise held to what a program is held to. --kill-at leaves the i686 calling convention's
    # "@8" out of its exported names, as Windows' own libraries do.
    image="$name.exe"
    objects=("${shared_objects[@]}")
    case "$source" in
        */tests/win32/libraries/*)
            image="$name.dll"
            objects=()
            ;;
        */proc_states.c | */proc_stragglers.c | */unix_abort.c) objects+=("${end_objects[@]}") ;;
        */programs/text.c) objects+=("${text_objects[@]}") ;;
    esac
    relative=${source#"$repo"/}
    object="$out/objects/$(printf '%s' "$relative" | tr '/' '_' | sed 's/\.c$/.o/')"
    link_log="$out/$name.link.txt"
    # The compile of this program failed and was reported.
    [ -f "$object" ] || continue
    # Of the end programs of S8.1.7, proc_d3d11.exe imports Direct3D 11 and the interface IDs of
    # dxguid, and proc_audio.exe imports COM for the enumerator of the audio endpoints. Of the rest:
    #
    # d3d11_triangle.exe, d3d11_load.exe and smoke.exe import Direct3D 11, DXGI and the shader
    # compiler; dxguid holds the interface IDs they ask for. d3d11_draws.exe, d3d11_scenes.exe,
    # d3d11_compute.exe, d3d11_stages.exe, d3d11_edges.exe, d3d11_rules.exe and constant_rows.exe,
    # which have no window, leave DXGI out; d3d11_refusals.exe, which makes swap chains, has it. d3d11_calls.exe imports Direct3D 11 alone, and
    # small_window.exe, dxgi_calls.exe and swap_chains.exe Direct3D 11 and DXGI. screen_sizes.exe
    # imports those two and DirectDraw, and dxguid holds the IDs of both. d3d10_stream.exe imports
    # Direct3D 10 and the shader compiler, and d3d10_draws.exe Direct3D 10. d3dx_textures.exe
    # imports Direct3D 11 and Direct3D 10, and loads the two D3DX libraries itself.
    # shader_includes.exe imports the shader compiler alone. direct2d.exe
    # imports Direct2D, Direct3D 10, whose compiler it uses, COM and uuid for its IDs; it loads
    # Direct3D 10.1, which has no import library, and DirectWrite itself.
    # saves.exe imports COM, whose memory the known folders'
    # paths come in, and uuid holds the IDs of those folders. missing_dll.exe imports
    # paneport_absent.dll, by the import library that the link of that library wrote, and nothing
    # brings the DLL along when it runs. tone.exe and smoke.exe import COM, with which they create
    # the enumerator of the audio endpoints; tone.exe loads XAudio2 itself, and smoke.exe loads
    # XInput. crypto.exe imports crypt32.dll, whose load is part of what it checks, and adapters.exe
    # imports iphlpapi.dll. sockets.exe imports Winsock. tls.exe imports Schannel's interface,
    # crypt32, winhttp and Winsock. text.exe loads DirectWrite and GDI+ itself, and uuid holds the
    # ID of IUnknown, which it answers for. proc_launcher.exe and proc_launcher_game.exe import
    # Winsock, and the game Direct3D 11. video_open.exe imports Media Foundation and COM.
    # game_imports.exe imports the modules of a real game. The other programs link none of them. The
    # array may be empty, which Bash 3.2 under set -u only accepts with the ${array[@]+...} form.
    program_libraries=()
    case "$name" in
        proc_d3d11) program_libraries=(-ld3d11 -ldxguid) ;;
        proc_audio) program_libraries=(-lole32) ;;
        proc_launcher) program_libraries=(-lws2_32) ;;
        proc_launcher_game) program_libraries=(-lws2_32 -ld3d11 -ldxguid) ;;
        d3d11_triangle) program_libraries=(-ld3d11 -ldxgi -ld3dcompiler_47 -ldxguid) ;;
        sockets) program_libraries=(-lws2_32) ;;
        d3d11_calls) program_libraries=(-ld3d11 -ldxguid) ;;
        d3d10_stream) program_libraries=(-ld3d10 -ld3dcompiler_47 -ldxguid) ;;
        d3d11_draws | d3d11_scenes | d3d11_compute | d3d11_stages | d3d11_edges | d3d11_rules | constant_rows) program_libraries=(-ld3d11 -ld3dcompiler_47 -ldxguid) ;;
        d3d11_refusals) program_libraries=(-ld3d11 -ldxgi -ld3dcompiler_47 -ldxguid) ;;
        d3d10_draws) program_libraries=(-ld3d10 -ldxguid) ;;
        d3dx_textures) program_libraries=(-ld3d11 -ld3d10 -ldxguid) ;;
        shader_includes) program_libraries=(-ld3dcompiler_47) ;;
        direct2d) program_libraries=(-ld2d1 -ld3d10 -lole32 -luuid -ldxguid) ;;
        d3d11_load) program_libraries=(-ld3d11 -ldxgi -ld3dcompiler_47 -ldxguid) ;;
        missing_dll) program_libraries=("$out/libpaneport_absent.a") ;;
        saves) program_libraries=(-lole32 -luuid) ;;
        small_window | dxgi_calls | swap_chains) program_libraries=(-ld3d11 -ldxgi -ldxguid) ;;
        screen_sizes) program_libraries=(-ld3d11 -ldxgi -lddraw -ldxguid) ;;
        tone) program_libraries=(-lole32) ;;
        crypto) program_libraries=(-lcrypt32) ;;
        adapters) program_libraries=(-liphlpapi -lws2_32) ;;
        tls) program_libraries=(-lsecur32 -lcrypt32 -lwinhttp -lws2_32) ;;
        smoke) program_libraries=(-ld3d11 -ldxgi -ld3dcompiler_47 -ldxguid -lole32) ;;
        text) program_libraries=(-luuid) ;;
        video_open) program_libraries=(-lmf -lmfplat -lmfreadwrite -lole32) ;;
        game_imports)
            program_libraries=(-lwininet -ld3d11 -ldbghelp -lwinmm -lws2_32 -lgdiplus -lcomctl32
                -lversion -lrpcrt4 -lmf -lmfplat -lcomdlg32 -ladvapi32 -lshell32 -lole32 -ldwmapi
                -limm32)
            ;;
    esac
    # A program with resources of its own has them in a .rc file beside its source.
    resources=()
    if [ -f "${source%.c}.rc" ]; then
        resources=("$out/objects/$name.rc.o")
        if ! "$windres" "${source%.c}.rc" "${resources[0]}"; then
            problem "the resources of $image failed to compile."
            continue
        fi
    fi
    # The two loader programs (S7.3.1) and fixed_hold.exe (S8.1.7) are linked with options of their
    # own, and every other program but vectored.exe with the linker's defaults. Windows moves an
    # image that is linked to be moved, which would change the lines that loader_report.exe prints from run to run, so
    # the two loader programs turn off dynamicbase, and with it the high-entropy flag that only
    # means something with it: the image then loads at its preferred base, as in Wine.
    # loader_report_fixed.exe and fixed_hold.exe have no relocations at all
    # (--disable-reloc-section, lld's /fixed), which sets IMAGE_FILE_RELOCS_STRIPPED in the file
    # header, and name their base. An i686 loader program or fixed_hold.exe is also linked large
    # address aware (--large-address-aware, IMAGE_FILE_LARGE_ADDRESS_AWARE), so that it may use the
    # memory above 2 GiB; x86-64 images are marked that way by default.
    kind=ordinary
    program_ldflags=()
    wanted_alignment=16384
    case "$name" in
        xinput1_3) program_ldflags=(-shared -Wl,--kill-at) ;;
        paneport_absent)
            program_ldflags=(-shared "-Wl,--out-implib=$out/libpaneport_absent.a")
            ;;
        sections | sections_large | game_imports) wanted_alignment=4096 ;;
        loader_report)
            kind=relocatable
            program_ldflags=(-Wl,--disable-dynamicbase -Wl,--disable-high-entropy-va)
            ;;
        loader_report_fixed | fixed_hold)
            kind=fixed
            program_ldflags=(-Wl,--disable-reloc-section -Wl,--disable-dynamicbase
                -Wl,--disable-high-entropy-va "-Wl,--image-base=$loader_base")
            ;;
        vectored)
            # Its i686 build also faults at an address above 2 GiB, and fails without this option.
            if [ "$target" = i686 ]; then
                program_ldflags=(-Wl,--large-address-aware)
            fi
            ;;
    esac
    if [ "$kind" != ordinary ] && [ "$target" = i686 ]; then
        program_ldflags+=(-Wl,--large-address-aware)
    fi
    if ! "$compiler" "${ldflags[@]}" "-Wl,--section-alignment,$wanted_alignment" \
        ${program_ldflags[@]+"${program_ldflags[@]}"} \
        "-Wl,-Map=$out/$name.map" -o "$out/$image" \
        "$object" ${resources[@]+"${resources[@]}"} ${objects[@]+"${objects[@]}"} ${program_libraries[@]+"${program_libraries[@]}"} \
        2> "$link_log"; then
        if [ -n "$failed_log" ] && cmp -s "$link_log" "$failed_log"; then
            problem "the link of $image failed with the errors of $failed_name."
        else
            cat "$link_log" >&2
            problem "the link of $image failed."
            failed_log=$link_log
            failed_name=$image
        fi
        continue
    fi
    unexpected=$(grep -v -x -F -- "$expected_link_warning" "$link_log" || true)
    if [ -n "$unexpected" ]; then
        printf '%s\n' "$unexpected" >&2
        problem "the link of $image printed more than the expected warning about /align."
        continue
    fi
    # The searches read the image with its NUL bytes removed and its backslashes turned into
    # slashes, so that they also find a path in a UTF-16LE string, and a __FILE__, which clang
    # writes with backslashes for this target once a prefix map is given.
    searched="$out/$name.searched"
    LC_ALL=C tr -d '\000' < "$out/$image" | LC_ALL=C tr '\\' '/' > "$searched"
    holds_path=false
    for local_path in "${local_paths[@]}"; do
        if LC_ALL=C grep -q -a -F -- "$local_path" "$searched"; then
            problem "$image holds the path $local_path of this machine."
            holds_path=true
        fi
    done
    if LC_ALL=C grep -q -a -E -- "/(Users|home|private/var|private/tmp|var/folders|tmp)/" \
        "$searched"; then
        problem "$image holds the path of a home or temporary folder."
        holds_path=true
    fi
    rm -f "$searched"
    [ "$holds_path" = false ] || continue
    # The machine type and the section alignment, read back from the program's headers; for a
    # loader program also what its link asked for (S7.3.1): the image base, whether it has base
    # relocations, and the flags of the file and DLL characteristics that follow from the options.
    if ! headers=$("$readobj" --file-headers "$out/$image"); then
        problem "llvm-readobj failed to read the headers of $image."
        continue
    fi
    # A field that the headers do not give reads as an empty string, which the arithmetic below
    # takes for 0, so that a program without relocations would pass the check of them. Each field
    # that is used has to be there, the numbers as numbers and the lists of flags as lists.
    unreadable=false
    for field in Machine SectionAlignment; do
        if [ -z "$(header_value "$field")" ]; then
            problem "$image: could not read $field from the headers."
            unreadable=true
        fi
    done
    if [ "$kind" != ordinary ]; then
        for field in ImageBase BaseRelocationTableSize; do
            if ! [[ $(header_value "$field") =~ $number_pattern ]]; then
                problem "$name.exe: could not read $field from the headers."
                unreadable=true
            fi
        done
        if [ "$(count_lists)" -lt 2 ]; then
            problem "$name.exe: could not read both lists of Characteristics from the headers."
            unreadable=true
        fi
    fi
    [ "$unreadable" = false ] || continue
    machine=$(header_value Machine)
    alignment=$(header_value SectionAlignment)
    summary="$machine, sections aligned to $alignment bytes"
    program_ok=true
    if [ "$machine" != "$expected_machine" ]; then
        problem "$image has the machine type $machine, not $expected_machine."
        program_ok=false
    fi
    if [ "$alignment" != "$wanted_alignment" ]; then
        problem "$image has the section alignment $alignment, not $wanted_alignment."
        program_ok=false
    fi
    if [ "$kind" != ordinary ]; then
        image_base=$(header_value ImageBase)
        relocations_size=$(header_value BaseRelocationTableSize)
        # The numbers are compared as numbers: readobj prints hexadecimal digits in capitals.
        if [ "$((image_base))" != "$((loader_base))" ]; then
            problem "$name.exe has the image base $image_base, not $loader_base."
            program_ok=false
        fi
        if has_flag IMAGE_DLL_CHARACTERISTICS_DYNAMIC_BASE; then
            problem "$name.exe is linked with dynamicbase, which would move its image."
            program_ok=false
        fi
        if has_flag IMAGE_DLL_CHARACTERISTICS_HIGH_ENTROPY_VA; then
            problem "$name.exe has IMAGE_DLL_CHARACTERISTICS_HIGH_ENTROPY_VA, which --disable-high-entropy-va clears."
            program_ok=false
        fi
        if [ "$kind" = fixed ]; then
            if [ "$((relocations_size))" != 0 ]; then
                problem "$name.exe has a relocation directory of $relocations_size bytes; it must have none."
                program_ok=false
            fi
            if ! has_flag IMAGE_FILE_RELOCS_STRIPPED; then
                problem "$name.exe lacks IMAGE_FILE_RELOCS_STRIPPED in its file header."
                program_ok=false
            fi
            summary="$summary, base $image_base, no relocations"
        else
            if [ "$((relocations_size))" = 0 ]; then
                problem "$name.exe has no relocation directory; it must have one."
                program_ok=false
            fi
            if has_flag IMAGE_FILE_RELOCS_STRIPPED; then
                problem "$name.exe has IMAGE_FILE_RELOCS_STRIPPED in its file header."
                program_ok=false
            fi
            summary="$summary, base $image_base, with relocations"
        fi
        if [ "$target" = i686 ]; then
            if has_flag IMAGE_FILE_LARGE_ADDRESS_AWARE; then
                summary="$summary, large address aware"
            else
                problem "$name.exe lacks IMAGE_FILE_LARGE_ADDRESS_AWARE in its file header."
                program_ok=false
            fi
        fi
    fi
    # What a shared check imports, every program imports, and loads into each of its processes.
    # proc_pool.exe has nothing but the shared checks, and its case pool_images depends on how many
    # processes' modules fit in the JIT pool.
    if [ "$name" = proc_pool ]; then
        if ! imports=$("$readobj" --coff-imports "$out/$image" | tr -d '\r' \
            | awk '$1 == "Name:" { print tolower($2) }' | sort -u) || [ -z "$imports" ]; then
            problem "llvm-readobj failed to read the imports of $image."
            continue
        fi
        others=$(grep -v -x -e 'ntdll\.dll' -e 'kernel32\.dll' -e 'api-ms-win-crt-[a-z0-9-]*\.dll' \
            <<< "$imports" | tr '\n' ' ' || true)
        if [ -n "$others" ]; then
            problem "$image imports ${others}through the shared checks, as every program then does."
            program_ok=false
        fi
    fi
    if ! hash=$(hash_of "$out/$image"); then
        problem "the SHA-256 value of $image could not be computed."
        program_ok=false
    fi
    if [ "$program_ok" = true ]; then
        echo "build-win32-tests: $image ($summary)"
        echo "build-win32-tests: sha256 $hash $target/$image"
    fi
done

if [ "$problems" -gt 0 ]; then
    printf 'build-win32-tests: the problems found (%d):\n%s' "$problems" "$problem_list" >&2
    fail "the build of the $target programs failed."
fi
echo "build-win32-tests: ${#programs[@]} programs in $out"
