#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Puts the font for Chinese, Japanese and Korean letters into <folder>, under the name that its
# address ends in: the file that eng/toolchain.json pins as noto-sans-cjk by its URL and SHA-256
# (docs/design/fonts.md). eng/mac/build-wine.sh calls it and puts the font beside Wine's own, and
# the key of Wine's build covers the pin and this script (eng/mac/cache-keys.sh).
#
#   eng/mac/fetch-cjk-font.sh <folder>
#   eng/mac/fetch-cjk-font.sh --self-test     on files of its own and a curl of its own
#
# A file of that name that the folder holds already, with the pinned SHA-256, is used as it is and
# nothing is requested, so a file that was copied there by hand serves too; one with another
# SHA-256 is fetched again. The download goes to <name>.part, which gets the font's name only once
# its SHA-256 is the pinned one and is removed after every failure. The host has answered HTTP 429
# when several jobs fetched at once (eng/release/fetch-upstream-texts.sh), so a try that gets a 408,
# a 425, a 429, a 5xx status or a transfer that breaks off is repeated, up to 6 tries in all, after
# 10, 20, 40 and then 60 seconds. Exit codes: 0 the font is in place, 1 it could not be fetched or
# differs, 2 usage. plutil reads the pin, as in eng/mac/build-freetype.sh. Bash 3.2 (C-0010
# section 1).

set -euo pipefail

me=fetch-cjk-font
repo=$(cd "$(dirname "$0")/../.." && pwd)
scheme=https
curl=curl
max_tries=6
first_delay=10
longest_delay=60
# Far above the font's 19 MB: a longer answer is no font.
max_size=67108864
sleeping=1
part=

say() {
    printf '%s: %s\n' "$me" "$*"
}

fail() {
    printf '%s: %s\n' "$me" "$*" >&2
    exit 1
}

# Fails and leaves no half file behind.
give_up() {
    rm -f "$part"
    fail "$@"
}

# The part of a download that an interrupt cut off goes too.
cleanup() {
    [ -z "$part" ] || rm -f "$part"
}
trap cleanup EXIT

hash_of() {
    shasum -a 256 "$1" | cut -d ' ' -f 1
}

# fetch <folder> <url> <sha256>
fetch() {
    local folder=$1 url=$2 sha256=$3 file found code rc why tries=1 delay=$first_delay
    file="$folder/${url##*/}"
    mkdir -p "$folder" || fail "the folder $folder cannot be made."
    if [ -f "$file" ]; then
        found=$(hash_of "$file")
        if [ "$found" = "$sha256" ]; then
            say "$file is there already, with the pinned SHA-256."
            return 0
        fi
        say "$file has the SHA-256 $found, not the pinned $sha256, so it is fetched again."
        rm -f "$file"
    fi
    part="$file.part"
    say "downloading $url"
    while true; do
        rm -f "$part"
        rc=0
        # A transfer of less than 1 KiB each second for a minute counts as broken off.
        code=$("$curl" --proto "=$scheme" --proto-redir "=$scheme" --silent --show-error --location \
            --max-redirs 3 --max-filesize "$max_size" --connect-timeout 20 --speed-limit 1024 \
            --speed-time 60 --output "$part" --write-out '%{http_code}' "$url" < /dev/null) || rc=$?
        case "$rc:$code" in
            # A file: address, which the self-test uses, has no status.
            0:200 | 0:000) break ;;
            0:408 | 0:425 | 0:429 | 0:5??) why="the server answered HTTP $code" ;;
            0:*) give_up "$url: the server answered HTTP $code." ;;
            6:* | 7:* | 16:* | 18:* | 28:* | 35:* | 52:* | 55:* | 56:* | 92:*)
                why="the transfer failed with curl error $rc"
                ;;
            63:*) give_up "$url is larger than $max_size bytes, so it is not the font." ;;
            *) give_up "$url: curl failed with error $rc." ;;
        esac
        [ "$tries" -lt "$max_tries" ] || give_up "$url could not be fetched in $max_tries tries: $why."
        tries=$((tries + 1))
        say "$why; trying again in $delay seconds (try $tries of $max_tries)."
        [ "$sleeping" -eq 0 ] || sleep "$delay"
        delay=$((delay * 2))
        [ "$delay" -le "$longest_delay" ] || delay=$longest_delay
    done
    [ -f "$part" ] || give_up "$url: curl reported no error and wrote no file."
    found=$(hash_of "$part")
    [ "$found" = "$sha256" ] || give_up "$url has the SHA-256 $found, not the pinned $sha256."
    mv "$part" "$file" || give_up "$part cannot be renamed to $file."
    part=
    say "$file has the pinned SHA-256."
}

self_test() {
    local work up out good zeros name=NotoSansCJK-Regular.ttc failed=0 output result
    work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/fetch-cjk-font.XXXXXX")
    # shellcheck disable=SC2064 # The folder is known now.
    trap "rm -rf '${work:?}'" EXIT
    up="$work/up"
    out="$work/out"
    mkdir -p "$up"
    printf 'not really a font, but long enough to be cut in half\n' > "$up/$name"
    good=$(hash_of "$up/$name")
    zeros=0000000000000000000000000000000000000000000000000000000000000000
    scheme=file
    sleeping=0

    # A curl that answers each try from a plan, a line "<exit code> <status> <body>" for each try,
    # of which the last repeats; the body is all of the file, half of it or a page of the server.
    cat > "$work/curl" << 'STUB'
#!/bin/bash
set -eu
here=$(dirname "$0")
output=
while [ $# -gt 0 ]; do
    case $1 in
        --output) output=$2; shift ;;
        --proto | --proto-redir | --max-redirs | --max-filesize | --connect-timeout) shift ;;
        --speed-limit | --speed-time | --write-out) shift ;;
    esac
    shift
done
calls=0
if [ -f "$here/calls" ]; then calls=$(cat "$here/calls"); fi
calls=$((calls + 1))
echo "$calls" > "$here/calls"
line=$(sed -n "${calls}p" "$here/plan")
if [ -z "$line" ]; then line=$(tail -n 1 "$here/plan"); fi
read -r rc code body <<< "$line"
case $body in
    all) cp "$here/up/NotoSansCJK-Regular.ttc" "$output" ;;
    half) head -c 20 "$here/up/NotoSansCJK-Regular.ttc" > "$output" ;;
    *) echo "a page of the server" > "$output" ;;
esac
printf '%s' "$code"
exit "$rc"
STUB
    chmod +x "$work/curl"

    # expect <exit code> <what> <url> <sha256>: a fetch into the folder $out.
    expect() {
        local wanted=$1 what=$2
        shift 2
        result=0
        output=$(fetch "$out" "$@" 2>&1) || result=$?
        if [ "$result" -eq "$wanted" ]; then
            echo "  ok   $what"
        else
            echo "  FAIL $what (exit $result, wanted $wanted)"
            printf '%s\n' "$output" | sed 's/^/       /'
            failed=1
        fi
    }
    # check <what> <command>: the command is a line of shell that must succeed.
    check() {
        if eval "$2"; then
            echo "  ok   $1"
        else
            echo "  FAIL $1"
            failed=1
        fi
    }
    # What the folder holds, as one line of names.
    holds() {
        ls -A "$out" 2> /dev/null | tr '\n' ' '
    }
    tries() {
        cat "$work/calls" 2> /dev/null || echo 0
    }
    # A new folder and a plan for the curl above.
    plan() {
        rm -rf "${out:?}" "${work:?}/calls"
        printf '%s\n' "$@" > "$work/plan"
    }

    local url="file://$up/$name"
    expect 0 "fetches the file with the pinned SHA-256" "$url" "$good"
    check "the folder holds that file and nothing else" 'cmp -s "$up/$name" "$out/$name" && [ "$(holds)" = "$name " ]'
    expect 0 "takes a file that is there already" "file://$work/no-such/$name" "$good"
    check "without a request" 'case $output in *"is there already"*) true ;; *) false ;; esac'
    printf 'changed\n' >> "$out/$name"
    expect 0 "fetches again a file that is there with another SHA-256" "$url" "$good"
    check "the folder holds the right file" 'cmp -s "$up/$name" "$out/$name" && [ "$(holds)" = "$name " ]'
    rm -rf "${out:?}"
    expect 1 "fails on a download whose SHA-256 differs from the pin" "$url" "$zeros"
    check "names both and leaves no file" \
        '[ -z "$(holds)" ] && case $output in *"$good, not the pinned $zeros"*) true ;; *) false ;; esac'
    expect 1 "fails when there is nothing to download" "file://$work/no-such/$name" "$good"
    check "and leaves no file" '[ -z "$(holds)" ]'

    curl="$work/curl"
    scheme=https
    url="https://example.invalid/$name"
    plan "18 200 half" "0 429 page" "56 000 half" "0 200 all"
    expect 0 "tries again after a broken transfer and after a 429" "$url" "$good"
    check "the file came on the fourth try, whole" \
        '[ "$(tries)" = 4 ] && cmp -s "$up/$name" "$out/$name" && [ "$(holds)" = "$name " ]'
    plan "18 200 half"
    expect 1 "gives up on a transfer that always breaks off" "$url" "$good"
    check "after 6 tries, and leaves no half file" '[ "$(tries)" = 6 ] && [ -z "$(holds)" ]'
    plan "0 404 page"
    expect 1 "does not try again after a 404" "$url" "$good"
    check "it tried once and left no file" '[ "$(tries)" = 1 ] && [ -z "$(holds)" ]'
    plan "0 200 half"
    expect 1 "fails on a short file that curl took for whole" "$url" "$good"
    check "it tried once and left no file" '[ "$(tries)" = 1 ] && [ -z "$(holds)" ]'

    if [ "$failed" -ne 0 ]; then
        echo "$me: the self-test failed." >&2
        return 1
    fi
    say "the self-test passed."
}

usage="usage: $0 <folder> | --self-test"
case "${1:-}" in
    --self-test)
        [ $# -eq 1 ] || { echo "$usage" >&2; exit 2; }
        self_test
        ;;
    '' | -*)
        echo "$usage" >&2
        exit 2
        ;;
    *)
        [ $# -eq 1 ] || { echo "$usage" >&2; exit 2; }
        pin() {
            plutil -extract "tools.noto-sans-cjk.downloads.osx-arm64.$1" raw -o - "$repo/eng/toolchain.json" \
                || fail "eng/toolchain.json has no $1 for noto-sans-cjk."
        }
        url=$(pin url)
        sha256=$(pin sha256)
        fetch "$1" "$url" "$sha256"
        ;;
esac
