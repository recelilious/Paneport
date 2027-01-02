#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Runs the cases of tests/runtime on the macOS harness (docs/design/runtime-macos-harness.md):
# builds what is missing, prepares a template prefix, then runs each case in a fresh harness
# process, writes a summary, and exits non-zero on any failure.
#
#   eng/mac/run-harness.sh [--mode single|pool|multi] [--address-map small|small-unbounded|phone]
#                          [--template <folder>] [--planted] [--cases-of-mode] [--jobs <n>]
#                          [--no-build] [<case> ...]
#   eng/mac/run-harness.sh --self-test
#
#   --mode single  the default: the wineserver as a thread and the program as a group of threads
#                  in one process, the harness's child, started through the native host's session
#                  API, with a fresh copy of the template prefix for each run (M4.3)
#   --mode pool    single mode with the JIT code pool (M4.4): the harness's child requests the
#                  pool from the native host's simulated broker, the Wine fork serves the
#                  translator's code from it, and nothing else is executable, as on iOS. It
#                  also runs the cases that have pool_mib or pool_check, which the other modes
#                  skip, and prints the pool's counters of each program
#   --mode multi   Wine as upstream runs it, with the wineserver and every Windows process as
#                  processes of their own and a copy of the template prefix for each case, for
#                  comparisons and for the cases of several processes (M8.1); it skips the
#                  session cases
#   --address-map small
#                  pool mode only: the harness's child maps inaccessible memory over every free
#                  range from 512 GiB up before it starts the host, and tells the session that
#                  its addresses end there, which leaves about as many free addresses as the
#                  map of an iOS app (M4.4). The cases must
#                  pass as they do in the process's own map
#   --address-map small-unbounded
#                  the planted map: the small map, with a session that may reserve all of it,
#                  as the Wine fork reserved every free range before M4.4. The session's start must refuse
#                  it, so every case fails, which CI checks
#   --address-map phone
#                  pool mode only: the small map with a session that may take the 24 GiB that the
#                  Wine fork takes by default on the phone, whose map ends at 512 GiB too. It has
#                  the phone's end and budget, not its free addresses, of which it has fewer
#   --template     single and pool mode: run each case from a fresh copy of this template prefix,
#                  such as the one eng/mac/make-template-prefix.sh makes, which CI's builds job
#                  makes once, the runtime job checks and runs the cases from, and the ios job
#                  embeds (S4.4.6).
#                  Without it the runner makes a template of its own with that script, in the
#                  build's runtime folder
#   --planted      run the planted cases of tests/runtime/planted instead: each has one wrong
#                  expectation, so the run fails and names them, which CI checks
#   --cases-of-mode
#                  run the cases whose member modes names the mode of the run, and no others, as
#                  the runtime job does in multi mode (S8.1.7). It takes no names of cases
#   --jobs <n>     run up to n cases at once, from 1 to 9: 1 by default, and 2 in the long runs of the
#                  runtime job, whose runner has 3 cores. A case whose result depends on time, or on
#                  something that the machine has once, runs alone after the others (runs_alone). The
#                  log has the cases in the order in which they ended, each in one piece
#   --no-build     use what is built, and fail when something is missing
#   --self-test    run the judgment of the lookup cache's speed (below) on planted figures, the
#                  choice of the cases of a mode on planted case files, the watch for stacks on a
#                  planted process and the slots of --jobs on planted cases, and exit: nothing is
#                  built or run
#   <case>         the names of the cases to run, such as console; all of them by default
#
# The summary counts the cases that ran, passed, failed and were skipped, and those of which a run
# was started again: in single and pool mode the harness does so, once per case, when the system had
# taken the base of a program without relocations before the host could reserve it, and leaves a
# restart.txt in the case's log folder. A run in which no case ran fails, because it checked
# nothing.
#
# When a run holds both file_lookup_bench and file_lookup_bench_uncached and both passed, the
# script also judges the lookup cache's speed (S6.6.1): the warm_us of the cached run must be at
# least 10 times smaller than the uncached run's, else the run fails with one line that has both
# figures; a missing figure fails it too. The create_us of the two runs is printed on a line of its
# own and judged by no one. A run of every case (no names on the command line) that lacks either
# case fails with one line; a pair in which a case failed or was skipped prints one "not judged"
# line. Before it judges, the script runs the judgment and its glue on planted figures and lines.
#
# The figures of the cases that run speed.exe, compile.exe and poll_waits.exe are printed under their
# lines, and no one judges them: a runner is as fast as its other tenants let it be.
#
# Build output lives under $PANEPORT_BUILD_DIR, by default build/ in the repository, and the
# logs under $PANEPORT_BUILD_DIR/runtime/logs. The fork tools come from eng/mac/bootstrap.sh
# --forks, as for the build scripts. Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)
cd "$repo"

say() {
    printf 'run-harness: %s\n' "$*"
}

fail() {
    printf 'run-harness: %s\n' "$*" >&2
    exit 1
}

mode=single
template_option=
address_map=
planted=false
cases_of_mode=false
build=true
jobs=1
self_test=false
names=()
while [ $# -gt 0 ]; do
    case "$1" in
        --mode)
            [ $# -ge 2 ] || fail "--mode needs a value."
            mode=$2
            shift 2
            ;;
        --address-map)
            [ $# -ge 2 ] || fail "--address-map needs a value."
            address_map=$2
            shift 2
            ;;
        --template)
            [ $# -ge 2 ] || fail "--template needs a value."
            template_option=$2
            shift 2
            ;;
        --jobs)
            [ $# -ge 2 ] || fail "--jobs needs a value."
            jobs=$2
            shift 2
            ;;
        --planted) planted=true; shift ;;
        --cases-of-mode) cases_of_mode=true; shift ;;
        --no-build) build=false; shift ;;
        --self-test)
            [ $# -eq 1 ] && [ "$jobs" = 1 ] && [ "$mode" = single ] && [ -z "$template_option$address_map" ] &&
                [ "$planted" = false ] && [ "$cases_of_mode" = false ] && [ "$build" = true ] &&
                [ ${#names[@]} -eq 0 ] || fail "--self-test takes no other argument."
            self_test=true
            shift
            ;;
        -*) fail "unknown option $1." ;;
        *) names+=("$1"); shift ;;
    esac
done
case "$mode" in
    single | pool | multi) ;;
    *) fail "unknown mode $mode." ;;
esac
case "$jobs" in
    [1-9]) ;;
    *) fail "--jobs takes a number from 1 to 9, not $jobs." ;;
esac
# Single mode and pool mode run the session in the harness's child; pool mode differs only in
# where the child's code memory comes from.
in_process=false
if [ "$mode" = single ] || [ "$mode" = pool ]; then
    in_process=true
fi
if [ -n "$template_option" ] && [ "$in_process" = false ]; then
    fail "--template needs --mode single or --mode pool."
fi
map_options=()
if [ -n "$address_map" ]; then
    case "$address_map" in
        small | small-unbounded | phone) ;;
        *) fail "unknown address map $address_map." ;;
    esac
    [ "$mode" = pool ] || fail "--address-map needs --mode pool."
    map_options=(--address-map "$address_map")
fi
if [ "$cases_of_mode" = true ] && [ ${#names[@]} -gt 0 ]; then
    fail "--cases-of-mode chooses the cases itself and takes no names."
fi

# Prints the value of a counter from a text of names and values in turn, or a dash.
counter() {
    printf '%s\n' "$1" | tr ' ' '\n' | awk -v name="$2" '
        found { print; printed = 1; exit }
        $0 == name { found = 1 }
        END { if (!printed) print "-" }'
}

build_dir=${PANEPORT_BUILD_DIR:-$repo/build}
case $build_dir in
    /*) ;;
    *) fail "PANEPORT_BUILD_DIR must be an absolute path, not $build_dir." ;;
esac
wine_install="$build_dir/wine/install"
fex_install="$build_dir/fex/install"
dxmt_install="$build_dir/dxmt/install"
programs="$build_dir/win32/x86_64"
programs_x86="$build_dir/win32/i686"
dockhost_programs="$build_dir/dockhost/x86_64"
gamecheck_programs="$build_dir/gamecheck/x86_64"
harness="$build_dir/native/macos-harness/runtime/paneport_harness"
runtime="$build_dir/runtime"
logs="$runtime/logs"
# What each case leaves for the script's own shell (start_case), in files that carry the case's name.
slots="$runtime/slots"

# Ends the wineserver of the current case's prefix, with every Wine process that uses it.
end_case_server() {
    WINEPREFIX="$prefix" "$server" -k > /dev/null 2>&1 || true
}

# Ends the harness child of the current case in single mode, by its command line, which names
# the case's file.
end_case_child() {
    pkill -KILL -f -- "--run-single $case_file " > /dev/null 2>&1 || true
}

# Ends all that is left of the current case: its harness first, so that it starts no further run, and
# then the harness's child, or in multi mode the case's wineserver.
end_case() {
    pkill -KILL -f -- "--case $case_file " > /dev/null 2>&1 || true
    if [ "$in_process" = true ]; then
        end_case_child
    else
        end_case_server
    fi
}

# The seconds that the process $1 has run, or 0 when it is gone.
age_of() {
    ps -o etime= -p "$1" 2> /dev/null | awk '
        { days = 0; text = $1
          if (index(text, "-")) { split(text, parts, "-"); days = parts[1]; text = parts[2] }
          count = split(text, parts, ":"); seconds = 0
          for (i = 1; i <= count; i++) seconds = seconds * 60 + parts[i]
          print days * 86400 + seconds; found = 1 }
        END { if (!found) print 0 }' || true
}

# The age, in seconds, at which the stacks of a child of the case file $1 are due: a tenth of the
# case's time before the end, and at least 15 s, which the tool needs. It is 0 or less when the time
# is too short for that, or missing.
stacks_due() {
    local limit margin
    limit=$(sed -n 's/.*"timeout_seconds" *: *\([0-9][0-9]*\).*/\1/p' "$1" | head -n 1)
    margin=$((${limit:-0} / 10))
    [ "$margin" -ge 15 ] || margin=15
    printf '%s\n' $((${limit:-0} - margin))
}

# Writes where the threads of the process $1 stand into the file $2: on a runner as root, whose sudo asks
# for no password there, so that no rule on who may look into a process stands in the way.
take_stacks() {
    if [ -n "${GITHUB_ACTIONS:-}" ] && sudo -n /usr/bin/sample "$1" 1 -file "$2"; then
        return 0
    fi
    /usr/bin/sample "$1" 1 -file "$2"
}

# Takes the stacks of the current case's child shortly before its time runs out, once for each run of
# the case: the harness ends such a child with SIGKILL, and nothing else says where its threads stood.
# $1 is the case's file, $2 the age at which the stacks are due, and $3 the folder for them. It sleeps
# until a child can be that old, so a case that ends in time pays nothing for it.
watch_case_child() {
    local pause=$2
    local taken=0
    local last=
    local step=
    local pid age
    trap 'kill "$step" 2> /dev/null; exit 0' TERM
    # The shell of the script, which a signal may end without end_case_watch.
    while kill -0 "$$" 2> /dev/null; do
        sleep "$pause" &
        step=$!
        wait "$step" || true
        pause=2
        pid=$(pgrep -f -- "--run-single $1 " | head -n 1) || true
        if [ -z "$pid" ] || [ "$pid" = "$last" ]; then
            continue
        fi
        age=$(age_of "$pid")
        if [ "$age" -lt "$2" ]; then
            pause=$(($2 - age))
            continue
        fi
        last=$pid
        taken=$((taken + 1))
        take_stacks "$pid" "$3/stacks-$taken.txt" &
        step=$!
        wait "$step" || true
    done
}

# Starts the watch of the case file $1 with the due age $2 and the folder $3, unless the case's time
# is too short for it, and ends it.
case_watch=
begin_case_watch() {
    case_watch=
    if [ "$2" -gt 0 ]; then
        watch_case_child "$1" "$2" "$3" > /dev/null 2>&1 < /dev/null &
        case_watch=$!
    fi
}
end_case_watch() {
    if [ -n "$case_watch" ]; then
        kill "$case_watch" 2> /dev/null || true
        wait "$case_watch" 2> /dev/null || true
        case_watch=
    fi
}

# Prints the stacks that the watch took of a failed case, which the logs hold whole; under GitHub
# Actions in a group of its own.
show_case_stacks() {
    local file
    for file in "$logs/$1"/stacks-*.txt; do
        [ -s "$file" ] || continue
        if [ -n "${GITHUB_ACTIONS:-}" ]; then
            printf '::group::Where the threads of %s stood shortly before its time ran out\n' "$1"
        fi
        printf -- '--- the first 600 lines of the stacks in %s/%s\n' "$1" "${file##*/}"
        awk '/^Call graph:/ { on = 1 } /^Total number in stack/ { exit } on && ++lines <= 600' "$file"
        if [ -n "${GITHUB_ACTIONS:-}" ]; then
            printf '::endgroup::\n'
        fi
    done
}

# Prints the end of a failed case's error output and output, those of its last run, so that the
# failure can be read in the job's log without its artifact; under GitHub Actions in a group of
# its own, which the log shows folded. The planted cases fail on purpose, so their logs stay out.
show_case_logs() {
    local folder="$logs/$1"
    local file
    local lines
    if [ -n "${GITHUB_ACTIONS:-}" ]; then
        printf '::group::The end of the logs of %s\n' "$1"
    fi
    for file in stderr.txt stdout.txt; do
        lines=100
        if [ "$file" = stdout.txt ]; then
            lines=40
        fi
        if [ -s "$folder/$file" ]; then
            printf -- '--- the last %s lines of %s/%s\n' "$lines" "$1" "$file"
            tail -n "$lines" "$folder/$file"
        fi
    done
    if [ -n "${GITHUB_ACTIONS:-}" ]; then
        printf '::endgroup::\n'
    fi
}

# The file of an image that the harness child's list of images names: a system image by its
# path, the harness itself, or a library of the Wine runtime by its file name.
image_file() {
    case $1 in
        /*) printf '%s\n' "$1" ;;
        paneport_harness) printf '%s\n' "$harness" ;;
        *) find "$wine_install/lib/wine" -name "$1" -type f 2> /dev/null | head -n 1 ;;
    esac
}

# Prints the symbol at an address of the harness child, from the case's list of images
# (tests/runtime/harness/single_child.c, write_images): the image whose __TEXT segment holds the
# address, and atos's answer for it, or the offset alone when atos has none.
symbol_at() {
    local images=$1
    local address=$2
    local start end name file symbol offset
    if [ ! -s "$images" ]; then
        printf 'no list of images\n'
        return
    fi
    while read -r start end name; do
        if [ $((start)) -le $((address)) ] && [ $((address)) -lt $((end)) ]; then
            offset=$(printf '0x%x' $((address - start)))
            file=$(image_file "$name")
            symbol=
            if [ -n "$file" ]; then
                symbol=$(atos -arch arm64 -o "$file" -l "$start" "$address" 2> /dev/null || true)
            fi
            printf '%s + %s%s\n' "$name" "$offset" "${symbol:+, $symbol}"
            return
        fi
    done < "$images"
    printf 'in no image of the list, so in a PE image, the JIT code pool or other memory\n'
}

# Prints each crash record that a failed case's runs left, as the harness summarised it, and the
# symbols at its program counter, its link register and its first fault's program counter, so
# that the crash can be read in the job's log without its artifact.
show_crash_records() {
    local folder="$logs/$1"
    local summary label address
    for summary in "$folder"/crash-record-run*.txt; do
        [ -f "$summary" ] || continue
        printf -- '--- %s/%s\n' "$1" "${summary##*/}"
        cat "$summary"
        while read -r label address; do
            if [ $((address)) -ne 0 ]; then
                printf '%s 0x%x: %s\n' "$label" $((address)) "$(symbol_at "$folder/images.txt" "$address")"
            fi
        done < <(sed -n -e 's/^program counter: \(0x[0-9a-f]*\)$/pc \1/p' \
            -e 's/^link register: \(0x[0-9a-f]*\)$/lr \1/p' \
            -e 's/^first fault program counter: \(0x[0-9a-f]*\)$/first-pc \1/p' "$summary")
    done
}

# Prints the reports that macOS wrote of harness children since the case $1 began. A signal may also end
# a child of the case beside it, so a report that names another case's harness as the parent stays out.
crash_reports() {
    local own others report parent
    own=$(cat "$slots/$1.pid" 2> /dev/null) || own=
    others=" $(cat "$slots"/*.pid 2> /dev/null | tr '\n' ' ')" || true
    find "$HOME/Library/Logs/DiagnosticReports" -name "${harness##*/}-*.ips" \
        -newer "$slots/$1.started" 2> /dev/null | sort | while IFS= read -r report; do
        parent=$(tail -n +2 "$report" 2> /dev/null | jq -r '.parentPid // empty' 2> /dev/null) || parent=
        if [ -n "$parent" ] && [ "$parent" != "$own" ]; then
            case $others in
                *" $parent "*) continue ;;
            esac
        fi
        printf '%s\n' "$report"
    done || true
}

# Keeps the system's crash reports of a failed case whose child a signal ended, and prints the thread
# that ended the last one. The host's handler writes the crash record, so a child that the system
# ends without running it leaves none: a fault on a thread whose signal stack is gone, for one. The
# report comes some seconds after the end. $1 is the case and $2 its line.
keep_crash_reports() {
    local folder="$logs/$1"
    local waited=0
    local report last=
    case $2 in
        *" ended by signal "*) ;;
        *) return 0 ;;
    esac
    while [ -z "$(crash_reports "$1")" ]; do
        if [ "$waited" -ge 20 ]; then
            printf 'the system wrote no crash report of %s within %s s\n' "$1" "$waited"
            return 0
        fi
        sleep 1
        waited=$((waited + 1))
    done
    while IFS= read -r report; do
        cp "$report" "$folder/" || true
        last=$report
    done < <(crash_reports "$1")
    printf -- '--- %s/%s\n' "$1" "${last##*/}"
    # A report is two JSON objects, the first of them on a line of its own.
    tail -n +2 "$last" | jq -r '
        .usedImages as $images
        | (.exception | "exception: \(.type) \(.signal) \(.codes) \(.subtype // "")"),
          (.termination // {} | "termination: \(.namespace) \(.code) \(.indicator // "")"),
          (.threads[] | select(.triggered)
            | "thread: \(.name // .queue // "no name")",
              (.frames[]
                | "    \($images[.imageIndex].name // "?") + \(.imageOffset)"
                  + if .symbol then " \(.symbol) + \(.symbolLocation // 0)" else "" end))
        ' || printf 'the report could not be read\n'
}

# Runs a command and ends it after the given number of seconds; returns 124 then.
with_timeout() {
    local seconds=$1
    shift
    "$@" &
    local child=$!
    local waited=0
    while kill -0 "$child" 2>/dev/null; do
        if [ "$waited" -ge "$seconds" ]; then
            kill -KILL "$child" 2>/dev/null || true
            wait "$child" 2>/dev/null || true
            return 124
        fi
        sleep 1
        waited=$((waited + 1))
    done
    wait "$child"
}

# --- The speed of the lookup cache (S6.6.1) ---------------------------------------------------

# The plan's gate: the cache's warm_us must be at least this many times smaller than the run
# without it.
lookup_speed_factor=10

# Prints the number after name (create_us or warm_us) on the timing line that file_lookup.exe
# prints, from the log file $1, or nothing when the file or the figure is not there. Carriage
# returns are dropped, so a log with Windows line ends reads the same.
lookup_figure() {
    local name=$2
    [ -f "$1" ] || return 0
    # The last sed reads to the end, so that no earlier one is stopped by a closed pipe (pipefail).
    tr -d '\r' < "$1" |
        sed -n "s/^file_lookup: timing .* $name=\\([0-9][0-9]*\\)\\( .*\\)\\{0,1\\}\$/\\1/p" | sed -n 1p
}

# A figure for a line of text: "N us", or "missing" when it is empty.
figure_text() {
    if [ -n "$1" ]; then
        printf '%s us' "$1"
    else
        printf 'missing'
    fi
}

# Judges the two runs of file_lookup_bench from their standard output logs, the cached run $1
# and the uncached run $2. Prints the verdict on warm_us, which starts with PASS or FAIL (and, for
# a fail that is under 3 times, a line that names the switch), and create_us of both runs. Returns
# 0 for a pass and 1 for a fail. Only the first line decides. The creates are a printed note on
# purpose: the figure is the time of 4,000 creates on a shared runner, which varies by more than
# the cache's cost of one fstatat and one lock for each create, so a limit would fail runs for the
# runner's noise. The first figures of the job show whether a limit has ground.
judge_lookup_speed() {
    local cached_warm uncached_warm cached_create uncached_create
    cached_warm=$(lookup_figure "$1" warm_us)
    uncached_warm=$(lookup_figure "$2" warm_us)
    cached_create=$(lookup_figure "$1" create_us)
    uncached_create=$(lookup_figure "$2" create_us)
    # A figure of more than 15 digits would overflow the arithmetic below; no run has one.
    [ "${#cached_warm}" -le 15 ] || cached_warm=
    [ "${#uncached_warm}" -le 15 ] || uncached_warm=
    [ "${#cached_create}" -le 15 ] || cached_create=
    [ "${#uncached_create}" -le 15 ] || uncached_create=
    # Decimal, whatever the digits: 010 is 10 here, not 8.
    [ -z "$cached_warm" ] || cached_warm=$((10#$cached_warm))
    [ -z "$uncached_warm" ] || uncached_warm=$((10#$uncached_warm))
    [ -z "$cached_create" ] || cached_create=$((10#$cached_create))
    [ -z "$uncached_create" ] || uncached_create=$((10#$uncached_create))
    local verdict=0
    if [ -z "$cached_warm" ] || [ -z "$uncached_warm" ]; then
        printf 'FAIL lookup_cache_speed: warm_us of the cached run %s, of the uncached run %s; a figure is missing\n' \
            "$(figure_text "$cached_warm")" \
            "$(figure_text "$uncached_warm")"
        verdict=1
    elif [ "$uncached_warm" -eq 0 ]; then
        printf 'FAIL lookup_cache_speed: warm_us of the cached run %s us, of the uncached run 0 us; the uncached run measured nothing\n' \
            "$cached_warm"
        verdict=1
    else
        local times
        if [ "$cached_warm" -eq 0 ]; then
            times="the cached run took under 1 us"
        else
            local tenths=$((uncached_warm * 10 / cached_warm))
            times="$((tenths / 10)).$((tenths % 10)) times"
        fi
        if [ "$uncached_warm" -ge $((cached_warm * lookup_speed_factor)) ]; then
            printf 'PASS lookup_cache_speed: warm_us of the cached run %s us, of the uncached run %s us, %s; at least %s times are needed\n' \
                "$cached_warm" "$uncached_warm" "$times" "$lookup_speed_factor"
        else
            printf 'FAIL lookup_cache_speed: warm_us of the cached run %s us, of the uncached run %s us, %s; at least %s times are needed\n' \
                "$cached_warm" "$uncached_warm" "$times" "$lookup_speed_factor"
            # An uncached run that is hardly slower than the cached one more likely ran with the
            # cache on than has a cache that does not work: its case passes either way, because
            # both name one expected output. Say so, so that the log points at the switch first.
            if [ "$uncached_warm" -lt $((cached_warm * 3)) ]; then
                printf 'the uncached run is less than 3 times slower, so PANEPORT_LOOKUP_CACHE=0 may not have reached the host (the case environment in single and pool mode, the child process in multi mode)\n'
            fi
            verdict=1
        fi
    fi
    local note=
    if [ -n "$cached_create" ] && [ -n "$uncached_create" ] && [ "$((cached_create * 2))" -gt "$((uncached_create * 3))" ]; then
        note="; the creates are more than half as slow again with the cache, as a busy runner can make either run"
    fi
    printf 'create_us of the cached run %s, of the uncached run %s%s\n' \
        "$(figure_text "$cached_create")" \
        "$(figure_text "$uncached_create")" "$note"
    return "$verdict"
}

# The kind of a result line of the harness, from its first word: pass, skip, none for an empty line,
# and fail for anything else, as the loop of the cases counts a line that is not PASS or SKIP.
result_kind() {
    case "$1" in
        "PASS "*) echo pass ;;
        "FAIL "*) echo fail ;;
        "SKIP "*) echo skip ;;
        "") echo none ;;
        *) echo fail ;;
    esac
}

# The glue that decides whether the speed is judged, so that a hole in it cannot pass in silence.
# $1 is full for a run of every case, with no names on the command line, and part otherwise; $2
# and $3 are the result lines of file_lookup_bench and file_lookup_bench_uncached ("" when the
# case did not run), $4 and $5 their standard output logs. It prints each line that it has and
# returns 1 only for a verdict that fails: the speed judged and short, or a full run that lacks a
# case. A case that failed (any result line but PASS and SKIP) has failed the run
# already, the loop counted it once, so the pair is then not judged and the function returns 0.
judge_lookup_cases() {
    local scope=$1 cached_kind uncached_kind
    cached_kind=$(result_kind "$2")
    uncached_kind=$(result_kind "$3")
    if [ "$scope" = full ] && { [ "$cached_kind" = none ] || [ "$uncached_kind" = none ]; }; then
        printf 'FAIL lookup_cache_speed: a run of every case lacks %s\n' \
            "$([ "$cached_kind" = none ] && echo file_lookup_bench)$([ "$cached_kind" = none ] && [ "$uncached_kind" = none ] && echo ' and ')$([ "$uncached_kind" = none ] && echo file_lookup_bench_uncached)"
        return 1
    fi
    if [ "$cached_kind" = none ] && [ "$uncached_kind" = none ]; then
        return 0
    fi
    if [ "$cached_kind" = none ] || [ "$uncached_kind" = none ]; then
        printf 'lookup_cache_speed: not judged, only one of the two benchmark cases was run\n'
        return 0
    fi
    if [ "$cached_kind" = fail ] || [ "$uncached_kind" = fail ]; then
        printf 'lookup_cache_speed: not judged, a benchmark case did not pass\n'
        return 0
    fi
    if [ "$cached_kind" = skip ] || [ "$uncached_kind" = skip ]; then
        printf 'lookup_cache_speed: not judged, a benchmark case was skipped\n'
        return 0
    fi
    judge_lookup_speed "$4" "$5"
}

# Runs judge_lookup_speed on planted logs and fails unless each gives the verdict that it must:
# the exact factor passes, one us short fails and names both figures, a missing figure, a
# missing log, another program's timing line and an uncached run that measured nothing fail, a
# cached run under a microsecond passes, Windows line ends read the same, and the creates are
# printed with both figures and judged by no one.
lookup_speed_self_test() {
    local folder out rc status=0
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-lookup-speed.XXXXXX") || fail "no folder for the self-test."
    # Writes the log $1 with a timing line of the given create_us ($2) and warm_us ($3).
    planted_log() {
        printf 'file_lookup: made 4000 files in one folder\nfile_lookup: timing files=4000 lookups=4000 create_us=%s cold_us=7 warm_us=%s exact_us=9\nfile_lookup: result: pass\n' \
            "$2" "$3" > "$1"
    }
    # Writes the log $2 as the log $1 with a carriage return before each line end, and fails the
    # self-test when the result has none, so that the test of Windows line ends cannot be empty.
    add_carriage_returns() {
        local text
        while IFS= read -r text || [ -n "$text" ]; do
            printf '%s\r\n' "$text"
        done < "$1" > "$2"
        if [ "$(tr -cd '\r' < "$2" | wc -c | tr -d ' ')" -eq 0 ]; then
            echo "self-test: the planted log with Windows line ends has no carriage return." >&2
            status=1
        fi
    }
    # Expects the verdict $1 (pass or fail) on the first line of the text $2, and each further
    # argument somewhere in it.
    expect_verdict() {
        local want=$1 text=$2 first part
        shift 2
        # Without a pipe into head: that one ends after the line, and under pipefail the writer of
        # the lines after it then fails now and then.
        first=${text%%$'\n'*}
        case "$first" in
            "$(printf '%s' "$want" | tr 'a-z' 'A-Z') lookup_cache_speed: "*) ;;
            *) printf 'self-test: expected %s, got: %s\n' "$want" "$first" >&2; status=1 ;;
        esac
        for part in "$@"; do
            case "$text" in
                *"$part"*) ;;
                *) printf 'self-test: the output lacks "%s": %s\n' "$part" "$text" >&2; status=1 ;;
            esac
        done
    }
    local cached="$folder/cached.txt" uncached="$folder/uncached.txt"

    planted_log "$cached" 500 100
    planted_log "$uncached" 600 1000
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict pass "$out" "cached run 100 us" "uncached run 1000 us" "10.0 times" "create_us of the cached run 500 us, of the uncached run 600 us"
    [ "$rc" -eq 0 ] || { echo "self-test: the exact factor returned $rc." >&2; status=1; }
    if [ "$(printf '%s\n' "$out" | grep -c '^create_us')" -ne 1 ]; then
        echo "self-test: the creates are not on one line." >&2
        status=1
    fi

    planted_log "$uncached" 600 999
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "cached run 100 us" "uncached run 999 us" "9.9 times"
    [ "$rc" -eq 1 ] || { echo "self-test: one us short returned $rc." >&2; status=1; }

    # A run hardly slower than the cached one names the switch, and one at 9.9 times does not.
    planted_log "$uncached" 600 150
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "1.5 times" "PANEPORT_LOOKUP_CACHE=0 may not have reached the host"
    [ "$rc" -eq 1 ] || { echo "self-test: a run at 1.5 times returned $rc." >&2; status=1; }
    planted_log "$uncached" 600 999
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    case "$out" in
        *"may not have reached"*) echo "self-test: a run at 9.9 times named the switch." >&2; status=1 ;;
    esac

    # No timing line in the cached log, and no log at all for the uncached one.
    printf 'file_lookup: result: pass\n' > "$cached"
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "cached run missing" "uncached run 999 us"
    [ "$rc" -eq 1 ] || { echo "self-test: a missing figure returned $rc." >&2; status=1; }
    planted_log "$cached" 500 100
    out=$(judge_lookup_speed "$cached" "$folder/none.txt") && rc=0 || rc=$?
    expect_verdict fail "$out" "cached run 100 us" "uncached run missing"
    [ "$rc" -eq 1 ] || { echo "self-test: a missing log returned $rc." >&2; status=1; }

    # Another program's line of the same shape is no timing line of file_lookup.
    printf 'other: timing create_us=1 warm_us=1\n' > "$cached"
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "cached run missing"

    # An unreadable figure is a missing one.
    printf 'file_lookup: timing files=1 lookups=1 create_us=1 cold_us=1 warm_us=x exact_us=1\n' > "$cached"
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "cached run missing"

    # A cached run under a microsecond passes against a run that measured something, and two runs
    # that measured nothing do not pass.
    planted_log "$cached" 500 0
    planted_log "$uncached" 600 5
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict pass "$out" "cached run 0 us" "under 1 us"
    planted_log "$uncached" 600 0
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "measured nothing"

    # Windows line ends, as a log may have them.
    planted_log "$cached" 500 100
    planted_log "$uncached" 600 2500
    # printf, not sed: BSD sed reads \r in a replacement as the letter r
    add_carriage_returns "$cached" "$cached.crlf"
    add_carriage_returns "$uncached" "$uncached.crlf"
    out=$(judge_lookup_speed "$cached.crlf" "$uncached.crlf") && rc=0 || rc=$?
    expect_verdict pass "$out" "cached run 100 us" "uncached run 2500 us" "25.0 times"

    # The creates are judged by no one: a cached run twice as slow at creating still passes, and
    # the line says so.
    planted_log "$cached" 1400 100
    planted_log "$uncached" 600 2500
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict pass "$out" "create_us of the cached run 1400 us, of the uncached run 600 us" "as a busy runner can make either run"
    [ "$rc" -eq 0 ] || { echo "self-test: slower creates returned $rc." >&2; status=1; }
    # Missing creates are a note as well.
    printf 'file_lookup: timing files=1 lookups=1 cold_us=1 warm_us=100 exact_us=1\n' > "$cached"
    out=$(judge_lookup_speed "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict pass "$out" "create_us of the cached run missing, of the uncached run 600 us"

    # The glue that decides whether to judge, on planted result lines. A case that failed has
    # failed the run already, so the pair is then not judged and counts nothing a second time.
    planted_log "$cached" 500 100
    planted_log "$uncached" 600 1000
    out=$(judge_lookup_cases part "PASS a" "PASS b" "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict pass "$out" "10.0 times"
    [ "$rc" -eq 0 ] || { echo "self-test: two passes judged to $rc." >&2; status=1; }
    planted_log "$uncached" 600 999
    out=$(judge_lookup_cases full "PASS a" "PASS b" "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "9.9 times"
    [ "$rc" -eq 1 ] || { echo "self-test: two passes that are too close returned $rc." >&2; status=1; }
    local pair
    for pair in "PASS a|FAIL b" "FAIL a|PASS b" "FAIL a|FAIL b" "PASSED a|PASS b" "PASS a|ok"; do
        out=$(judge_lookup_cases part "${pair%%|*}" "${pair##*|}" "$cached" "$uncached") && rc=0 || rc=$?
        case "$out" in
            "lookup_cache_speed: not judged, a benchmark case did not pass") ;;
            *) echo "self-test: the pair '$pair' gave: $out" >&2; status=1 ;;
        esac
        [ "$rc" -eq 0 ] || { echo "self-test: the pair '$pair' counted a failure again ($rc)." >&2; status=1; }
    done
    for pair in "SKIP a|SKIP b" "SKIP a|PASS b" "PASS a|SKIP b"; do
        out=$(judge_lookup_cases full "${pair%%|*}" "${pair##*|}" "$cached" "$uncached") && rc=0 || rc=$?
        case "$out" in
            "lookup_cache_speed: not judged, a benchmark case was skipped") ;;
            *) echo "self-test: the pair '$pair' gave: $out" >&2; status=1 ;;
        esac
        [ "$rc" -eq 0 ] || { echo "self-test: the pair '$pair' returned $rc." >&2; status=1; }
    done
    out=$(judge_lookup_cases part "PASS a" "" "$cached" "$uncached") && rc=0 || rc=$?
    case "$out" in
        "lookup_cache_speed: not judged, only one of the two benchmark cases was run") ;;
        *) echo "self-test: one case of two gave: $out" >&2; status=1 ;;
    esac
    [ "$rc" -eq 0 ] || { echo "self-test: one case of two returned $rc." >&2; status=1; }
    out=$(judge_lookup_cases part "" "" "$cached" "$uncached") && rc=0 || rc=$?
    if [ -n "$out" ] || [ "$rc" -ne 0 ]; then
        echo "self-test: a run of other cases printed or failed: $out ($rc)." >&2
        status=1
    fi
    out=$(judge_lookup_cases full "" "" "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "lacks file_lookup_bench and file_lookup_bench_uncached"
    [ "$rc" -eq 1 ] || { echo "self-test: a full run without both cases returned $rc." >&2; status=1; }
    out=$(judge_lookup_cases full "PASS a" "" "$cached" "$uncached") && rc=0 || rc=$?
    expect_verdict fail "$out" "lacks file_lookup_bench_uncached"
    case "$out" in
        *"lacks file_lookup_bench and"*) echo "self-test: it named the case that ran: $out" >&2; status=1 ;;
    esac

    rm -rf "$folder"
    if [ "$status" -ne 0 ]; then
        fail "the self-test of the judgment of the lookup cache's speed failed."
    fi
    say "the judgment of the lookup cache's speed passed its self-test on planted figures"
}

# --- The cases of a mode, and a run's verdict (S8.1.7) ----------------------------------------

# Whether the member modes of the case file $1 names the mode $2. The harness reads the file with
# its own strict reader (tests/runtime/harness/case_file.c) and has the last word on where a case
# runs; here the member only chooses the cases of a run. White space goes first, so that every
# spelling of the array reads the same. No string of the file can be taken for the member, because
# the quotes inside a JSON string are escaped.
case_names_mode() {
    local text modes
    text=$(tr -d ' \t\r\n' < "$1")
    case $text in
        *'"modes":['*) ;;
        *) return 1 ;;
    esac
    modes=${text#*'"modes":['}
    case ",${modes%%]*}," in
        *",\"$2\","*) return 0 ;;
        *) return 1 ;;
    esac
}

# The verdict of a run of $1 cases that ran, $2 of which failed: it fails when one failed, and
# when none ran, because a run that skipped every case checked nothing.
judge_run() {
    if [ "$1" -eq 0 ]; then
        printf 'FAIL no_case_ran: no case ran in this run, so it checked nothing\n'
        return 1
    fi
    [ "$2" -eq 0 ]
}

# Prints how many cases have a restart.txt that is not empty in their folder below the logs $1: the
# harness writes it when it starts a run of the case again.
count_started_again() {
    local file count=0
    # A pattern that matches no file stays as it is, and -s is false for it.
    for file in "$1"/*/restart.txt; do
        if [ -s "$file" ]; then
            count=$((count + 1))
        fi
    done
    printf '%s\n' "$count"
}

# Runs case_names_mode on planted case files and judge_run on planted counts, and fails unless each
# gives the answer that it must.
case_choice_self_test() {
    local folder out status=0
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-case-choice.XXXXXX") || fail "no folder for the self-test."
    # Expects the modes $2, a list of names with spaces between them, from the case file $1.
    expect_modes() {
        local name found=
        for name in single pool multi; do
            if case_names_mode "$folder/$1.json" "$name"; then
                found="$found $name"
            fi
        done
        if [ "${found# }" != "$2" ]; then
            printf 'self-test: the case file %s names the modes "%s", not "%s"\n' "$1" "${found# }" "$2" >&2
            status=1
        fi
    }
    # Expects the exit status $3 of a run of $1 cases with $2 failures, and the text $4 in its output.
    expect_run() {
        local got=0
        out=$(judge_run "$1" "$2") || got=$?
        case "$got:$out" in
            "$3:"*"$4"*) ;;
            *)
                printf 'self-test: a run of %s cases with %s failed gave %s: %s\n' "$1" "$2" "$got" "$out" >&2
                status=1
                ;;
        esac
    }
    printf '{"program": "a.exe", "modes": ["multi"], "timeout_seconds": 9}\n' > "$folder/multi.json"
    printf '{\n  "modes" :\r\n\t[ "single" ,\n    "multi" ],\n  "program": "a.exe"\n}\n' > "$folder/spaced.json"
    printf '{"program": "a.exe", "modes": ["single", "pool"], "arguments": ["multi"]}\n' > "$folder/in-process.json"
    printf '{"program": "a.exe", "timeout_seconds": 9}\n' > "$folder/without.json"
    # The member's text inside a string, whose quotes JSON escapes, and in a member's name.
    printf '%s\n' '{"program": "a.exe", "arguments": ["\"modes\": [\"multi\"]"], "old_modes": ["multi"]}' \
        > "$folder/quoted.json"
    expect_modes multi multi
    expect_modes spaced "single multi"
    expect_modes in-process "single pool"
    expect_modes without ""
    expect_modes quoted ""
    expect_run 3 0 0 ""
    expect_run 3 1 1 ""
    expect_run 0 0 1 "no case ran"
    # Two cases with the file, one without it and one whose file is empty, after a folder with none.
    mkdir -p "$folder/logs/again" "$folder/logs/too" "$folder/logs/once" "$folder/logs/empty"
    [ "$(count_started_again "$folder/logs")" = 0 ] || status=1
    printf 'restart: a line\n' > "$folder/logs/again/restart.txt"
    : > "$folder/logs/empty/restart.txt"
    [ "$(count_started_again "$folder/logs")" = 1 ] || status=1
    printf 'restart: another line\n' > "$folder/logs/too/restart.txt"
    [ "$(count_started_again "$folder/logs")" = 2 ] || status=1
    rm -rf "$folder"
    if [ "$status" -ne 0 ]; then
        fail "the self-test of the choice of a mode's cases failed."
    fi
    say "the choice of a mode's cases passed its self-test on planted case files"
}

# Runs the watch for stacks on a planted process, and fails unless it takes the stacks of that
# process, once and not before they are due, and ends when it is told to.
stacks_self_test() {
    local folder status=0
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-case-stacks.XXXXXX") || fail "no folder for the self-test."
    expect_due() {
        printf '{"program": "a.exe", "timeout_seconds": %s, "exit_code": 0}\n' "$1" > "$folder/due.json"
        if [ "$(stacks_due "$folder/due.json")" != "$2" ]; then
            printf 'self-test: the stacks of a case of %s s are due at %s s, not at %s s\n' "$1" \
                "$(stacks_due "$folder/due.json")" "$2" >&2
            status=1
        fi
    }
    expect_due 900 810
    expect_due 120 105
    expect_due 10 -5
    printf '{"program": "a.exe"}\n' > "$folder/planted.json"
    if [ "$(stacks_due "$folder/planted.json")" -gt 0 ]; then
        echo "self-test: the stacks of a case without a time are due." >&2
        status=1
    fi
    # The function of this shell stands in for the system's tool, which other systems lack.
    (
        take_stacks() {
            printf '%s at %s\n' "$1" "$(age_of "$1")" >> "$2"
        }
        bash -c 'while :; do sleep 1; done' planted --run-single "$folder/planted.json" --next \
            > /dev/null 2>&1 &
        planted_child=$!
        begin_case_watch "$folder/planted.json" 3 "$folder"
        watch=$case_watch
        waited=0
        while [ ! -s "$folder/stacks-1.txt" ] && [ "$waited" -lt 20 ]; do
            sleep 1
            waited=$((waited + 1))
        done
        # Long enough for a second look of the watch.
        sleep 3
        end_case_watch
        result=0
        if kill -0 "$watch" 2> /dev/null; then
            echo "self-test: the watch goes on after its end." >&2
            result=1
        fi
        kill "$planted_child" 2> /dev/null || true
        wait "$planted_child" 2> /dev/null || true
        read -r pid at age < "$folder/stacks-1.txt" || true
        if [ "${pid:-}" != "$planted_child" ] || [ "${age:-0}" -lt 3 ]; then
            printf 'self-test: the stacks were of the process "%s" %s "%s" s, not of %s at 3 s or later\n' \
                "${pid:-}" "${at:-at}" "${age:-}" "$planted_child" >&2
            result=1
        fi
        if [ "$(cat "$folder"/stacks-*.txt | wc -l)" -ne 1 ]; then
            echo "self-test: the watch took the stacks of one process more than once." >&2
            result=1
        fi
        exit "$result"
    ) || status=1
    rm -rf "$folder"
    if [ "$status" -ne 0 ]; then
        fail "the self-test of the watch for stacks failed."
    fi
    say "the watch for stacks passed its self-test on a planted process"
}

# --- Cases at once (--jobs) --------------------------------------------------------------------

# Whether the case $1 runs with no other beside it. A case that fails only beside others belongs here
# too: no time limit grows for it.
runs_alone() {
    case $1 in
        # The threads of a child must end within the 2 s that the fork gives them.
        kill_d3d_device | self_exit_stragglers) return 0 ;;
        # They use 4 s of the 5 s that the end of a Dock host's session may take.
        dockhost_end_at_limit | dockhost_end_in_*_blocks) return 0 ;;
        # Nobody judges the figures of speed.exe, compile.exe, poll_waits.exe and constant_rows.exe,
        # but beside another case they say nothing.
        speed | speed_* | poll_waits_* | compile | compile_* | x86_compile | x86_compile_* | \
            constant_rows) return 0 ;;
        # They judge the clocks of Windows with about 17 ms to spare, the time that the wineserver's
        # thread has to store them.
        console | console_* | session_bundle_layout | shared_data) return 0 ;;
        threads | threads_multiblock_off | threads_block_cache | threads_repeated | x86_threads) return 0 ;;
        thread_waits | x86_thread_waits | timer_uses) return 0 ;;
        # Its eleven threads keep every core busy for 15 s. Beside it the events of DirectInput came late,
        # once by more than the 2 s that direct_input.exe gives them.
        x86_lock_wake) return 0 ;;
    esac
    # Sound that must not run dry; a disk image, which one service of the system mounts, and which a
    # busy runner has refused; and a layer on the one GPU, whose frames some of these cases count.
    grep -qE '"(audio|case_sensitive_volume|display)" *:' "$case_folder/$1.json"
}

# Prints the names $@, first that of the case which may take the longest by its file: its runs times
# its time limit. Equal ones come backwards, because most of them are taken from the end (run_cases).
longest_first() {
    local name files
    files=()
    for name in "$@"; do
        files+=("$name.json")
    done
    (cd "$case_folder" && grep -oHE '"(runs|timeout_seconds)" *: *[0-9]+' "${files[@]}") |
        awk -F: '{ sub(/\.json$/, "", $1); time[$1] = ($1 in time ? time[$1] : 1) * $NF }
            END { for (name in time) print time[name], name }' |
        LC_ALL=C sort -k1,1nr -k2,2r | cut -d' ' -f2
}

# For each slot the name of the case in it, or nothing, the pid of its shell, and the names of the
# cases that ran beside it.
slot_names=()
slot_pids=()
slot_beside=()
ended_slot=

# Starts the case $2 in the slot $1: in a shell of its own, which writes to files of the case's own,
# and at its end the case's name into the pipe $slots/ended. Only the script's own shell prints and
# counts, one case at a time, so that two cases never mix.
start_case() {
    local slot=$1 name=$2 other=0
    rm -f "$slots/$name.pid" "$slots/$name.done"
    touch "$slots/$name.started"
    (
        # A global: an EXIT trap that runs after an exit inside a function sees no local of this one.
        slot_case=$name
        trap 'printf "%s\n" "$slot_case" 1<> "$slots/ended"' EXIT
        exec 3>&-
        run_case "$name"
    ) > "$slots/$name.out" 2> "$slots/$name.err" &
    slot_pids[slot]=$!
    slot_names[slot]=$name
    slot_beside[slot]=
    while [ "$other" -lt "${#slot_names[@]}" ]; do
        if [ "$other" -ne "$slot" ] && [ -n "${slot_names[other]}" ]; then
            slot_beside[slot]="${slot_beside[slot]} ${slot_names[other]}"
            slot_beside[other]="${slot_beside[other]} $name"
        fi
        other=$((other + 1))
    done
}

# Waits until the case of a slot has ended, and sets ended_slot. A shell that was killed writes no
# name, so the wait also looks every second whether each one is still there.
wait_for_slot() {
    local name slot
    while :; do
        name=
        read -r -t 1 -u 3 name || name=
        slot=0
        while [ "$slot" -lt "${#slot_names[@]}" ]; do
            if [ -n "${slot_names[slot]}" ] &&
                { [ "$name" = "${slot_names[slot]}" ] || ! kill -0 "${slot_pids[slot]}" 2> /dev/null; }; then
                ended_slot=$slot
                return 0
            fi
            slot=$((slot + 1))
        done
    done
}

# Ends the cases that still run when the script ends: TERM makes each slot's shell end its own case.
# Then prints what each of them had written, which nothing else shows: no case collects it.
stop_cases() {
    local slot=0 running= name
    while [ "$slot" -lt "${#slot_names[@]}" ]; do
        if [ -n "${slot_names[slot]}" ]; then
            running="$running ${slot_names[slot]}"
            kill "${slot_pids[slot]}" 2> /dev/null || true
        fi
        slot=$((slot + 1))
    done
    slot=0
    while [ "$slot" -lt "${#slot_names[@]}" ]; do
        [ -z "${slot_names[slot]}" ] || wait "${slot_pids[slot]}" 2> /dev/null || true
        slot=$((slot + 1))
    done
    [ -z "$running" ] || say "the run ended while these cases ran:$running" >&2
    for name in $running; do
        [ ! -s "$slots/$name.out" ] || cat "$slots/$name.out" >&2
        [ ! -s "$slots/$name.err" ] || cat "$slots/$name.err" >&2
    done
}

# Prints the line and the notes of the case $1, whose slot ended with the status $2 and ran beside the
# cases $3, counts it and adds its row.
collect_case() {
    local name=$1 notes line
    local case_file="$case_folder/$name.json"
    local prefix="$runtime/prefixes/$name"
    # The harness prints a note of its own as a line that starts with four spaces, before the case's
    # line: a volume that was detached although the tool reported a failure, or a try to make or
    # mount a volume that failed and was repeated. It goes under the line.
    notes=$(sed -n '/^    /p' "$slots/$name.out")
    line=$(sed '/^    /d' "$slots/$name.out")
    # A slot's shell that did not come to the end of run_case has failed its case, whatever the
    # harness printed, and what the case started may still run.
    if [ ! -e "$slots/$name.done" ]; then
        end_case
        line="FAIL $name: its slot ended early with status $2${line:+, after the line: $line}"
    elif [ -z "$line" ]; then
        line="FAIL $name: the harness printed no line, and its slot ended with status $2"
    fi
    printf '%s\n' "$line"
    [ -z "$notes" ] || printf '%s\n' "$notes"
    [ ! -s "$slots/$name.err" ] || cat "$slots/$name.err" >&2
    # A session case has no session to run in multi mode, so it neither passes nor fails there.
    case "$line" in
        "PASS "*) passed=$((passed + 1)) ;;
        "SKIP "*) skipped=$((skipped + 1)) ;;
        *)
            failed=$((failed + 1))
            [ -z "$3" ] || printf '    beside it ran:%s\n' "$3"
            ;;
    esac
    show_case_details "$name" "$line"
    printf '| %s | %s |\n' "$name" "$(printf '%s' "$line" | sed 's/|/\\|/g')" >> "$case_rows"
}

# Runs the cases after $1, up to $1 of them at once, and collects each when it has ended. The first
# slot takes them from the front and the others from the end, so that with the longest in front a long
# case runs beside short ones.
run_cases() {
    local slot_count=$1
    shift
    local queue left=$# first=0 last=$(($# - 1)) slot=0 name status
    [ "$left" -gt 0 ] || return 0
    queue=("$@")
    slot_names=()
    while [ "$slot" -lt "$slot_count" ]; do
        slot_names[slot]=
        slot=$((slot + 1))
    done
    # Open for reading and writing, so that neither end of the pipe ever waits for the other.
    rm -f "$slots/ended"
    mkfifo "$slots/ended"
    exec 3<> "$slots/ended"
    trap stop_cases EXIT
    trap 'exit 130' INT
    trap 'exit 143' TERM
    while [ "$left" -gt 0 ]; do
        slot=0
        while [ "$slot" -lt "$slot_count" ] && [ "$first" -le "$last" ]; do
            if [ -z "${slot_names[slot]}" ]; then
                if [ "$slot" -eq 0 ]; then
                    start_case "$slot" "${queue[first]}"
                    first=$((first + 1))
                else
                    start_case "$slot" "${queue[last]}"
                    last=$((last - 1))
                fi
            fi
            slot=$((slot + 1))
        done
        wait_for_slot
        name=${slot_names[ended_slot]}
        status=0
        wait "${slot_pids[ended_slot]}" || status=$?
        slot_names[ended_slot]=
        collect_case "$name" "$status" "${slot_beside[ended_slot]}"
        left=$((left - 1))
    done
    trap - EXIT INT TERM
    exec 3>&-
}

# Runs the cases $@. With --jobs above 1 those that may share the machine come first, and when all of
# them have ended, those that run alone, one by one. With one slot the cases keep their order.
run_all_cases() {
    local name seen=" " shared alone ordered
    shared=()
    alone=()
    for name in "$@"; do
        [ -f "$case_folder/$name.json" ] || fail "there is no case $name in $case_folder."
        if [ "$jobs" -gt 1 ]; then
            case $seen in
                *" $name "*) fail "--jobs $jobs cannot run $name twice, because the files of a case carry its name." ;;
            esac
            seen="$seen$name "
        fi
        if [ "$jobs" -gt 1 ] && runs_alone "$name"; then
            alone+=("$name")
        else
            shared+=("$name")
        fi
    done
    if [ "$jobs" -gt 1 ] && [ ${#shared[@]} -gt 0 ]; then
        ordered=()
        while IFS= read -r name; do
            ordered+=("$name")
        done < <(longest_first "${shared[@]}")
        [ ${#ordered[@]} -eq ${#shared[@]} ] || fail "a case in $case_folder has no timeout_seconds."
        shared=("${ordered[@]}")
        say "up to $jobs of ${#shared[@]} cases run at once, the longest first"
    fi
    run_cases "$jobs" ${shared[@]+"${shared[@]}"}
    [ ${#alone[@]} -eq 0 ] || say "${#alone[@]} cases run alone"
    run_cases 1 ${alone[@]+"${alone[@]}"}
}

# Runs planted cases in the slots, and fails unless two that may share the machine run at the same
# moment, nothing runs beside one that runs alone, every fault is counted and named, that of a killed
# slot too, and a run that is interrupted ends the cases of all its slots.
slots_self_test() {
    local folder name status=0 case_folder="$repo/tests/runtime/cases"
    # A case or a member that got another name would share the machine in silence.
    for name in kill_d3d_device self_exit_stragglers dockhost_end_at_limit dockhost_end_in_load_blocks \
        speed compile console_repeated shared_data x86_threads thread_waits x86_lock_wake audio_pattern \
        file_lookup_bench d3d11_triangle; do
        if [ ! -f "$case_folder/$name.json" ] || ! runs_alone "$name"; then
            printf 'self-test: the case %s is gone, or would share the machine\n' "$name" >&2
            status=1
        fi
    done
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-case-slots.XXXXXX") || fail "no folder for the self-test."
    # The functions of this shell stand in for those that need the harness, its variables for a run's.
    (
        runtime=$folder slots="$folder/slots" case_folder="$folder/cases" case_rows="$folder/rows"
        in_process=true jobs=2 passed=0 failed=0 skipped=0 result=0
        mkdir "$slots" "$case_folder" "$folder/marks" "$folder/running"
        runs_alone() { [ "${1#alone_}" != "$1" ]; }
        show_case_details() { :; }
        # Waits for the file $1, about 20 s at most, or about 1 s while patience is 10.
        patience=200
        wait_for_file() {
            local tries=0
            while [ ! -e "$1" ]; do
                [ "$tries" -lt "$patience" ] || return 1
                sleep 0.1
                tries=$((tries + 1))
            done
        }
        # Passes only when the case $1 runs at the same moment: each of the two waits for the other's
        # first mark, and then for its second, which a case that has ended cannot make any more.
        meet() {
            : > "$folder/marks/$name.here"
            if wait_for_file "$folder/marks/$1.here" && : > "$folder/marks/$name.met" &&
                wait_for_file "$folder/marks/$1.met"; then
                printf 'PASS %s (0.1 s)\n' "$name"
            else
                printf 'FAIL %s: %s did not run beside it\n' "$name" "$1"
            fi
        }
        run_case() {
            local name=$1 other
            case $name in
                early)
                    printf 'PASS early (0.1 s)\n'
                    return 4
                    ;;
                # The parent of sh is the slot's shell.
                killed) sh -c 'kill -KILL "$PPID"' ;;
                endless_*)
                    sleep 60 &
                    step=$!
                    ended=$folder/marks/$name.ended
                    trap ': > "$ended"; kill "$step"; wait "$step"; exit 143' TERM
                    printf 'note of %s\n' "$name"
                    printf 'error of %s\n' "$name" >&2
                    printf '%s\n' "$step" > "$folder/marks/$name"
                    wait "$step"
                    ;;
            esac
            : > "$slots/$name.done"
            # Of two cases that overlap, the later one finds the mark of the other.
            : > "$folder/running/$name"
            for other in "$folder/running"/*; do
                other=${other##*/}
                if [ "$other" != "$name" ] && [[ $name == alone_* || $other == alone_* ]]; then
                    printf 'FAIL %s: %s ran beside it\n' "$name" "$other"
                    return 1
                fi
            done
            case $name in
                meet_a) meet meet_b ;;
                meet_b) meet meet_a ;;
                alone_*)
                    sleep 0.3
                    printf 'PASS %s (0.3 s)\n' "$name"
                    ;;
                wrong) printf 'FAIL wrong: planted\n' ;;
                left_out) printf 'SKIP left_out: planted\n' ;;
            esac
            rm "$folder/running/$name"
        }
        # Expects the text $3 for what $1 names, which gave $2.
        expect() {
            if [ "$2" != "$3" ]; then
                printf 'self-test: %s: "%s", not "%s"\n' "$1" "$2" "$3" >&2
                result=1
            fi
        }
        for name in meet_a alone_a wrong silent alone_b killed left_out early; do
            printf '{"program": "a.exe", "timeout_seconds": 9}\n' > "$case_folder/$name.json"
        done
        printf '{"program": "a.exe", "runs" : 3,\n "timeout_seconds": 5}\n' > "$case_folder/meet_b.json"
        expect "the order" "$(longest_first killed meet_a meet_b silent | tr '\n' ' ')" \
            "meet_b silent meet_a killed "
        run_all_cases meet_a alone_a wrong meet_b silent alone_b killed left_out early > "$folder/out" 2>&1
        expect "passed, failed and skipped" "$passed $failed $skipped" "4 4 1"
        expect "the rows" "$(sed 's/^| \([a-z_]*\) .*/\1/' "$case_rows" | LC_ALL=C sort | tr '\n' ' ')" \
            "alone_a alone_b early killed left_out meet_a meet_b silent wrong "
        for name in "wrong: planted" "silent: the harness printed no line, and its slot ended with status 0" \
            "killed: its slot ended early with status 137" \
            "early: its slot ended early with status 4, after the line: PASS early (0.1 s)"; do
            expect "the line of a failed case" "$(grep -xF "FAIL $name" "$folder/out")" "FAIL $name"
        done
        # With one slot the two cannot meet, so in the run above they did run at the same moment.
        rm "$folder"/marks/*
        patience=10 passed=0
        run_cases 1 meet_a meet_b >> "$folder/out" 2>&1
        expect "the cases that met in one slot" "$passed" 0
        # A run that is interrupted.
        patience=200
        (run_cases 2 endless_a endless_b) >> "$folder/out" 2>&1 &
        interrupted=$!
        { wait_for_file "$folder/marks/endless_a" && wait_for_file "$folder/marks/endless_b"; } || true
        kill "$interrupted" 2> /dev/null || true
        wait "$interrupted" 2> /dev/null || true
        for name in endless_a endless_b; do
            if [ ! -e "$folder/marks/$name.ended" ] || kill -0 "$(cat "$folder/marks/$name")" 2> /dev/null; then
                printf 'self-test: the run that was interrupted did not end the case %s\n' "$name" >&2
                result=1
            fi
            for other in "note of $name" "error of $name"; do
                expect "the output of an interrupted case" "$(grep -xF "$other" "$folder/out")" "$other"
            done
        done
        [ "$result" -eq 0 ] || sed 's/^/    /' "$folder/out" >&2
        exit "$result"
    ) || status=1
    rm -rf "$folder"
    if [ "$status" -ne 0 ]; then
        fail "the self-test of the slots failed."
    fi
    say "the slots passed their self-test on planted cases, with Bash ${BASH_VERSION%%(*}"
}

if [ "$self_test" = true ]; then
    lookup_speed_self_test
    case_choice_self_test
    stacks_self_test
    slots_self_test
    exit 0
fi

# --- Build what is missing ------------------------------------------------------------------

if [ "$build" = true ]; then
    [ -x "$wine_install/bin/wine" ] || eng/mac/build-wine.sh
    { [ -f "$fex_install/libarm64ecfex.dll" ] && [ -f "$fex_install/libwow64fex.dll" ]; } ||
        eng/mac/build-fex.sh
    if [ ! -f "$dxmt_install/aarch64-windows/d3d11.dll" ] || [ ! -f "$dxmt_install/i386-windows/d3d11.dll" ]; then
        [ -f "$build_dir/llvm/install/macos/lib/libLLVMCore.a" ] || eng/mac/build-llvm.sh --platform macos
        eng/mac/build-dxmt.sh
    fi
    # The test programs and the harness take seconds, so they are always built again.
    eng/mac/build-win32-tests.sh x86_64
    eng/mac/build-win32-tests.sh i686
    eng/mac/build-dockhost.sh
    eng/mac/build-gamecheck.sh
    # The preset builds into build/native/macos-harness; -B moves that under PANEPORT_BUILD_DIR.
    (cd src/native && cmake --preset macos-harness -B "$build_dir/native/macos-harness" > /dev/null &&
        cmake --build "$build_dir/native/macos-harness" --parallel > /dev/null) ||
        fail "the harness does not build; run cmake --preset macos-harness -B $build_dir/native/macos-harness in src/native to see why."
fi
[ -x "$wine_install/bin/wine" ] || fail "Wine is not built; run eng/mac/build-wine.sh."
for module in libarm64ecfex.dll libwow64fex.dll; do
    [ -f "$fex_install/$module" ] || fail "FEX is not built; run eng/mac/build-fex.sh."
done
for folder in aarch64-windows i386-windows; do
    [ -f "$dxmt_install/$folder/d3d11.dll" ] || fail "DXMT's $folder is not built; run eng/mac/build-llvm.sh --platform macos and eng/mac/build-dxmt.sh."
done
[ -f "$programs/console.exe" ] || fail "the test programs are not built; run eng/mac/build-win32-tests.sh x86_64."
[ -f "$programs_x86/loader_report.exe" ] || fail "the 32-bit test programs are not built; run eng/mac/build-win32-tests.sh i686."
[ -f "$dockhost_programs/dockhost_test.exe" ] || fail "the Dock host is not built; run eng/mac/build-dockhost.sh."
[ -f "$gamecheck_programs/gamecheck_test.exe" ] || fail "the check program is not built; run eng/mac/build-gamecheck.sh."
[ -x "$harness" ] || fail "the harness is not built; run this script without --no-build, which builds it in $build_dir/native/macos-harness."

rm -rf "$logs" "$slots"
mkdir -p "$logs" "$slots"

# --- The runtime: Wine's install with FEX and DXMT beside its modules -----------------------

# A clone of Wine's install, which APFS makes without copying the data, receives FEX's
# modules among Wine's own PE modules, where Wine's loader finds it by name. Wine's install itself
# stays as its build left it. DXMT's modules replace Wine's own d3d11.dll, dxgi.dll and
# d3d10core.dll, for 64-bit and for 32-bit programs, and bring winemetal.dll with its Unix side.
wine="$runtime/wine"
rm -rf "$wine"
mkdir -p "$runtime"
cp -Rc "$wine_install" "$wine" 2>/dev/null || cp -R "$wine_install" "$wine"
cp "$fex_install/libarm64ecfex.dll" "$fex_install/libwow64fex.dll" "$wine/lib/wine/aarch64-windows/"
for folder in aarch64-windows i386-windows; do
    cp -f "$dxmt_install/$folder"/*.dll "$wine/lib/wine/$folder/"
done
cp -f "$dxmt_install"/aarch64-unix/winemetal.so "$wine/lib/wine/aarch64-unix/"
# The template's marker names the sources of its files as the app's wine/ holds them, the fonts beside
# the folder of the modules (docs/design/fonts.md section 4), so this runtime holds them there too.
cp -Rc "$wine/share/wine/fonts" "$wine/lib/wine/fonts" 2> /dev/null ||
    cp -R "$wine/share/wine/fonts" "$wine/lib/wine/fonts"
loader="$wine/bin/wine"
server="$wine/bin/wineserver"
say "$("$loader" --version), with libarm64ecfex.dll $(shasum -a 256 "$fex_install/libarm64ecfex.dll" | cut -c1-12) and libwow64fex.dll $(shasum -a 256 "$fex_install/libwow64fex.dll" | cut -c1-12)"

# No Mono and no Gecko installers, and no display driver: console programs need none
# (docs/design/runtime-macos-harness.md).
export WINEDLLOVERRIDES="mscoree,mshtml=d;winemac.drv=d"
export WINEDEBUG=${WINEDEBUG:-err+all,fixme-all}
unset DISPLAY

# --- The template prefix --------------------------------------------------------------------

# Copies the shipped template, $shipped_template, to $2 and adds the PE modules and fonts that its
# marker lists, from the folder $1.
materialize_template() {
    local modules=$1 out=$2 count=0 tab destination source
    rm -rf "$out"
    cp -Rc "$shipped_template" "$out" 2> /dev/null || cp -R "$shipped_template" "$out"
    tab=$(printf '\t')
    while IFS="$tab" read -r destination source; do
        [ -n "$destination" ] || continue
        [ -f "$modules/$source" ] || fail "the template's marker lists the source $source, and $modules has none."
        mkdir -p "$(dirname "$out/$destination")"
        cp -c "$modules/$source" "$out/$destination" 2> /dev/null ||
            cp "$modules/$source" "$out/$destination" || fail "a file of the template could not be materialized."
        count=$((count + 1))
    done < <(grep -o '"path": "[^"]*", "from": "[^"]*"' "$shipped_template/paneport-template.json" |
        sed "s/^\"path\": \"\\(.*\\)\", \"from\": \"\\(.*\\)\"\$/\\1${tab}\\2/")
    [ "$count" -gt 0 ] || fail "the template's marker lists no file to materialize."
    say "materialized $count files of the template from $modules"
}

started=$(date +%s)
if [ "$in_process" = true ]; then
    # Single mode and pool mode run each case from a fresh copy of the template that
    # eng/mac/make-template-prefix.sh makes: the one that the app ships, with a fixed user name,
    # no host name, no link to the host and a version marker (S4.4.6). CI's builds job makes it
    # once, and the runtime job passes it with --template; a run without that option makes its
    # own. The cases export no USER: the host's session adds USER=paneport to the session's
    # environment (src/native/host/session.c), and Wine takes the user's name from it
    # (dlls/ntdll/unix/loader.c, set_home_dir), so a case that finds the user folder of the
    # template proves it.
    if [ -n "$template_option" ]; then
        case $template_option in
            /*) template=$template_option ;;
            *) template="$repo/$template_option" ;;
        esac
        [ -f "$template/paneport-template.json" ] || fail "there is no template with a marker at $template_option."
        say "using the template prefix at $template_option"
    else
        template="$runtime/prefix-template"
        eng/mac/make-template-prefix.sh --wine "$wine_install" --out "$template" --logs "$logs" ||
            fail "the template prefix could not be made."
    fi
else
    # Multi mode runs Wine as upstream does, with wineboot and a wineserver for each case, so
    # its template is the plain result of wineboot under the runner's user, with the drive of the
    # host's root.
    template="$runtime/prefix-template"
    rm -rf "$template"
    # The cases of file_io expect the user paneport, which no host session names here.
    export USER=paneport
    say "creating the template prefix with wineboot"
    status=0
    WINEPREFIX="$template" with_timeout 900 "$loader" wineboot --init > "$logs/prefix.log" 2>&1 || status=$?
    WINEPREFIX="$template" with_timeout 120 "$server" -w >> "$logs/prefix.log" 2>&1 || true
    if [ "$status" -ne 0 ] || [ ! -d "$template/drive_c/windows/system32" ]; then
        tail -n 40 "$logs/prefix.log" >&2
        fail "wineboot did not create the prefix (status $status); the end of its log is above."
    fi
    # FEX's module is the emulator of x86-64 code, as Wine reads it from the registry
    # (dlls/ntdll/loader.c, load_arm64ec_module), and the null driver is the display driver.
    WINEPREFIX="$template" "$loader" reg add 'HKLM\Software\Microsoft\Wow64\amd64' /ve /t REG_SZ \
        /d libarm64ecfex.dll /f >> "$logs/prefix.log" 2>&1 || fail "reg add for the emulator failed."
    WINEPREFIX="$template" "$loader" reg add 'HKCU\Software\Wine\Drivers' /v Graphics /t REG_SZ \
        /d null /f >> "$logs/prefix.log" 2>&1 || fail "reg add for the display driver failed."
    # The font of the text cases, where DirectWrite and GDI look for it. Upstream's win32u would fill
    # this list, but ours does not scan Wine's data folder; eng/mac/make-template-prefix.sh does the
    # same for the template that the app ships (docs/design/fonts.md section 4).
    fonts_folder=$(find "$template/drive_c/windows" -maxdepth 1 -type d -iname fonts | head -n 1)
    fonts_folder=${fonts_folder:-$template/drive_c/windows/Fonts}
    mkdir -p "$fonts_folder"
    cp "$wine_install/share/wine/fonts/tahoma.ttf" "$fonts_folder/tahoma.ttf"
    WINEPREFIX="$template" "$loader" reg add 'HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts' \
        /v 'Tahoma (TrueType)' /t REG_SZ /d tahoma.ttf /f >> "$logs/prefix.log" 2>&1 ||
        fail "reg add for the font failed."
    WINEPREFIX="$template" with_timeout 120 "$server" -w >> "$logs/prefix.log" 2>&1 || true
fi
if [ "$in_process" = true ]; then
    # The shipped template does not hold the PE modules and fonts that the app holds in wine/; its
    # marker lists them in materialize, and the app's installer copies them into the prefix
    # (runtime-ios.md section 7). The harness does the same once, into a copy of the template, from
    # the modules of the runtime that it runs, with a clone where the file system makes one, and
    # then clones that copy for each case, so that the cases run a prefix as the installer makes it.
    # The app's shape below gets a copy of its own, from its own modules.
    shipped_template=$template
    materialize_template "$wine/lib/wine" "$runtime/prefix-materialized"
    template="$runtime/prefix-materialized"
fi
say "template prefix ready in $(($(date +%s) - started)) s"

# --- The cases ------------------------------------------------------------------------------

if [ "$planted" = true ]; then
    case_folder="$repo/tests/runtime/planted"
    # The planted expected outputs come from the real ones, so that they cannot drift apart:
    # console_wrong_line.txt is console.txt with another architecture in its greeting.
    expected="$runtime/planted-expected"
    rm -rf "$expected"
    mkdir -p "$expected"
    cp "$repo"/tests/runtime/expected/*.txt "$expected/"
    sed '1s/x86-64/i686/' "$repo/tests/runtime/expected/console.txt" > "$expected/console_wrong_line.txt"
    # input_wrong_line.txt has the wrong button mask in the first state line of pad 0 (line 3).
    sed '3s/buttons=0001/buttons=0002/' "$repo/tests/runtime/expected/input.txt" > "$expected/input_wrong_line.txt"
    # gamecheck_wrong_line.txt expects another key to light than the first that goes down (line 4).
    sed '4s/key 001/key 002/' "$repo/tests/runtime/expected/gamecheck_input.txt" > "$expected/gamecheck_wrong_line.txt"
    # text_cjk_box.txt is what the letters of an English session print, without the line of the code
    # page, which its case does not name. Its program expects a letter that no font has (line 3).
    sed '2d' "$repo/tests/runtime/expected/text_cjk_english.txt" > "$expected/text_cjk_box.txt"
else
    case_folder="$repo/tests/runtime/cases"
    expected="$repo/tests/runtime/expected"
fi
lookup_scope=part
if [ "$cases_of_mode" = true ]; then
    # The choice first proves itself on planted case files, so that a case that it misses does not
    # drop out of the run in silence.
    case_choice_self_test
    for file in "$case_folder"/*.json; do
        if case_names_mode "$file" "$mode"; then
            names+=("$(basename "$file" .json)")
        fi
    done
    [ ${#names[@]} -gt 0 ] || fail "no case in $case_folder names $mode mode in its member modes."
    say "${#names[@]} cases name $mode mode: ${names[*]}"
elif [ ${#names[@]} -eq 0 ]; then
    [ "$planted" = true ] || lookup_scope=full
    for file in "$case_folder"/*.json; do
        names+=("$(basename "$file" .json)")
    done
fi

# M4.4: the case session_bundle_layout starts its session from a folder tree shaped like the app,
# made from this build with the packaging script of the ios job: each Unix library that the app
# carries (eng/mac/ios-unix-libraries.txt, and no other) as a framework in Frameworks/, and wine/
# with the PE modules and the NLS files. The tree has no lib/wine, so
# only the framework layout can start the session there (docs/design/runtime-ios.md section 2).
#
# L5: the two Direct3D cases run from that tree too, because its PE modules are the ones that the
# app loads, without their debug sections. An image's span in the pool counts those sections, so
# only these modules show whether the images of a Direct3D 11 program fit the image region of the
# product's pool (docs/design/runtime-ios.md section 5.7).
#
# S6.0.1: the cases smoke and smoke_pixel_constants run from that tree as well. Their program,
# smoke.exe, makes a Direct3D 11 device, so their images need the same region as the two Direct3D
# cases. So do d3d11_triangle_half and d3d11_triangle_cap (S6.6.3), which are d3d11_triangle on the
# monitor that a render scale of 0.5 makes and with a frame rate cap, d3d11_triangle_cap_ended
# (S8.4.2), which the harness ends while the cap holds it back, d3d11_triangle_upscaled
# (S8.4.1), which brings the frames of that monitor back to the screen's pixels, and
# d3d11_triangle_resize, which resizes its window.
# The console cases console_device_captured and console_device_dev_null run from it as well, as
# session_bundle_layout does (runtime-ios.md section 5.7).
#
# So do crypto and the five cases of modules.exe (L6), which show which modules of Wine load with
# the Unix libraries of the phone (runtime-ios.md section 2), and adapters (L6), whose answers come
# from one of those libraries. tls and tls_host_roots (L8) use the phone's TLS (docs/design/tls.md).
# d3d11_calls and d3d11_calls_d3d12_first (L8) ask for Direct3D 11 and 12 with the
# Unix libraries of the phone (docs/design/graphics-dxmt.md section 4), and dxgi_calls (L6) walks
# from a device to its adapter, its display and its factory. small_window and
# small_window_upscaled (L8) show a Direct3D 11 window that is smaller than the monitor
# (docs/design/display-driver.md section 8). So do screen_sizes and x86_screen_sizes (S8.4.9), which
# switch the monitor to other sizes and draw with GDI, Direct3D 11 and DirectDraw. The x86_ cases
# below (M7.3, S7.0.4) are the same programs built for 32-bit x86, whose pointers those libraries
# convert.
#
# text_directwrite and the text_gdi cases run from it so that DirectWrite and GDI have the Unix
# libraries that the phone has, and the fonts of the bundle (docs/design/fonts.md), and so do the
# text_cjk_ cases, which need the font for East Asian letters that the app carries.
#
# So do video_open and x86_video_open (L6), which ask what the phone answers to a video. The 26
# modules that their three ways load do not fit pool mode's image region with their debug sections.
#
# So do the cases of d3d11_draws.exe and d3d11_load.exe, which draw as a 2D game does, those of
# d3d11_scenes.exe, d3d11_compute.exe, d3d11_stages.exe, d3d11_edges.exe, d3d11_refusals.exe, d3d11_rules.exe,
# d3d10_stream.exe and swap_chains.exe, which draw as the engine of a 3D game does, those of
# d3d10_draws.exe and direct2d.exe, which draw with Direct3D 10 and Direct2D, and
# d3d11_triangle_old_swap_chain, for the reason of the Direct3D cases above. So do the cases of
# d3dx_textures.exe, whose D3DX libraries load WIC, as a game's do. The cases of saves.exe
# ask shell32 for the folders and the C library for the region that a game gets in the app, and
# dotnet_entry starts mscoree, which brings modules of its own. The cases of the check program run
# from it too, since it draws with Direct3D 11 and is a game's program.
#
# Every case that counts children runs from it (S8.1.4). The images of all its processes share the
# one image region of pool mode, and with their debug sections those of a single x86-64 console
# program take 30 MB of its 128 MiB, where the app's modules take 12 MB.
app="$runtime/app"
app_template="$runtime/prefix-materialized-app"

# Whether the case $1 runs from the app's shape of the runtime.
runs_from_app() {
    [ "$in_process" = true ] && [ "$planted" = false ] || return 1
    grep -q '"children":' "$case_folder/$1.json" 2> /dev/null && return 0
    case $1 in
        session_bundle_layout | console_device_captured | console_device_dev_null | \
            d3d11_clear | d3d11_triangle | d3d11_triangle_half | \
            d3d11_triangle_cap | d3d11_triangle_cap_ended | \
            d3d11_triangle_upscaled | d3d11_triangle_resize | \
            small_window | small_window_upscaled | screen_sizes | x86_screen_sizes | \
            smoke | smoke_pixel_constants | crypto | adapters | tls | tls_host_roots | \
            d3d11_calls | d3d11_calls_d3d12_first | dxgi_calls | dxgi_calls_memory | \
            modules_unity | modules_unreal | modules_gamemaker | modules_launcher | modules_unix | \
            sections_large_device | game_imports_device | \
            text_directwrite | text_gdi | text_gdi_chinese | video_open | x86_video_open | \
            text_cjk_* | x86_text_cjk_* | \
            d3d11_draws | d3d11_draws_bc | d3d11_draws_without_checks | \
            d3d11_load | d3d11_load_tso_off | d3d11_triangle_old_swap_chain | \
            d3d11_scenes | d3d11_scenes_linear | d3d11_scenes_msaa | \
            d3d11_compute | d3d11_compute_refused | \
            d3d11_stages | d3d11_stages_gaps | d3d11_layers_pass | d3d10_stream | \
            d3d11_edges | d3d11_edges_checked | d3d11_refusals | \
            d3d11_rules | d3d11_rules_ask | d3d11_rules_bias_checked | \
            d3dx_textures | x86_d3dx_textures | \
            d3d10_draws | d3d10_block | d3d10_gaps | d3d10_window | \
            direct2d | direct2d_text | direct2d_gaps | \
            swap_chains | swap_chains_borderless | swap_chains_fullscreen | \
            saves_device | region_german | region_japanese | region_chinese | dotnet_entry | \
            x86_d3d11_draws | x86_d3d11_load | x86_d3d11_load_tso_off | \
            x86_saves_device | x86_region_japanese | x86_dotnet_entry | \
            x86_crypto | x86_adapters | x86_tls | x86_tls_host_roots | \
            x86_modules_unity | x86_modules_unreal | x86_modules_gamemaker | \
            x86_d3d11_triangle | x86_d3d11_triangle_resize | \
            x86_d3d11_calls | x86_d3d11_calls_d3d12_first | x86_dxgi_calls | x86_dxgi_calls_memory | \
            x86_d3d11_scenes | x86_d3d11_scenes_linear | x86_d3d11_scenes_msaa | \
            x86_d3d11_compute | x86_d3d11_compute_refused | \
            x86_d3d10_draws | x86_d3d10_block | x86_d3d10_gaps | x86_d3d10_window | \
            x86_direct2d | x86_direct2d_text | x86_direct2d_gaps | \
            x86_d3d11_stages | x86_d3d11_edges | x86_d3d11_refusals | x86_d3d11_rules | x86_d3d11_rules_bias_checked | \
            x86_swap_chains | x86_swap_chains_borderless | x86_swap_chains_fullscreen | \
            x86_smoke | x86_small_window | x86_text_directwrite | x86_text_gdi | \
            gamecheck_*) return 0 ;;
        *) return 1 ;;
    esac
}

for name in "${names[@]}"; do
    if runs_from_app "$name"; then
        say "laying out the app's shape of the runtime"
        # Only the Unix libraries that the app carries, the list of eng/mac/ios-unix-libraries.txt,
        # which the iOS build and the bundle check read too. The macOS build makes more of them,
        # such as wined3d.so and winevulkan.so, and a program whose chain needs one of those would
        # run here and fail on the phone.
        eng/mac/ios-unix-libraries.sh check
        app_modules=$(eng/mac/ios-unix-libraries.sh names)
        # One more on the Mac, which the app never carries: the macOS build of DXMT's winemetal.so
        # links winemac.so, where the iOS build links ntdll.so alone (src/winemetal/unix/meson.build
        # in the fork). winemac.drv itself stays disabled, as in every case (WINEDLLOVERRIDES).
        macos_only_modules=winemac
        rm -rf "$runtime/app-unix"
        mkdir -p "$runtime/app-unix"
        for module in $app_modules $macos_only_modules; do
            if [ "$module" = wineserver ]; then
                library="$wine/bin/wineserver.so"
            else
                library="$wine/lib/wine/aarch64-unix/$module.so"
            fi
            [ -f "$library" ] || fail "the app's shape needs $module.so, which the macOS build does not make: $library."
            cp "$library" "$runtime/app-unix/"
        done
        say "the app carries these Unix libraries: ${app_modules//$'\n'/ }"
        say "the macOS shape adds $macos_only_modules.so, which the macOS build of winemetal.so links"
        # The PE modules lose their debug sections, as in the app: the cases run those files.
        # Without the tool, the images of the Direct3D cases do not fit pool mode's image region.
        strip_args=()
        if [ -n "${LLVM_MINGW:-}" ] && [ -x "$LLVM_MINGW/bin/llvm-strip" ]; then
            strip_args=(--strip "$LLVM_MINGW/bin/llvm-strip")
        else
            say "note: LLVM_MINGW names no llvm-strip, so the app's shape keeps the debug sections of its modules"
        fi
        eng/mac/package-wine-frameworks.sh --platform macos --unix "$runtime/app-unix" \
            ${strip_args[@]+"${strip_args[@]}"} --pe "$wine/lib/wine/aarch64-windows" --pe32 "$wine/lib/wine/i386-windows" --nls "$wine/share/wine/nls" \
            --fonts "$wine/share/wine/fonts" \
            --identifier io.github.recelilious.paneport --out "$app" > "$logs/app-shape.log" 2>&1 ||
            { tail -n 30 "$logs/app-shape.log" >&2; fail "the app's shape of the runtime could not be made."; }
        tail -n 3 "$logs/app-shape.log"
        # The marker names its sources aarch64-windows/<module> and i386-windows/<module>, which
        # wine/ of the app holds.
        materialize_template "$app/wine" "$app_template"
        break
    fi
done

# Whether this machine has an output device is recorded in the log, for docs/design/audio.md; the
# audio cases do not depend on it, since they run the capture back end.
case " ${names[*]} " in
    *" audio_"*)
        say "the audio devices of this machine:"
        system_profiler SPAudioDataType 2>&1 | sed 's/^/    /' || true
        ;;
esac

summary="$logs/summary.md"
{
    printf '## Runtime harness, %s mode%s%s\n\n' "$mode" \
        "$([ -n "$address_map" ] && echo ", address map $address_map")" \
        "$([ "$planted" = true ] && echo ', planted cases')"
    printf '| Case | Result |\n|---|---|\n'
} > "$summary"
failed=0
skipped=0
passed=0
pool_rows="$logs/pool-rows.md"
: > "$pool_rows"
share_rows="$logs/share-rows.md"
: > "$share_rows"
address_rows="$logs/address-rows.md"
: > "$address_rows"
case_rows="$logs/case-rows.md"
: > "$case_rows"
# The lines of the two runs of the lookup cache's benchmark, for the judgment after the cases.
bench_line=
bench_uncached_line=

# Runs the harness with the arguments $@ and keeps its status. It runs in the background, because a
# shell acts on a signal at once while it waits, but only at the end of a command in the foreground.
# Its pid tells the crash reports of its children from those of a case beside it.
run_harness() {
    "$harness" "$@" &
    printf '%s\n' "$!" > "$slots/$name.pid"
    wait "$!" || status=$?
}

# Runs the case $1 in the shell of its slot (start_case), where all that it sets stays. It prints the
# harness's line and the notes for it, returns the harness's status, and leaves $slots/$1.done when it
# came to its end.
run_case() {
    name=$1
    status=0
    case_file="$case_folder/$name.json"
    # The programs of the Dock host (S8.2.3) and of the check program (S8.5.22) come from builds of
    # their own, which the device test flavor does not bundle.
    case_programs=$programs
    case $name in
        dockhost_*) case_programs=$dockhost_programs ;;
        gamecheck_*) case_programs=$gamecheck_programs ;;
    esac
    if [ "$name" = session_bundle_layout ] && [ "$in_process" = false ]; then
        printf 'SKIP %s: the layout of the app is for the modes that run a session\n' "$name"
        : > "$slots/$name.done"
        return 0
    fi
    prefix="$runtime/prefixes/$name"
    chmod -R u+w "$prefix" 2> /dev/null || true
    rm -rf "$prefix"
    mkdir -p "$runtime/prefixes"
    # The program runs in a process group of its own, which Ctrl-C does not reach, and a wineserver
    # never ends by itself, so an interrupted run ends them here (stop_cases).
    trap 'end_case_watch; end_case; exit 143' TERM
    if [ "$in_process" = true ]; then
        # The harness makes the prefix a fresh copy of the template before each run, and its
        # child runs the session in a process of its own, with no wineserver beside it.
        # The child takes the runtime folder from the loader's path, the folder above its bin/.
        # The app's shape has no loader, but its wine/ folder is the runtime folder, so the path
        # names where bin/wine would be.
        case_loader=$loader
        case_template=$template
        if runs_from_app "$name"; then
            case_loader="$app/wine/bin/wine"
            case_template=$app_template
        fi
        begin_case_watch "$case_file" "$(stacks_due "$case_file")" "$logs/$name"
        run_harness --mode "$mode" --case "$case_file" --programs "$case_programs" \
            --programs-x86 "$programs_x86" --expected "$expected" --template "$case_template" --prefix "$prefix" \
            --loader "$case_loader" --logs "$logs" ${map_options[@]+"${map_options[@]}"}
        end_case_watch
    else
        cp -Rc "$template" "$prefix" 2>/dev/null || cp -R "$template" "$prefix"
        # A wineserver of the case's own, started before the program and outside its process
        # group, so that the server does not hold the program's output, and ended with the
        # case. The session's first program runs wineboot --init, whose helpers keep the case's
        # error stream open until the server ends.
        WINEPREFIX="$prefix" "$server" -p > "$logs/$name.wineserver.log" 2>&1 || true
        run_harness --mode multi --case "$case_file" --programs "$case_programs" \
            --programs-x86 "$programs_x86" --expected "$expected" --prefix "$prefix" --loader "$loader" --logs "$logs"
        end_case_server
    fi
    # A failure to remove the prefix does not end the run: a volume that stays mounted in it would
    # otherwise take the reason of its case and every later case along.
    chmod -R u+w "$prefix" 2> /dev/null || true
    if ! rm -rf "$prefix"; then
        printf '    prefix: %s could not be removed; a volume may still be mounted in it\n' "$prefix"
    fi
    : > "$slots/$name.done"
    return "$status"
}

# Prints under the line $2 of the case $1 the counters and figures that its logs hold, and for a case
# that failed the end of its logs, its stacks and its crashes. It keeps the lines of the two
# benchmarks.
show_case_details() {
    local name=$1 line=$2
    # In pool mode the result of a program's last run holds the counters of the JIT code pool.
    if [ "$mode" = pool ] && [ -f "$logs/$name/run-result.txt" ]; then
        pool_counters=$(sed -n 's/^pool //p' "$logs/$name/run-result.txt")
        # The flushes of the instruction cache, which the fork logs in a line of their own.
        icache_counters=$(sed -n 's/^icache //p' "$logs/$name/run-result.txt")
        if [ -n "$pool_counters" ]; then
            printf '    pool: %s\n' "$pool_counters"
            printf '    icache: %s\n' "${icache_counters:--}"
            printf '| %s | %s |\n' "$name" "$pool_counters" >> "$pool_rows"
            # What the images of the native machine take of the pool, beside the translator.
            printf '| %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s |\n' "$name" \
                "$(counter "$pool_counters" pool_bytes)" \
                "$(counter "$pool_counters" pool_pe_bytes)" \
                "$(counter "$pool_counters" pool_pe_code_bytes)" \
                "$(counter "$pool_counters" pool_pe_images)" \
                "$(counter "$pool_counters" pool_pe_regions)" \
                "$(counter "$pool_counters" pool_pe_refusals)" \
                "$(counter "$pool_counters" pool_fex_peak_bytes)" \
                "$(counter "$pool_counters" image_exec_pages_outside_pool)" \
                "$(counter "$pool_counters" pool_pe_data_pages)" \
                "$(counter "$pool_counters" pool_vm_calls)" \
                "$(counter "$pool_counters" pool_vm_failures)" \
                "$(counter "$icache_counters" icache_flushes)" \
                "$(counter "$icache_counters" icache_flush_bytes)" >> "$share_rows"
        fi
        # And what the child's walk of the address map found, with the session's window.
        address_numbers=$(sed -n 's/^address //p' "$logs/$name/run-result.txt")
        if [ -n "$address_numbers" ]; then
            printf '    address: %s\n' "$address_numbers"
            printf '| %s | %s |\n' "$name" "$address_numbers" >> "$address_rows"
        fi
    fi
    # A display case's result holds where the harness's layer was changed, gave out its drawables
    # and laid out its sentinel, which the case's line judges; the counts show what it judged.
    if [ "$mode" != multi ] && [ -f "$logs/$name/run-result.txt" ]; then
        thread_counts=$(sed -n 's/^threads //p' "$logs/$name/run-result.txt")
        if [ -n "$thread_counts" ]; then
            printf '    threads: %s\n' "$thread_counts"
            # The main thread's own commits find the sentinel marked, so a count of 0 there means
            # that the system does not lay it out, and the layout count judged nothing.
            case "$thread_counts " in
                *"layouts_main 0 "*)
                    printf '    threads: the sentinel was never laid out: the layout check judged nothing\n'
                    ;;
            esac
        fi
    fi
    case "$line" in
        "PASS "*)
            # The delay from a submitted event to the program, which the case "input" measures.
            sed -n "s/^paneport_harness: input delay/    input delay/p" "$logs/$name/stderr.txt" 2> /dev/null || true
            # The processor time of a program case, and for each frame that it showed where it showed any.
            sed -n "s/^paneport harness: processor time/    processor time/p" "$logs/$name/stderr.txt" 2> /dev/null || true
            # The figures of speed.exe, poll_waits.exe, compile.exe and d3d11_load.exe, which nothing
            # judges, what engine_addresses.exe got, the times of constant_rows.exe, and what
            # Direct3D says about the device to a program that draws.
            case "$name" in
                speed | speed_*) sed -n '/[nu]s$/s/^speed: /    speed: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                poll_waits_*) sed -n '/ rounds in /s/^poll_waits: /    poll_waits: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                engine_addresses | constant_rows) sed -n 's/^info: /    info: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                compile | compile_*) sed -n -E '/ (us|KiB|bytes)$/s/^compile: /    compile: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                d3d11_load* | x86_d3d11_load*) sed -n -E '/ (us|ms)$/s/^load: /    load: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                d3d11_draws* | x86_d3d11_draws* | d3d11_scenes* | d3d11_compute* | d3d11_stages* | x86_d3d11_stages* | d3d11_rules* | x86_d3d11_rules* | d3d11_refusals | x86_d3d11_refusals | d3dx_textures* | x86_d3dx_textures* | d3d11_layers_pass | d3d10_* | x86_d3d10_* | direct2d* | x86_direct2d* | swap_chains* | dxgi_calls* | x86_dxgi_calls*) sed -n 's/^info: /    info: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
                region_* | x86_region_*) sed -n 's/^region: /    region: /p' "$logs/$name/stdout.txt" 2> /dev/null || true ;;
            esac
            ;;
        "SKIP "*) ;;
        *)
            if [ "$planted" = false ]; then
                show_case_logs "$name"
                show_case_stacks "$name"
                show_crash_records "$name"
                keep_crash_reports "$name" "$line"
            fi
            ;;
    esac
    case "$name" in
        file_lookup_bench) bench_line=$line ;;
        file_lookup_bench_uncached) bench_uncached_line=$line ;;
    esac
}

# The slots first prove themselves on planted cases, in the Bash that is to run the real ones.
if [ "$jobs" -gt 1 ]; then
    slots_self_test
fi
run_all_cases "${names[@]}"
# No case may drop out in silence.
[ $((passed + failed + skipped)) -eq ${#names[@]} ] ||
    fail "$((passed + failed + skipped)) of ${#names[@]} cases were counted."

# With more than one slot the rows came in the order in which the cases ended, and a reader looks for
# a name. With one they keep the order in which the cases were chosen.
if [ "$jobs" -gt 1 ]; then
    for rows in "$case_rows" "$pool_rows" "$share_rows" "$address_rows"; do
        LC_ALL=C sort -o "$rows" "$rows"
    done
fi
cat "$case_rows" >> "$summary"

# The cases that ran, counted before the judgment below, which counts a failure of its own.
ran=$((passed + failed))
restarted=$(count_started_again "$logs")

# S6.6.1: when the run holds both benchmark cases and both passed, the cached run's warm_us must be
# at least 10 times smaller than the uncached run's. It is judged here, after the cases, because it
# compares two runs of one runner, so that the runner's speed cancels out, and no case sees both.
# judge_lookup_cases says when the pair is not judged (a case failed or was skipped, or only one
# ran) and fails a run of every case that lacks one of the two. The judgment first runs on planted
# figures. The planted cases have no such pair.
lookup_rows=
if [ "$planted" = false ]; then
    lookup_speed_self_test
    lookup_text=$(judge_lookup_cases "$lookup_scope" "$bench_line" "$bench_uncached_line" \
        "$logs/file_lookup_bench/stdout.txt" "$logs/file_lookup_bench_uncached/stdout.txt") ||
        failed=$((failed + 1))
    if [ -n "$lookup_text" ]; then
        printf '%s\n' "$lookup_text"
        lookup_rows=$(printf '%s\n' "$lookup_text" | sed 's/^/- /')
    fi
fi
verdict=0
verdict_text=$(judge_run "$ran" "$failed") || verdict=1
{
    printf '\n%s ran, %s passed, %s failed, %s skipped, %s started again.\n' \
        "$ran" "$passed" "$failed" "$skipped" "$restarted"
    [ -z "$verdict_text" ] || printf '\n%s\n' "$verdict_text"
} >> "$summary"
if [ -n "$lookup_rows" ]; then
    {
        printf '\n### The lookup cache\n\n'
        printf '%s\n' "$lookup_rows"
    } >> "$summary"
fi
if [ -s "$pool_rows" ]; then
    {
        printf '\n### The JIT code pool\n\n'
        printf '| Case | Counters when the program ended |\n|---|---|\n'
        cat "$pool_rows"
    } >> "$summary"
fi
if [ -s "$share_rows" ]; then
    {
        printf '\n### The images in the pool\n\n'
        printf 'Bytes, at their largest while the program ran: the spans of the images of the native machine, the host pages of their native code, and the translator'"'"'s code. Then the host pages of the images'"'"' data that the fork reprotected in place, the calls that the fork made on the pool'"'"'s memory, and those that the system refused, and last the flushes of the instruction cache that the fork made and the bytes that they covered. The regions that the fork keeps for images come after the images, then the images that no region had room for.\n\n'
        printf '| Case | Pool | Image spans | Native code | Images | Image regions | Images refused | Generated code | Executable image pages outside | Data pages | Calls | Refused calls | Cache flushes | Flushed bytes |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n'
        cat "$share_rows"
    } >> "$summary"
fi
if [ -s "$address_rows" ]; then
    {
        printf '\n### The address map\n\n'
        printf '| Case | The walk when the session had ended, and the session'"'"'s window |\n|---|---|\n'
        cat "$address_rows"
    } >> "$summary"
fi
rm -f "$case_rows" "$pool_rows" "$share_rows" "$address_rows"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
    cat "$summary" >> "$GITHUB_STEP_SUMMARY"
fi

if [ -n "$verdict_text" ]; then
    printf '%s\n' "$verdict_text"
fi
say "$ran ran, $passed passed, $failed failed, $skipped skipped, $restarted started again; the logs are in $logs"
exit "$verdict"
