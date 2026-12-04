#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT
# Puts the source release of LLVM that eng/toolchain.json pins as llvm-15 into <folder>, unchanged:
# the complete source of the LLVM libraries that DXMT's winemetal.so links, which comes beside the
# apps in the ios job's artifact of LGPL sources and beside a release's assets (C-0003 section 3).
# It downloads the archive over https, checks its SHA-256 against the pin, and checks that
# eng/release/bundle-components.json names the same file as a component's "release", so that the
# notices say where the archive is. --check makes no download: it only checks that the archive is in
# <folder> with the pinned SHA-256, as the last step before the upload does.
#
#   eng/mac/stage-llvm-source.sh <folder>           from the repository root
#   eng/mac/stage-llvm-source.sh --check <folder>   from the repository root, without the network
#   eng/mac/stage-llvm-source.sh --self-test        on files of its own, without the network
#
# plutil reads the pin, as in eng/mac/build-llvm.sh. Exit codes: 0 the archive is in place, 1 a
# check failed, 2 usage. Bash 3.2 (C-0010 section 1).
set -euo pipefail

me=stage-llvm-source
scheme=https
toolchain=eng/toolchain.json
mapping=eng/release/bundle-components.json
annotate=1

error() {
    echo "$me: $*" >&2
    if [ "$annotate" -eq 1 ] && [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::error title=LLVM source::$*"
    fi
}

pin() {
    if ! plutil -extract "tools.llvm-15.$1" raw -o - "$toolchain" 2> /dev/null; then
        error "$toolchain has no $1 for llvm-15."
        return 1
    fi
}

# The pinned URL and SHA-256, and the archive's file name, in url, sha256 and name.
read_pin() {
    url=$(pin downloads.osx-arm64.url) || return 1
    sha256=$(pin downloads.osx-arm64.sha256) || return 1
    case $url in
        "$scheme://"*) ;;
        *)
            error "the pinned URL $url is not $scheme."
            return 1
            ;;
    esac
    name=${url##*/}
    case $name in
        llvm-project-*.src.tar.xz) ;;
        *)
            error "the pinned URL $url does not end in an llvm-project-<version>.src.tar.xz file."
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

# Checks that <folder> holds the pinned archive with its SHA-256.
check() {
    local folder=$1 archive actual
    read_pin || return 1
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
    echo "$me: $archive is the pinned source release of LLVM, SHA-256 $sha256."
}

stage() {
    local folder=$1 part actual
    read_pin || return 1
    mkdir -p "$folder"
    part="$folder/$name.part"
    rm -f "$folder/$name" "$part"
    if ! curl --proto "=$scheme" --proto-redir "=$scheme" --fail --location --silent --show-error \
        --retry 3 --output "$part" "$url"; then
        rm -f "$part"
        error "could not download $url."
        return 1
    fi
    actual=$(hash_of "$part")
    if [ "$actual" != "$sha256" ]; then
        rm -f "$part"
        error "$url has the SHA-256 $actual, not the pinned $sha256."
        return 1
    fi
    mv "$part" "$folder/$name"
    check "$folder"
}

self_test() {
    local work up good failed=0 output
    work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/stage-llvm-source.XXXXXX")
    # shellcheck disable=SC2064 # The folder is known now.
    trap "rm -rf '$work'" EXIT
    up="$work/up"
    mkdir -p "$up"
    printf 'not really LLVM\n' > "$up/llvm-project-15.0.7.src.tar.xz"
    good=$(hash_of "$up/llvm-project-15.0.7.src.tar.xz")
    scheme=file
    annotate=0

    # Writes the fixture's pin and mapping: a URL, a SHA-256 and the mapping's release name.
    fixture() {
        printf '{ "tools": { "llvm-15": { "version": "15.0.7", "downloads": { "osx-arm64": { "url": "%s", "sha256": "%s" } } } } }\n' \
            "$1" "$2" > "$work/toolchain.json"
        printf '{ "components": { "LLVM": { "release": "%s" } } }\n' "$3" > "$work/mapping.json"
        toolchain="$work/toolchain.json"
        mapping="$work/mapping.json"
        rm -rf "$work/out"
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

    local pinned="file://$up/llvm-project-15.0.7.src.tar.xz"
    fixture "$pinned" "$good" llvm-project-15.0.7.src.tar.xz
    expect 0 "stages the pinned archive" stage "$work/out"
    if ! cmp -s "$up/llvm-project-15.0.7.src.tar.xz" "$work/out/llvm-project-15.0.7.src.tar.xz" \
        || [ -e "$work/out/llvm-project-15.0.7.src.tar.xz.part" ]; then
        echo "  FAIL the staged archive is the pinned file, unchanged, and nothing else is left"
        failed=1
    else
        echo "  ok   the staged archive is the pinned file, unchanged, and nothing else is left"
    fi
    expect 0 "--check passes on the staged archive" check "$work/out"
    printf 'changed\n' >> "$work/out/llvm-project-15.0.7.src.tar.xz"
    expect 1 "--check fails on an archive whose SHA-256 differs" check "$work/out"
    rm -f "$work/out/llvm-project-15.0.7.src.tar.xz"
    expect 1 "--check fails on a missing archive" check "$work/out"

    fixture "$pinned" "0000000000000000000000000000000000000000000000000000000000000000" llvm-project-15.0.7.src.tar.xz
    expect 1 "fails when the download's SHA-256 differs from the pin" stage "$work/out"
    if [ -n "$(ls -A "$work/out" 2> /dev/null)" ]; then
        echo "  FAIL and leaves nothing behind"
        failed=1
    else
        echo "  ok   and leaves nothing behind"
    fi
    fixture "file://$up/llvm-project-15.0.8.src.tar.xz" "$good" llvm-project-15.0.8.src.tar.xz
    expect 1 "fails when the pinned archive cannot be downloaded" stage "$work/out"
    fixture "$pinned" "$good" llvm-project-15.0.6.src.tar.xz
    expect 1 "fails when the mapping names another archive, so the notices would not point to it" stage "$work/out"
    fixture "http://example.invalid/llvm-project-15.0.7.src.tar.xz" "$good" llvm-project-15.0.7.src.tar.xz
    expect 1 "refuses a pinned URL of another scheme" stage "$work/out"
    fixture "file://$up/llvm.zip" "$good" llvm.zip
    expect 1 "refuses a pinned file that is not an llvm-project source archive" stage "$work/out"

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
