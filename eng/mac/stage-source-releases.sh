#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT
# Puts the source releases of other projects that LGPL libraries of the app have linked into them
# into <folder>, unchanged, as eng/toolchain.json pins them: LLVM's, llvm-15, whose libraries DXMT's
# winemetal.so links, and FreeType's, freetype, which the Wine fork's dwrite.so and win32u.so
# link. They come beside the apps in the ios job's artifact of LGPL sources and beside a release's
# assets (C-0003 section 3). It downloads each archive over https, checks its SHA-256 against the
# pin, and checks that eng/release/bundle-components.json names the same file as a component's
# "release", so that the notices say where the archive is. --check makes no download: it only checks
# that the archives are in <folder> with the pinned SHA-256s, as the last step before the upload
# does.
#
#   eng/mac/stage-source-releases.sh <folder>           from the repository root
#   eng/mac/stage-source-releases.sh --check <folder>   from the repository root, without the network
#   eng/mac/stage-source-releases.sh --self-test        on files of its own, without the network
#
# plutil reads the pins, as in eng/mac/build-llvm.sh. Exit codes: 0 the archives are in place, 1 a
# check failed, 2 usage. Bash 3.2 (C-0010 section 1).
set -euo pipefail

me=stage-source-releases
scheme=https
toolchain=eng/toolchain.json
mapping=eng/release/bundle-components.json
annotate=1
tools="llvm-15 freetype"

error() {
    echo "$me: $*" >&2
    if [ "$annotate" -eq 1 ] && [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::error title=Source releases::$*"
    fi
}

# pin <tool> <key>
pin() {
    if ! plutil -extract "tools.$1.$2" raw -o - "$toolchain" 2> /dev/null; then
        error "$toolchain has no $2 for $1."
        return 1
    fi
}

# The pinned URL and SHA-256 of a tool, and its archive's file name, in url, sha256 and name.
read_pin() {
    local tool=$1 form
    url=$(pin "$tool" downloads.osx-arm64.url) || return 1
    sha256=$(pin "$tool" downloads.osx-arm64.sha256) || return 1
    case $url in
        "$scheme://"*) ;;
        *)
            error "the pinned URL $url is not $scheme."
            return 1
            ;;
    esac
    case $tool in
        llvm-15) form='llvm-project-*.src.tar.xz' ;;
        freetype) form='freetype-*.tar.xz' ;;
        *)
            error "the script does not know the name of a source release of $tool."
            return 1
            ;;
    esac
    name=${url##*/}
    # shellcheck disable=SC2254 # The form is a pattern.
    case $name in
        $form) ;;
        *)
            error "the pinned URL $url does not end in a file of the form $form."
            return 1
            ;;
    esac
    if ! grep -F -q "\"release\": \"$name\"" "$mapping"; then
        error "$mapping names no component's \"release\" $name, so the notices would not say where it is."
        return 1
    fi
}

hash_of() {
    shasum -a 256 "$1" | cut -d ' ' -f 1
}

# Checks that <folder> holds a tool's pinned archive with its SHA-256.
check_one() {
    local tool=$1 folder=$2 archive actual
    read_pin "$tool" || return 1
    archive="$folder/$name"
    if [ ! -f "$archive" ]; then
        error "$archive is missing."
        return 1
    fi
    actual=$(hash_of "$archive")
    if [ "$actual" != "$sha256" ]; then
        error "$archive has the SHA-256 $actual, not the pinned $sha256."
        return 1
    fi
    echo "$me: $archive is the pinned source release of $tool, SHA-256 $sha256."
}

stage_one() {
    local tool=$1 folder=$2 actual
    read_pin "$tool" || return 1
    mkdir -p "$folder"
    rm -f "${folder:?}/${name:?}" "${folder:?}/${name:?}.part"
    if ! curl --proto "=$scheme" --proto-redir "=$scheme" --fail --location --silent --show-error \
        --retry 3 --output "$folder/$name.part" "$url"; then
        rm -f "${folder:?}/${name:?}.part"
        error "could not download $url."
        return 1
    fi
    actual=$(hash_of "$folder/$name.part")
    if [ "$actual" != "$sha256" ]; then
        rm -f "${folder:?}/${name:?}.part"
        error "$url has the SHA-256 $actual, not the pinned $sha256."
        return 1
    fi
    mv "$folder/$name.part" "$folder/$name"
    check_one "$tool" "$folder"
}

# Every tool is tried, so that one run names all problems.
check() {
    local tool status=0
    for tool in $tools; do
        check_one "$tool" "$1" || status=1
    done
    return "$status"
}

stage() {
    local tool status=0
    for tool in $tools; do
        stage_one "$tool" "$1" || status=1
    done
    return "$status"
}

self_test() {
    local work up good good_freetype failed=0 output cases=0
    work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/stage-source-releases.XXXXXX")
    # shellcheck disable=SC2064 # The folder is known now.
    trap "rm -rf '${work:?}'" EXIT
    up="$work/up"
    mkdir -p "$up"
    local llvm=llvm-project-15.0.7.src.tar.xz freetype=freetype-2.15.0.tar.xz
    printf 'not really LLVM\n' > "$up/$llvm"
    printf 'not really FreeType\n' > "$up/$freetype"
    good=$(hash_of "$up/$llvm")
    good_freetype=$(hash_of "$up/$freetype")
    scheme=file
    annotate=0

    # Writes the fixture's pins and mapping, and names a new output folder in out: LLVM's URL,
    # SHA-256 and release name in the mapping, and optionally FreeType's, which are right when they
    # are not given.
    fixture() {
        printf '{ "tools": { "llvm-15": { "version": "15.0.7", "downloads": { "osx-arm64": { "url": "%s", "sha256": "%s" } } }, "freetype": { "version": "2.15.0", "downloads": { "osx-arm64": { "url": "%s", "sha256": "%s" } } } } }\n' \
            "$1" "$2" "${4:-file://$up/$freetype}" "${5:-$good_freetype}" > "$work/toolchain.json"
        printf '{ "components": { "LLVM": { "release": "%s" }, "FreeType": { "release": "%s" } } }\n' \
            "$3" "${6:-$freetype}" > "$work/mapping.json"
        toolchain="$work/toolchain.json"
        mapping="$work/mapping.json"
        cases=$((cases + 1))
        out="$work/out-$cases"
    }

    expect() {
        local wanted=$1 what=$2
        shift 2
        if output=$("$@" 2>&1); then
            result=0
        else
            result=1
        fi
        if [ "$result" -eq "$wanted" ]; then
            echo "  ok   $what"
        else
            echo "  FAIL $what"
            printf '%s\n' "$output" | sed 's/^/       /'
            failed=1
        fi
    }

    # What the output folder must hold, as one line of sorted names.
    expect_files() {
        local what=$1 wanted=$2 found
        found=$(ls -A "$out" 2> /dev/null | LC_ALL=C sort | tr '\n' ' ') || true
        if [ "${found% }" = "$wanted" ]; then
            echo "  ok   $what"
        else
            echo "  FAIL $what: the folder holds ${found:-nothing}"
            failed=1
        fi
    }

    local pinned="file://$up/$llvm" zeros
    zeros=0000000000000000000000000000000000000000000000000000000000000000
    fixture "$pinned" "$good" "$llvm"
    expect 0 "stages both pinned archives" stage "$out"
    expect_files "and nothing else is left" "$freetype $llvm"
    if cmp -s "$up/$llvm" "$out/$llvm" && cmp -s "$up/$freetype" "$out/$freetype"; then
        echo "  ok   the staged archives are the pinned files, unchanged"
    else
        echo "  FAIL the staged archives are the pinned files, unchanged"
        failed=1
    fi
    expect 0 "--check passes on the staged archives" check "$out"
    printf 'changed\n' >> "$out/$llvm"
    expect 1 "--check fails on an archive whose SHA-256 differs" check "$out"
    cp "$up/$llvm" "$out/$llvm"
    mv "$out/$freetype" "$out/elsewhere"
    expect 1 "--check fails when the second archive is missing" check "$out"

    fixture "$pinned" "$zeros" "$llvm"
    expect 1 "fails when the first download's SHA-256 differs from the pin" stage "$out"
    expect_files "and leaves only the archive that is right" "$freetype"
    fixture "$pinned" "$good" "$llvm" "file://$up/$freetype" "$zeros"
    expect 1 "fails when the second download's SHA-256 differs from the pin" stage "$out"
    expect_files "and leaves only the archive that is right" "$llvm"
    fixture "file://$up/llvm-project-15.0.8.src.tar.xz" "$good" llvm-project-15.0.8.src.tar.xz
    expect 1 "fails when a pinned archive cannot be downloaded" stage "$out"
    fixture "$pinned" "$good" llvm-project-15.0.6.src.tar.xz
    expect 1 "fails when the mapping names another archive of LLVM, so the notices would not point to it" stage "$out"
    fixture "$pinned" "$good" "$llvm" "file://$up/$freetype" "$good_freetype" freetype-2.14.0.tar.xz
    expect 1 "fails when the mapping names another archive of FreeType" stage "$out"
    fixture "http://example.invalid/$llvm" "$good" "$llvm"
    expect 1 "refuses a pinned URL of another scheme" stage "$out"
    fixture "file://$up/llvm.zip" "$good" llvm.zip
    expect 1 "refuses a pinned file that is not a source release" stage "$out"

    if [ "$failed" -ne 0 ]; then
        echo "$me: the self-test failed." >&2
        return 1
    fi
    echo "$me: the self-test passed."
}

case "${1:-}" in
    --self-test)
        [ $# -eq 1 ] || { echo "usage: $0 <folder> | --check <folder> | --self-test" >&2; exit 2; }
        self_test
        ;;
    --check)
        [ $# -eq 2 ] || { echo "usage: $0 <folder> | --check <folder> | --self-test" >&2; exit 2; }
        check "$2"
        ;;
    '' | -*)
        echo "usage: $0 <folder> | --check <folder> | --self-test" >&2
        exit 2
        ;;
    *)
        [ $# -eq 1 ] || { echo "usage: $0 <folder> | --check <folder> | --self-test" >&2; exit 2; }
        stage "$1"
        ;;
esac
