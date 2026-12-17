#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Puts the license texts that no package ships into <folder>, one file for each text, named by its
# SHA-256, where tools/GenerateNotices.cs reads them (S9.1.1; docs/design/release-engineering.md
# section 1). <list> has a line "<sha256> <url>" for each text, which the generator prints with
# --list-upstream. Every file is checked against its SHA-256, the ones that the folder holds
# already, such as those that the job restored from its cache, as much as the ones fetched: a file
# is kept only if its hash is the one that its name and the list give, and a file or a folder that
# the list does not name is removed, so that on success the folder holds exactly the texts of the
# list, which is what the job then saves to the cache.
#
#   eng/release/fetch-upstream-texts.sh <list> <folder>
#   eng/release/fetch-upstream-texts.sh --self-test       with a curl of its own, without the network
#
# A missing text comes from https://raw.githubusercontent.com/ only, over https only, with a limit
# of 4 MiB, and it must have the SHA-256 that the list gives; a text that differs is not tried
# again. The host answered HTTP 429 for two texts when several jobs fetched at once (run
# 50022262278, 2026-12-17), so a try that gets a 429, a 408, a 425, a 5xx status or a network error
# is repeated, up to 6 tries in all, after 10, 20, 40 and then 60 seconds, or after the seconds of a
# Retry-After header if there are more, at most 120, and up to 4 seconds longer, so that jobs that
# failed together do not come back together. All the pauses of a run together take at most 600
# seconds; once they are used up, each text that is left gets one try. curl's own --retry is not
# used: it repeats an HTTP status only when curl reports it as error 22, and in that run curl
# reported the 429 as error 56. A text that fails does not stop the others, so that one run shows
# every failure. Exit codes: 0 every text is in place, 1 a text is missing or differs, 2 usage.
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

me=fetch-upstream-texts
prefix=https://raw.githubusercontent.com/
max_filesize=4194304
max_tries=6
first_delay=10
longest_delay=60
longest_retry_after=120
delay_budget=600
annotate=1
sleeping=1
delayed=0
delay=0
nl='
'

error() {
    echo "$me: $*" >&2
    if [ "$annotate" -eq 1 ] && [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::error title=Upstream texts::$*"
    fi
}

warning() {
    echo "$me: $*"
    if [ "$annotate" -eq 1 ] && [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::warning title=Upstream texts::$*"
    fi
}

hash_of() {
    shasum -a 256 "$1" | cut -d ' ' -f 1
}

# The seconds that the last response in the header file $1 gave as Retry-After; nothing if it gave
# none, or a date, or more than six digits.
retry_after() {
    [ -f "$1" ] || return 0
    tr -d '\r' < "$1" | awk '
        /^HTTP\// { value = "" }
        tolower($1) == "retry-after:" { value = $2 }
        END { if (value ~ /^[0-9]+$/ && length(value) <= 6) print value }
    ' || true
}

# Sets delay to the seconds to wait after the $1th try failed, when the server asked for $2 seconds
# or for none.
next_delay() {
    local tries="$1" after="$2" n=1
    delay=$first_delay
    while [ "$n" -lt "$tries" ]; do
        delay=$((delay * 2))
        n=$((n + 1))
    done
    [ "$delay" -le "$longest_delay" ] || delay=$longest_delay
    if [ -n "$after" ]; then
        [ "$after" -le "$longest_retry_after" ] || after=$longest_retry_after
        [ "$after" -le "$delay" ] || delay=$after
    fi
    delay=$((delay + RANDOM % 5))
}

# Downloads the URL $1 into the file $2. Returns 0 when the host answered 200 with a body within the
# limit, and 1 when it did not, after repeating the tries for as long as the answer may change.
download() {
    local url="$1" file="$2" tries=1 code rc why after left
    while true; do
        rm -f "$file" "$file.headers"
        rc=0
        code=$(curl --proto '=https' --proto-redir '=https' --silent --show-error --location \
            --max-redirs 3 --max-filesize "$max_filesize" --connect-timeout 20 --max-time 120 \
            --dump-header "$file.headers" --output "$file" --write-out '%{http_code}' "$url" \
            < /dev/null) || rc=$?
        case "$rc:$code" in
            0:200)
                rm -f "$file.headers"
                return 0
                ;;
            0:408 | 0:425 | 0:429 | 0:5??)
                why="HTTP $code"
                ;;
            0:*)
                error "$url answered HTTP $code."
                break
                ;;
            6:* | 7:* | 16:* | 18:* | 28:* | 35:* | 52:* | 55:* | 56:* | 92:*)
                why="curl error $rc"
                ;;
            63:*)
                error "$url is larger than $max_filesize bytes."
                break
                ;;
            *)
                error "curl failed with error $rc on $url."
                break
                ;;
        esac
        if [ "$tries" -ge "$max_tries" ]; then
            error "$url could not be fetched: $why on each of $tries tries."
            break
        fi
        after=$(retry_after "$file.headers")
        next_delay "$tries" "$after"
        left=$((delay_budget - delayed))
        if [ "$left" -le 0 ]; then
            error "$url could not be fetched: $why, and the $delay_budget seconds for pauses are used up."
            break
        fi
        [ "$delay" -le "$left" ] || delay=$left
        if [ "$tries" -eq 1 ]; then
            warning "$url: $why; trying again in $delay seconds (try 2 of $max_tries)."
        else
            echo "$me: $url: $why; trying again in $delay seconds (try $((tries + 1)) of $max_tries)."
        fi
        [ "$sleeping" -eq 0 ] || sleep "$delay"
        delayed=$((delayed + delay))
        tries=$((tries + 1))
    done
    rm -f "$file" "$file.headers"
    return 1
}

# Puts the texts of the list $1 into the folder $2.
fetch_all() {
    local list="$1" folder="$2" hash url extra file part actual entry name ok
    local known="$nl" total=0 kept=0 fetched=0 removed=0 status=0
    mkdir -p "$folder"
    while read -r hash url extra || [ -n "$hash" ]; do
        [ -n "$hash" ] || continue
        total=$((total + 1))
        ok=1
        case $hash in
            *[!0-9a-f]*) ok=0 ;;
        esac
        [ "${#hash}" -eq 64 ] || ok=0
        case $url in
            "$prefix"?*) ;;
            *) ok=0 ;;
        esac
        [ -z "$extra" ] || ok=0
        if [ "$ok" -eq 0 ]; then
            error "the line \"$hash $url${extra:+ $extra}\" of $list is not a SHA-256 and a URL below $prefix."
            status=1
            continue
        fi
        known="$known$hash$nl"
        file="$folder/$hash"
        if [ -e "$file" ] || [ -L "$file" ]; then
            if [ -f "$file" ] && [ ! -L "$file" ] && [ "$(hash_of "$file")" = "$hash" ]; then
                echo "Already there: $url ($hash)."
                kept=$((kept + 1))
                continue
            fi
            echo "$me: $file is not the text with that SHA-256, so it is fetched again."
            rm -rf "$file"
        fi
        part="$file.part"
        if ! download "$url" "$part"; then
            status=1
            continue
        fi
        actual=$(hash_of "$part")
        if [ "$actual" != "$hash" ]; then
            error "$url has the SHA-256 $actual, but eng/release/bundle-components.json gives $hash."
            rm -f "$part"
            status=1
            continue
        fi
        mv "$part" "$file"
        echo "Fetched $url ($hash)."
        fetched=$((fetched + 1))
    done < "$list"
    if [ "$total" -eq 0 ]; then
        error "$list names no text."
        return 1
    fi
    if [ "$status" -eq 0 ]; then
        for entry in "$folder"/*; do
            { [ -e "$entry" ] || [ -L "$entry" ]; } || continue
            name=${entry##*/}
            case $known in
                *"$nl$name$nl"*) ;;
                *)
                    rm -rf "$entry"
                    removed=$((removed + 1))
                    ;;
            esac
        done
    fi
    echo "$me: $total texts: $kept already there, $fetched fetched, $removed other files removed."
    return "$status"
}

self_test() {
    local work failed=0 output result ha hb hc out base
    work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/fetch-upstream-texts.XXXXXX")
    # shellcheck disable=SC2064 # The folder is known now.
    trap "rm -rf '$work'" EXIT
    PLAN="$work/plan"
    export PLAN
    mkdir -p "$work/bin" "$work/up" "$PLAN"
    annotate=0
    sleeping=0
    out="$work/out"
    base=https://raw.githubusercontent.com/owner/repo/0123456789abcdef0123456789abcdef01234567

    # The curl of the self-test answers each try of a text from its plan, a file with one line for
    # each try: "code=<status> [rc=<curl's exit code>] [after=<Retry-After>] [file=<body>]". It
    # refuses any request that is not https only, so that the script cannot lose that.
    cat > "$work/bin/curl" << 'STUB'
#!/bin/bash
set -eu
output= headers= url= proto= redir= write=
while [ $# -gt 0 ]; do
    case $1 in
        --proto) proto=$2; shift ;;
        --proto-redir) redir=$2; shift ;;
        --output) output=$2; shift ;;
        --dump-header) headers=$2; shift ;;
        --write-out) write=$2; shift ;;
        --max-filesize | --connect-timeout | --max-time | --max-redirs) shift ;;
        --silent | --show-error | --location) ;;
        -*) echo "curl stub: unexpected option $1" >&2; exit 2 ;;
        *) url=$1 ;;
    esac
    shift
done
if [ "$proto" != "=https" ] || [ "$redir" != "=https" ]; then
    echo "curl stub: the request is not https only" >&2
    exit 2
fi
name=${url##*/}
tries=0
if [ -f "$PLAN/$name.calls" ]; then tries=$(cat "$PLAN/$name.calls"); fi
tries=$((tries + 1))
echo "$tries" > "$PLAN/$name.calls"
echo "$url" >> "$PLAN/all.calls"
line=$(sed -n "${tries}p" "$PLAN/$name")
if [ -z "$line" ]; then line=$(tail -n 1 "$PLAN/$name"); fi
code=000 rc=0 after= file=
for field in $line; do
    case $field in
        code=*) code=${field#code=} ;;
        rc=*) rc=${field#rc=} ;;
        after=*) after=${field#after=} ;;
        file=*) file=${field#file=} ;;
    esac
done
printf 'HTTP/2 %s \r\n' "$code" > "$headers"
if [ -n "$after" ]; then printf 'retry-after: %s\r\n' "$after" >> "$headers"; fi
printf '\r\n' >> "$headers"
if [ -n "$file" ]; then cp "$file" "$output"; else : > "$output"; fi
if [ "$write" = '%{http_code}' ]; then printf '%s' "$code"; fi
exit "$rc"
STUB
    chmod +x "$work/bin/curl"
    PATH="$work/bin:$PATH"

    printf 'License text a\n' > "$work/up/a"
    printf 'License text b\nwith two lines\n' > "$work/up/b"
    printf 'License text c\n' > "$work/up/c"
    ha=$(hash_of "$work/up/a")
    hb=$(hash_of "$work/up/b")
    hc=$(hash_of "$work/up/c")
    printf '%s %s/a\n%s %s/b\n%s %s/c\n' "$ha" "$base" "$hb" "$base" "$hc" "$base" > "$work/list"

    # plan <text> <line>...: what the stub answers on each try of a text; the last line repeats.
    plan() {
        local text="$1"
        shift
        printf '%s\n' "$@" > "$PLAN/$text"
    }
    good() { echo "code=200 file=$work/up/$1"; }
    # Every text answers 200, and no request has been counted.
    fresh() {
        rm -f "$PLAN"/*.calls
        plan a "$(good a)"
        plan b "$(good b)"
        plan c "$(good c)"
    }
    # The number of tries of each text, as three digits.
    tried() {
        local text count tries=
        for text in a b c; do
            count=0
            if [ -f "$PLAN/$text.calls" ]; then count=$(cat "$PLAN/$text.calls"); fi
            tries="$tries$count"
        done
        echo "$tries"
    }
    # The pauses that the last run announced, one on each line, and their sum.
    delays() {
        printf '%s\n' "$output" | sed -n 's/.*trying again in \([0-9][0-9]*\) seconds.*/\1/p'
    }
    delay_sum() {
        delays | awk '{ sum += $1 } END { print sum + 0 }'
    }
    # The nth pause, which must lie from $2 to $3 seconds.
    delay_in() {
        local value
        value=$(delays | sed -n "${1}p")
        [ -n "$value" ] && [ "$value" -ge "$2" ] && [ "$value" -le "$3" ]
    }
    has() {
        case $output in
            *"$1"*) return 0 ;;
        esac
        return 1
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
    expect() {
        local wanted="$1" what="$2"
        shift 2
        if output=$("$@" 2>&1); then
            result=0
        else
            result=$?
        fi
        if [ "$result" -eq "$wanted" ]; then
            echo "  ok   $what"
        else
            echo "  FAIL $what (exit $result, wanted $wanted)"
            printf '%s\n' "$output" | sed 's/^/       /'
            failed=1
        fi
    }
    # fetch_all with a budget of 15 seconds for pauses.
    short_budget() {
        delay_budget=15
        fetch_all "$@"
    }

    fresh
    rm -rf "$out"
    expect 0 "fetches every text of the list into the folder" fetch_all "$work/list" "$out"
    check "each file is the text, named by its SHA-256, and nothing else is left" \
        '[ "$(cat "$out/$ha" "$out/$hb" "$out/$hc")" = "$(cat "$work/up/a" "$work/up/b" "$work/up/c")" ] &&
            [ "$(ls "$out" | wc -l | tr -d " ")" = 3 ] && [ "$(tried)" = 111 ]'

    fresh
    expect 0 "makes no request when the folder holds every text" fetch_all "$work/list" "$out"
    check "no request was made" '[ ! -e "$PLAN/all.calls" ]'

    fresh
    printf 'changed\n' >> "$out/$ha"
    rm -f "$out/$hb"
    rm -rf "$out/$hc"
    mkdir "$out/$hc"
    printf 'left over\n' > "$out/stray"
    printf 'half a text' > "$out/$ha.part"
    expect 0 "fetches a text that changed, one that is missing and one that is a folder" fetch_all "$work/list" "$out"
    check "each was fetched once, they are the texts again, and the other files are gone" \
        '[ "$(tried)" = 111 ] && [ "$(cat "$out/$ha" "$out/$hb" "$out/$hc")" = "$(cat "$work/up/a" "$work/up/b" "$work/up/c")" ] &&
            [ ! -e "$out/stray" ] && [ ! -e "$out/$ha.part" ]'
    fresh
    printf 'changed\n' >> "$out/$hb"
    expect 0 "fetches only the text that changed" fetch_all "$work/list" "$out"
    check "the others were not fetched" '[ "$(tried)" = 010 ]'

    fresh
    rm -rf "$out"
    plan a "code=429" "code=000 rc=28" "$(good a)"
    expect 0 "tries again after a 429 and after a timeout" fetch_all "$work/list" "$out"
    check "the text came on the third try" '[ "$(tried)" = 311 ] && [ "$(cat "$out/$ha")" = "$(cat "$work/up/a")" ]'
    check "the first pause is 10 to 14 seconds" 'delay_in 1 10 14'
    check "the second pause is 20 to 24 seconds" 'delay_in 2 20 24'

    fresh
    rm -rf "$out"
    plan a "code=429 after=30" "$(good a)"
    expect 0 "waits for the Retry-After of the host" fetch_all "$work/list" "$out"
    check "the pause is 30 to 34 seconds" 'delay_in 1 30 34'
    fresh
    rm -rf "$out"
    plan a "code=503 after=9999" "$(good a)"
    expect 0 "tries again after a 503, and waits at most 120 seconds for a Retry-After" fetch_all "$work/list" "$out"
    check "the pause is 120 to 124 seconds" 'delay_in 1 120 124'
    fresh
    rm -rf "$out"
    plan a "code=429 after=Wed,_21_Oct_2026_07:28:00_GMT" "$(good a)"
    expect 0 "ignores a Retry-After that is a date" fetch_all "$work/list" "$out"
    check "the pause is 10 to 14 seconds" 'delay_in 1 10 14'

    fresh
    rm -rf "$out"
    plan a "code=429"
    expect 1 "gives up on a 429 that does not end, and goes on with the other texts" fetch_all "$work/list" "$out"
    check "it tried 6 times, paused 5 times, and fetched the others" \
        '[ "$(tried)" = 611 ] && [ "$(delays | wc -l | tr -d " ")" = 5 ] && [ -f "$out/$hb" ] && [ -f "$out/$hc" ]'
    check "the pauses add up to 190 to 210 seconds" '[ "$(delay_sum)" -ge 190 ] && [ "$(delay_sum)" -le 210 ]'
    check "the error names the text, and nothing of it is left" \
        'has "$base/a could not be fetched: HTTP 429 on each of 6 tries" && [ ! -e "$out/$ha" ] && [ ! -e "$out/$ha.part" ] &&
            [ ! -e "$out/$ha.part.headers" ]'

    fresh
    rm -rf "$out"
    plan a "code=429"
    plan b "code=429"
    expect 1 "stops pausing when the budget is used up, and gives each text left one try" short_budget "$work/list" "$out"
    check "the first text had 3 tries, the second 1, and the third was fetched" '[ "$(tried)" = 311 ] && [ -f "$out/$hc" ]'

    fresh
    rm -rf "$out"
    plan a "code=404"
    expect 1 "does not try again after a 404" fetch_all "$work/list" "$out"
    check "it tried once and named the status" '[ "$(tried)" = 111 ] && has "$base/a answered HTTP 404"'
    fresh
    rm -rf "$out"
    plan a "code=200 rc=63"
    expect 1 "does not try again after a text over the limit" fetch_all "$work/list" "$out"
    check "it tried once and named the limit" '[ "$(tried)" = 111 ] && has "larger than 4194304 bytes"'
    fresh
    rm -rf "$out"
    plan a "code=000 rc=60"
    expect 1 "does not try again after an error of curl that waiting does not change" fetch_all "$work/list" "$out"
    check "it tried once" '[ "$(tried)" = 111 ]'
    fresh
    rm -rf "$out"
    plan a "code=200 file=$work/up/b"
    expect 1 "fails on a text whose SHA-256 differs, without another try" fetch_all "$work/list" "$out"
    check "it tried once, named both hashes and left no file" \
        '[ "$(tried)" = 111 ] && [ ! -e "$out/$ha" ] && [ ! -e "$out/$ha.part" ] &&
            has "has the SHA-256 $hb, but eng/release/bundle-components.json gives $ha"'

    fresh
    rm -rf "$out"
    printf '%s http://raw.githubusercontent.com/o/r/c/a\n%s https://example.com/o/r/c/b\n%s %s/c\n' "$ha" "$hb" "$hc" "$base" > "$work/bad"
    expect 1 "refuses a URL that is not https on raw.githubusercontent.com, and fetches the others" fetch_all "$work/bad" "$out"
    check "the two were not requested" '[ "$(tried)" = 001 ]'
    fresh
    printf '%s %s/a\n' "${ha%?}" "$base" > "$work/bad"
    expect 1 "refuses a SHA-256 of 63 digits" fetch_all "$work/bad" "$out"
    printf '%s %s/a\n' "$(printf '%s' "$ha" | tr 'a-f' 'A-F')" "$base" > "$work/bad"
    expect 1 "refuses a SHA-256 in capital letters" fetch_all "$work/bad" "$out"
    printf '%s %s/a extra\n' "$ha" "$base" > "$work/bad"
    expect 1 "refuses a line with a third field" fetch_all "$work/bad" "$out"
    check "none of the three was requested" '[ "$(tried)" = 000 ]'
    : > "$work/bad"
    expect 1 "fails on a list without a text" fetch_all "$work/bad" "$out"
    printf '%s %s/a' "$ha" "$base" > "$work/bad"
    rm -rf "$out"
    expect 0 "reads a last line that has no line break" fetch_all "$work/bad" "$out"

    if [ "$failed" -ne 0 ]; then
        echo "$me: the self-test failed." >&2
        return 1
    fi
    echo "$me: the self-test passed."
}

usage="usage: $0 <list> <folder> | --self-test"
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
        [ $# -eq 2 ] || { echo "$usage" >&2; exit 2; }
        [ -f "$1" ] || { echo "$me: $1 is not a file." >&2; exit 2; }
        fetch_all "$1" "$2"
        ;;
esac
