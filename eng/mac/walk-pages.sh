#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Walks the pages of the device test flavor in the iOS simulator (C-0011 section 4,
# docs/design/ios-app-head.md section 10):
#
#   eng/mac/walk-pages.sh [--limit <seconds>] [--budget <seconds>] [--attempts <1|2>]
#                         [--keep-device <file>] <app>
#
#   <app>       the simulator build of tests/device, Paneport.DeviceTest.app
#   --limit     how long the walk may take from its launch to its final line, 420 seconds by default
#   --budget    how long one attempt may take, 1620 seconds (27 minutes) by default
#   --attempts  2 by default: an attempt that ends with the verdict that the simulator or the runner
#               stopped answering (status 75) is followed by one more, on a fresh simulator service;
#               1 turns that off
#   --keep-device
#               after a walk that passed, leaves the simulated iPhone up with the app on it and writes
#               its identifier to the file, for eng/mac/take-native-pictures.sh, which deletes it; the
#               numbers of the services that quiet-simulator.sh stopped go to <file>.stopped
#
# Its status is 0 when every page opened, 75 when the simulator or the runner stopped answering (in
# the last attempt; an app that started too late for its launch is that too), and 1 for everything
# else: a page that failed, a planted page that did not fail as it must, a budget that ran out (but
# for a launch that it ended with no line, no heartbeat, no output
# of the app and no crash report, which is 75 as at the launch's own limit), a tool that failed, and
# the app that ended at once after the simulator was recovered (a kill by code signing looks the same).
#
# It makes a simulated iPhone of its own from a runtime that the selected Xcode already has and
# deletes it at the end. It never downloads a runtime. The app opens the pages itself, when its
# launch has the argument --page-walk (tests/device/PageWalk.cs), and prints a line before a page
# opens, a line with its result, and a final line, to standard output and to the file
# Library/Caches/Paneport/page-walk.txt in its data container. The verdict comes from the file's
# lines and the time limit, never from the exit status of simctl or from the app's output, which can
# lose its last lines when the app ends quickly. The walk fails when a page fails, when the app ends
# early (simctl's end) and when the final line does not come, and the script then names the last page
# that was opened and prints what the simulator recorded about a crash, and the app's heartbeat
# (walk-heartbeat.txt, a line a second), which says what the UI thread did when the app stopped.
# A launch with no final line and a page opened is also reported with what the last line of the heartbeat
# says when the UI thread had not run its ping for 5 s or more (the age, and the marked call that the UI
# thread was in, if any), and not as a walk that did not start; a last line that is older than 5 s at the
# launch's end is reported as that and not taken for the UI thread's state.
#
# Before the walk it launches the app with planted pages, each of which must fail in its own way
# and be named, so that a walk that can no longer fail is found. Bash 3.2 (C-0010 section 1).
#
# Before it makes the simulated iPhone it prints what holds the machine's memory. On GitHub's runner,
# and nowhere else, it also ends the build servers that the job left and turns Spotlight's indexing off
# (see "The memory before the simulator" in the code).
#
# THE SUPERVISOR AND THE ATTEMPTS. The script that is started only supervises: it runs the walk as a
# child process, an attempt, and when the first attempt ends with status 75 it ends what is left of the
# simulator (the simulated iPhone's host processes and the simulator service, 100 s at most) and runs
# the walk a second and last time with a fresh budget, without the self-check of the bounds, the part
# that frees memory and the signatures if the first attempt finished them. Every other status is final at once, so a page
# that failed and a planted page that did not fail as it must are never tried again. Everything below
# describes one attempt; "the run" and "the script" in it are the attempt. See "The supervisor" in the
# code for the rule and its self-check.
#
# The self-check runs before everything else of the run (and a second part, on fixed samples of the
# pure helpers, before the first planted launch). It proves, in about 5 s, with no simulator, that
# bounded ends a command that ignores TERM, that capped cuts a bound to what the budget has left, that
# run_bounded ends a command that outlives its bound and passes a quick one through with its status,
# that hard_capped gives the smaller of its bound and what the budget has left and never less than
# 5 s, that the budget outcome is reached and reported (over_budget runs in a subshell whose fail only
# prints and exits 42, so the real fail and clean_up do not run), and that never_started,
# simctl_only and of_an_earlier_launch answer fixed samples right. A check that breaks fails the walk
# with a line that names it.
# find_lines has no check: it needs the simulator. The part that frees memory has a check of its own, of
# about 6 s, before it runs (free_memory_check).
#
# Nothing in the script may block without a bound. Every call of simctl, and the calls of xcrun
# (the SDK version), plutil and codesign, runs through bounded(), which ends it with TERM and then
# KILL when its bound passes (60 s for the three that are not simctl, each codesign call too). A call
# that its bound ends takes up to 12 s more (a poll of 1 s, a grace of 5 s after TERM, up to 5 s after
# KILL, a poll of 1 s), and that is counted below. Those seconds are the shell's own: the polls and the
# graces wait with a builtin (pause, a read -t on a FIFO), the time in a line comes from SECONDS (clock),
# the helpers for the budget print nothing that a command substitution would have to fork for, and the
# pkill that signals a call's children is started in the background and never waited for, because on
# a wedged simulator the start of a process takes seconds or hangs (job 155685620929: the 17 s of the
# end of a call took 366 s). A simulator that stopped answering (a launch that
# never started the app and left no line, no heartbeat and no crash report, or an install that its
# bound of 300 s ended) is shut down, booted again and given the app again, once per run, and the launch
# is made once more, if the budget allows (best effort: at most 640 s for the recovery, and a launch of at most 220 s,
# which the runtime test below checks against what the budget has left); a launch that wrote a line, a
# heartbeat or a crash report is never made again. When the recovery does not happen or does not help,
# the verdict says "the simulator stopped answering" and why, which is not a page that failed or an app
# that crashed. The whole run has a budget (1620 s), of which the last 330 s are a
# reserve for the report and clean_up. No wait that starts goes past the budget: a call that runs
# through run_bounded gets the smaller of its bound and what the budget has left less the reserve
# (capped); a launch ends when that is spent, whatever limit it has; find_lines has the smaller of
# 60 s, the limit that is left of its launch and what the budget has left, but not less than 5 s,
# because it never fails the run and the diagnostics use it after the budget ran out; and what runs
# after a launch's outcome is known (simctl terminate 20 s, ending the launch's simctl 10 s, the wait
# for a crash report) gets the smaller of its bound and what is left of the whole budget
# (hard_capped), not less than 5 s. A launch that ends with the app running and no final line (late,
# or the budget) first captures, before the terminate, the app's host processes, a 3 s sample of the
# first one's main thread and a few lines of the machine (top, vm_stat, sysctl, df), and then ends
# every one of those processes that the terminate left with KILL. The capture has a deadline of its
# own of 91 s of the clock, and a step of it starts only if its worst case fits in what is left of
# that and of the budget after what follows the capture (217 s), and is skipped with a line that says
# so if not; the checks start no process. The calls of clean_up have fixed
# bounds (40 s each for shutdown and delete, and 10 s to find the device's host processes, which it
# ends with KILL when one of the two timed out). Worst case in the reserve, each call that is ended
# counted with its 12 s: the capture 91 s (bounds 5, 12, 8, 4, 4 and 4 s, with a grace of 2 s that
# makes each overrun 9 s), terminate 32, the end of the launch's simctl 17, the kill of the app 1, the
# report of over_budget 40 (the container 17, the crash report wait 7, the listing of the simctl
# processes, a ps with a bound of 5 s and a grace of 2, 14, the rest 2), clean_up 127 (52, 52, 22 and
# the kills 1): 308 s, and 320 s with the overrun of the call that the budget cut. That is inside the
# reserve of 330 s. The capture takes about 12 s in the usual case. When the budget runs
# out the script fails on its own, names what it was doing, prints what it has and the simctl
# processes that still run, and exits, so that clean_up runs. Bounds count the clock, not the passes
# of a loop.
#
# WHAT ELSE STARTS A PROCESS, and why it is not bounded. The calls that ask the simulator or list the
# machine's processes can hang, and each has a bound: simctl, pgrep, ps, sample, top and the other
# calls of the capture. The rest read or write regular files only (grep, sed, tail, head, cat, awk,
# cut, wc, stat, find in the crash reports' folder, find, du and sort on the app, jq on a file, touch,
# rm, basename), so they cannot wait on a stuck process; they can only start late on a starved runner,
# which no bound of the script can help and the watchdog below covers. id, hostname, mktemp, mkfifo and
# date run once, at the start.
#
# A launch that never started the app is ended early. Each launch looks once, 90 s after it was made
# (start_check; the look for the container before the launch does not count), whether the walk wrote a
# line, the app a heartbeat and a bounded pgrep (5 s, 17 with the overrun) finds a host process of the
# app; with none of the three it ends at once and counts as
# a launch that never started, so that the recovery has the budget it needs. A pgrep that times out or
# fails, a process, a line or a heartbeat make it wait on to the launch's own limit. An app that starts
# only while its launch is being ended is judged by what it left: a final line decides, a failed page of
# the walk or a crash report is a failure, and with none of them, even with a heartbeat and no line, the
# verdict is that the simulator stopped answering in time (75). The first planted launch (480 s) would otherwise spend its whole limit on an app
# that is not there (PR #169: the wedges of jobs 155577052194, 155586737370 and 155403212348 were such
# launches) and leave about 650 s, short of what the recovery and its launch need. What follows an
# early end or any other never started launch is kept cheap: after it (and after a launch whose simctl
# could not be ended, or one that ended with the data container never found) every find_lines call, in
# launch_once and in explain, has the floor of 5 s (lookup_cap, 17 s with the overrun), explain does not
# look for the app's logs (no container), and the wait for a crash report is 0 (20 s only when the app
# ended at once). A launch that started keeps the full lookups and explanations.
#
# WHAT IS GUARANTEED AND WHAT IS BEST EFFORT. Guaranteed: the verdict before the step's limit (the
# watchdog below), that a launch that started (a line, a heartbeat or a crash report) is never made
# again, but for one that the script itself cut while the app started (early_cut: no failed page of the
# walk and no crash report), and that no real failure is hidden behind the recovery or the second attempt. Best effort:
# the recovery and the second attempt. Whether it
# fits in the budget cannot be promised: the time before the first planted launch varies (boot about
# 84 s, install 72 to 160 s, and the script's own checks, so about 160 to 250 s are spent when the first
# launch starts, and since 2026-12-23 some 12 s more for the memory and its check), and a recovery early
# in the run may leave too little for the rest of the walk. That is accepted: when the recovery is
# refused or fails, the run ends at once with the verdict that the simulator stopped answering and why
# (no further launch is made on a simulator that is wedged).
#
# TYPICAL FIGURES (seconds), from the code. From the start of the first planted launch to the test in
# launch() that decides on the recovery, for a simulator that answers nothing, the path is: the look for
# the container before the launch (60 s, 72 with the overrun; it hangs after many good installs too),
# the lookups of the launch until start_check (find_lines in launch_once, the last starting at 89 s with
# the floor of 5 s, up to 106 with the overrun of a call that its bound ends), the check (app_absent, 5 s
# and 12 of overrun), terminate (hard_capped 20, 32 with the overrun), the end of the launch's simctl
# (stop_process, 17), and find_lines after the launch (lookup_cap 5, 17); explain skips the app's logs
# (no container) and does not wait for a crash report (crash_wait 0): up to 263 s, usually about 110 to 180.
# The recovery (recover_simulator) is 639 s at worst, counted as recovery_worst (640): shutdown 40 + 12,
# the kill of the device's host processes 10 + 12 + 1, bootstatus 240 + 12, install 300 + 12. It is
# usually far shorter (a boot of 84 s and an install of 72 to 160 s).
#
# THE RUNTIME TEST decides, with what the budget really has left. In launch(), after a launch that never
# started the app, the recovery is made only if
#
#   budget_left >= recovery_worst + relaunch_limit + relaunch_overrun + recovery_margin
#
# (640 + 220 + 17 + 60 = 937 s), the variables that the code uses: the recovery at its worst, the
# relaunch's limit (at most relaunch_limit), what the relaunch can take beyond its limit (the poll's
# last find_lines, the floor of 5 s and the overrun of 12), and a margin, which also covers the look for
# the container before the relaunch (5 s and 12). budget_left is the budget
# less the reserve and what has passed. Otherwise the verdict says so and nothing is recovered. With
# typical figures (1290 s less about 160 to 250 s before the launch and about 110 to 180 s on the
# path) about 860 to 1020 s are left; the installs of 2026-12-21 took 118 to 279 s, which leaves less.
# So the recovery is often refused, and then the second attempt does its work; the test, not a promise,
# decides. A launch that reaches its limit spends more (the capture of a stuck app, 91 s) and is not
# recovered unless the test passes.
#
# The launch after the recovery is never ended early (nothing is left to recover it), and the early
# check is reasoned, not measured, see start_check. The recovery runs for
# a launch that never started the app (the early end, or the limit with no line, heartbeat or crash
# report), for one whose simctl could not be ended, and for "the app ended before the walk started"
# only when the launch's output is simctl's own (simctl_only: the first non-empty line is a header of
# simctl: "An error was encountered", "xcrun: error:", "simctl: ", "Unable to lookup/launch/boot/install"
# or a Domain= line of CoreSimulator, and then every line after it counts as simctl's detail), or
# nothing; an app that ran and printed, even "Failed to load the store", keeps that verdict.
#
# A runner that is starved can take minutes to start one process (PR #167, 2026-12-19: calls with
# bounds of 5, 12 and 8 s were reported 7, 8 and 6 minutes apart, and the step ended at its timeout
# with no verdict), so the script may see a bound pass late, whatever it counts. A watchdog, a loop of
# the shell's own started at the beginning, therefore sends USR1 to the attempt when the budget and 90 s
# have passed (1710 s): the handler prints the verdict with builtins only, as the simulator or the
# runner stopped answering and in what the script was doing, and exits with status 75, which runs
# clean_up with bounds of 15 s; and the watchdog ends the attempt with KILL at the budget and 360 s
# (1980 s, up to 7 s more: the loop polls every 5 s and waits 2 s before the KILL, so the USR1 can be up
# to 5 s late and the KILL 7 s, 1987 s), which the supervisor counts as the same verdict. The watchdog
# waits with the builtin too.
#
# THE WORST END OF BOTH ATTEMPTS MUST STAY AT LEAST 8 MINUTES BELOW THE timeout-minutes OF THE STEP
# THAT RUNS THIS SCRIPT (.github/workflows/ci.yml, now 76 minutes, with --budget 1620 given there):
# 2 * (budget + 360 + 7) + 100 s, the watchdog's KILL of each attempt (with its 7 s of poll) and the end
# of the simulator between them, which is 4074 s, and 76 minutes are 4560 s, 486 s more. A step that the runner has to kill
# leaves the runner stuck in its post steps and the job's log is lost (PR #140, 2026-12-18, at 30
# minutes), whereas a script that fails on its own leaves the log.

set -euo pipefail

say() {
    printf 'walk-pages: %s\n' "$*"
}

# An annotation of GitHub Actions: annotate <error|warning> <text>. Builtins only.
annotate() {
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        printf '::%s title=Simulator walk::%s\n' "$1" "$2"
    fi
}

fail() {
    annotate error "$*"
    printf 'walk-pages: %s\n' "$*" >&2
    exit 1
}

# The verdict that the simulator or the runner stopped answering, and only that one, ends an attempt
# with status 75 (EX_TEMPFAIL of sysexits.h), which the supervisor below takes for the one case that a
# fresh simulator service may cure. It is a warning and not an error when another attempt follows, so
# that a run that passes at its second attempt still shows what happened to its first. Builtins only,
# because the watchdog's handler calls it.
wedged_status=75
attempt=${PANEPORT_WALK_ATTEMPT:-}
fail_wedged() {
    if [ -n "$attempt" ] && [ "$attempt" -lt "$attempts" ]; then
        annotate warning "$* (Attempt $attempt of $attempts; the walk is made once more with a fresh simulator service.)"
    else
        annotate error "$*"
    fi
    printf 'walk-pages: %s\n' "$*" >&2
    exit "$wedged_status"
}

usage="usage: eng/mac/walk-pages.sh [--limit <seconds>] [--budget <seconds>] [--attempts <1|2>] [--keep-device <file>] <app>"
limit=420
budget=1620
attempts=2
keep_device=
# What clean_up and the report need after the budget, in seconds. A call gets no more than what is
# left of the budget less this.
reserve=330
app=
while [ $# -gt 0 ]; do
    case "$1" in
        --limit)
            [ $# -ge 2 ] || fail "$usage"
            limit=$2
            shift 2
            ;;
        --budget)
            [ $# -ge 2 ] || fail "$usage"
            budget=$2
            shift 2
            ;;
        --attempts)
            [ $# -ge 2 ] || fail "$usage"
            attempts=$2
            shift 2
            ;;
        --keep-device)
            [ $# -ge 2 ] || fail "$usage"
            keep_device=$2
            shift 2
            ;;
        -*) fail "unknown option $1; $usage" ;;
        *)
            [ -z "$app" ] || fail "$usage"
            app=$1
            shift
            ;;
    esac
done
[ -n "$app" ] || fail "$usage"
case "$limit" in
    '' | *[!0-9]*) fail "--limit must be a number of seconds, not $limit." ;;
esac
case "$budget" in
    '' | *[!0-9]*) fail "--budget must be a number of seconds, not $budget." ;;
esac
# One attempt, or two: the limits of the step and the job in ci.yml are counted for two.
case "$attempts" in
    1 | 2) ;;
    *) fail "--attempts must be 1 or 2, not $attempts." ;;
esac
case "$attempt" in
    '' | 1 | 2) ;;
    *) fail "PANEPORT_WALK_ATTEMPT must be 1 or 2, not $attempt; only the script itself sets it." ;;
esac
# Nine digits at most, so that the arithmetic below cannot overflow.
case ${#limit} in
    [1-9]) ;;
    *) fail "--limit must have at most 9 digits." ;;
esac
case ${#budget} in
    [1-9]) ;;
    *) fail "--budget must have at most 9 digits." ;;
esac
# Base 10, so that a value such as 0900 is not read as octal.
limit=$((10#$limit))
budget=$((10#$budget))
[ "$budget" -gt "$reserve" ] || fail "--budget must be more than the reserve of $reserve s."
budget_start=$SECONDS
[ -f "$app/Info.plist" ] || fail "$app is not an app bundle."

# --- The shell's own wait and clock -------------------------------------------------------------

# A simulator that is wedged makes the start of a process slow (PR #169's run: about 10 s for each) or
# hangs it, and a bound that is timed with "sleep 1" or stamped with "date" is then as late as those
# are: on 2026-12-19 (job 155685620929) the end of a simctl install that its bound of 300 s had ended,
# which is counted at 17 s at most, took 366 s, and that alone kept the recovery from fitting. So the
# waits and the clock of every bound are the shell's own, and start no process:
#
# - pause <seconds> waits with "read -t" on a FIFO that the script keeps open for reading and writing
#   on descriptor 9 and that nobody writes to, so that the read can only time out. The FIFO is made
#   once, here, in the script's work folder, which clean_up removes. Bash 3.2 takes whole seconds only.
#   When the FIFO cannot be made or opened, or when pause_check finds that the read does not wait,
#   pause falls back to sleep, and a line says so.
# - clock sets stamp to the UTC time and epoch to its seconds from the one reading of date below and
#   SECONDS, with arithmetic (stamp_of, the days-to-date rule of the proleptic Gregorian calendar).
#   It is within a second of date, and bash 3.2 has no time format of its own for printf.
#
# mktemp, mkfifo and date are three process starts before the watchdog, which waits with pause, can
# start; the budget counts from before them (budget_start), so the watchdog's times do not move.
work=$(mktemp -d)
pause_builtin=
if mkfifo "$work/pause" 2> /dev/null && { exec 9<> "$work/pause"; } 2> /dev/null; then
    pause_builtin=1
else
    say "no FIFO for the shell's own wait could be made; the waits use sleep."
fi
pause() {
    local unused
    if [ -n "$pause_builtin" ]; then
        read -r -t "$1" -u 9 unused || true
    else
        sleep "$1"
    fi
}

# Whether pause really waits: three waits of 1 s must take 2 s of SECONDS or more (3, less the second
# that was already running at the start). A read that returns at once would turn every poll loop into
# a spin and every grace into nothing, so pause then falls back to sleep, with a line that says so.
pause_check() {
    local begun=$SECONDS
    local took
    local with="the shell's own read -t"
    [ -n "$pause_builtin" ] || with=sleep
    pause 1
    pause 1
    pause 1
    took=$((SECONDS - begun))
    if [ "$took" -ge 2 ]; then
        say "three waits of 1 s with $with took $took s."
    elif [ -n "$pause_builtin" ]; then
        say "three waits of 1 s with $with took $took s, so it does not wait here; the waits use sleep."
        pause_builtin=
    else
        fail "Three waits of 1 s with sleep took $took s, so the script cannot time its bounds."
    fi
}

clock_base=$(date -u +%s)
case "$clock_base" in
    '' | *[!0-9]*) fail "date gave no time in seconds: $clock_base" ;;
esac
clock_at=$SECONDS
stamp=
epoch=0
# Sets stamp to "YYYY-MM-DD HH:MM:SS" for <seconds since 1970>, in UTC. The year starts in March for
# the count, so that the leap day is its last day: 719468 days lie between 0000-03-01 and 1970-01-01,
# 146097 days are 400 years, and a month of that year starts (153 * month + 2) / 5 days into it.
stamp_of() {
    local days=$(($1 / 86400 + 719468))
    local rest=$(($1 % 86400))
    local era=$((days / 146097))
    local day_of_era=$((days - era * 146097))
    local year_of_era=$(((day_of_era - day_of_era / 1460 + day_of_era / 36524 - day_of_era / 146096) / 365))
    local day_of_year=$((day_of_era - (365 * year_of_era + year_of_era / 4 - year_of_era / 100)))
    local month=$(((5 * day_of_year + 2) / 153))
    local day=$((day_of_year - (153 * month + 2) / 5 + 1))
    local year=$((year_of_era + era * 400))
    if [ "$month" -lt 10 ]; then
        month=$((month + 3))
    else
        month=$((month - 9))
        year=$((year + 1))
    fi
    printf -v stamp '%04d-%02d-%02d %02d:%02d:%02d' "$year" "$month" "$day" \
        $((rest / 3600)) $((rest % 3600 / 60)) $((rest % 60))
}
clock() {
    epoch=$((clock_base + SECONDS - clock_at))
    stamp_of "$epoch"
}
# The rule above against five known times, among them both sides of two leap days and a year's last
# second.
clock_check() {
    local pair
    for pair in "0|1970-01-01 00:00:00" "951782399|2000-02-28 23:59:59" "951782400|2000-02-29 00:00:00" \
        "1709251200|2024-03-01 00:00:00" "1798761599|2026-12-31 23:59:59"; do
        stamp_of "${pair%%|*}"
        [ "$stamp" = "${pair#*|}" ] || fail "The script's clock gave $stamp for ${pair%%|*} s, not ${pair#*|}."
    done
}
clock_check

# --- The bounds ---------------------------------------------------------------------------------

# TERM or KILL to the direct children of a process: signal_children <TERM|KILL> <pid>. pkill lists the
# processes of the machine, which can take long or hang when one of them is stuck, so it is started in
# the background and never waited for: it costs the script no time, and one that hangs is left behind
# (the runner is discarded after the job). The process itself is signalled and checked with the
# builtin kill, by the callers.
signal_children() {
    pkill "-$1" -P "$2" > /dev/null 2>&1 &
}

# Ends a process that was started in the background: TERM to it and to its children, then KILL after
# a grace of <seconds>, then reaps it. Waits at most 5 s more after the KILL, so that a process that
# the kernel will not end cannot block the script. Returns 1 when it is still there. It starts no
# process that it waits for: the waits are pause, the checks the builtin kill -0, and the pkill of the
# children runs in the background (signal_children).
#
# The children are signalled first and the process after them, because a process that dies before
# pkill has listed it leaves its children to the init process, where nothing signals them any more
# (reproduced in WSL: a "bash -c 'sleep 77'" that was ended at once left its sleep in 5 of 5 runs). So
# at each of the two stages the script waits for the pkill it started, with the builtin clock and
# pause, for at most 2 s (at most half of the grace, rounded down, so the target keeps most of it; none
# with a grace of 1), and then signals the process, whether the pkill is done or hangs. That wait
# belongs to the stage's own time (the grace counts from before it, the 5 s after the KILL too), so the
# whole takes the grace, 5 s and a second of each of its two loops at most (12 s with the grace of 5,
# 9 s with 2, 17 s with 10), by the shell's own clock, whatever the machine needs to start a process.
#
# It signals the process and its direct children only (pkill -P), which is enough: xcrun execs simctl
# and a backgrounded subshell is the command itself, so the process that was started is the one that
# waits, and a helper that it started in turn is not signalled. Such a grandchild can outlive the
# call and only the listing of over_budget would show it; the runner is discarded after the job.
stop_process() {
    local pid=$1
    local grace=$2
    local begun=$SECONDS
    local listed
    listed=$((grace / 2))
    [ "$listed" -le 2 ] || listed=2
    signal_children TERM "$pid"
    await_listing $! "$begun" "$listed"
    kill -TERM "$pid" 2> /dev/null || true
    while kill -0 "$pid" 2> /dev/null && [ $((SECONDS - begun)) -lt "$grace" ]; do
        pause 1
    done
    if kill -0 "$pid" 2> /dev/null; then
        begun=$SECONDS
        signal_children KILL "$pid"
        await_listing $! "$begun" 2
        kill -KILL "$pid" 2> /dev/null || true
        while kill -0 "$pid" 2> /dev/null && [ $((SECONDS - begun)) -lt 5 ]; do
            pause 1
        done
    fi
    if kill -0 "$pid" 2> /dev/null; then
        return 1
    fi
    wait "$pid" 2> /dev/null || true
}

# Waits until the background pkill <pid> is done or <seconds> have passed since <begun>, by the
# builtin kill -0 and pause.
await_listing() {
    while kill -0 "$1" 2> /dev/null && [ $((SECONDS - $2)) -lt "$3" ]; do
        pause 1
    done
}

# The seconds that TERM has to end a command before KILL. The self-check shortens it.
kill_grace=5

# Set by bounded when a call could not be ended even with KILL, which a wedged simulator does.
unended=
# What the script is doing, for the watchdog's verdict and the recovery's.
phase="starting"

# Runs a command with a bound in seconds: bounded <what> <seconds> <stdout file> <stderr file> <command...>.
# A file "-" leaves that stream as it is, and the stderr file "=" means the stdout file. It checks the command each second and, when the bound
# passes, ends it (stop_process), says in one line which call timed out and after how long, and
# returns 124. Otherwise it returns the command's status. No "timeout" command exists on macOS.
# The command is the only process that it starts: the poll waits with pause, and the time in the line
# is the script's own clock. bounded_pid is the command while it runs, so that clean_up can end a call
# that the watchdog's verdict cut short.
bounded_pid=
bounded() {
    local what=$1
    local seconds=$2
    local out=$3
    local err=$4
    local pid
    local begun=$SECONDS
    local status=0
    shift 4
    case "$out|$err" in
        "-|-") "$@" & ;;
        "-|"*) "$@" 2> "$err" & ;;
        *"|-") "$@" > "$out" & ;;
        *"|=") "$@" > "$out" 2>&1 & ;;
        *) "$@" > "$out" 2> "$err" & ;;
    esac
    pid=$!
    bounded_pid=$pid
    while kill -0 "$pid" 2> /dev/null; do
        if [ $((SECONDS - begun)) -ge "$seconds" ]; then
            clock
            say "$stamp UTC: $what timed out after $seconds s; ending it."
            if ! stop_process "$pid" "$kill_grace"; then
                say "$what could not be ended."
                unended=1
            fi
            bounded_pid=
            return 124
        fi
        pause 1
    done
    bounded_pid=
    wait "$pid" || status=$?
    return "$status"
}

# --- The supervisor -----------------------------------------------------------------------------

# The script as it is started (no PANEPORT_WALK_ATTEMPT in its environment) only supervises: it runs
# the walk, all of what follows this section, as a child process of its own, an attempt, and looks at
# nothing but the attempt's status.
#
# - 75 (fail_wedged: the simulator or the runner stopped answering, which says nothing of a page) from
#   the first attempt of two: it ends what is left of the simulator (end_simulator), says so in one
#   line, and runs the walk a second and last time, with a new simulated iPhone and a fresh budget.
#   The status of the second attempt is final, 75 included.
# - Any other status is final at once: 0, and 1 for a page that failed, a planted page that did not
#   fail as it must and every other failure, so no retry can hide one of those. A wedge is not hidden
#   either: the first attempt's verdict and evidence stay in the log, and it is a warning annotation.
# - An attempt that its own watchdog had to end with KILL has printed no verdict; the watchdog leaves
#   a file that says so, and the supervisor then says the verdict in its place and counts it as 75.
#   A KILL from anywhere else (status 137 without the file) is final.
#
# The second attempt does not repeat what the first one finished and what cannot differ: the self-check
# of the bounds (the same script minutes before), the part that frees memory, with its check (the build
# servers are gone and the indexing is off), and the signatures (the same files). Each leaves a file
# in the supervisor's folder when it is done, and the second attempt says that it skips it. All start
# processes on a machine that is still loaded, and the first and the last ended second attempts that had
# not yet asked for a simulator: the self-check's 15 s in jobs 157113388604 and 156895030292, and in job 157123587883 a
# codesign after 7 minutes of signing.
#
# Three of about ten runs of the ios job on 2026-12-19 failed on a simulator that was wedged
# (jobs 155685620929, 155706136272 and 155695098168), each rerun on a fresh runner passed, and the
# recovery inside an attempt did not fit in what the budget had left in any of them.
#
# Each attempt has its own budget and its own watchdog, which signals the attempt's process ($$ of the
# child) and never the supervisor. The supervisor has no budget of its own and needs none: it waits
# for an attempt with the builtin wait, and an attempt ends at its budget and 360 s at the latest (the
# watchdog's KILL); end_simulator is bounded (100 s). So with two attempts the script ends at
# 2 * (budget + 360 + 7) + 100 s at the latest (the 7 s are the watchdog's poll of 5 s and its pause
# of 2 s), 4074 s with the budget of 1620, which the step's
# timeout-minutes in ci.yml must cover with 8 minutes to spare. --attempts 1 turns the retry off; use
# it on a Mac whose other simulators must survive, because end_simulator ends the simulator service.
attempt_pid=
run_attempt=start_attempt
restart=end_simulator

# Runs the walk as a child and returns its status: start_attempt <number>.
attempt_script=$0
start_attempt() {
    PANEPORT_WALK_ATTEMPT=$1 PANEPORT_WALK_STATE=$work "$BASH" "$attempt_script" \
        --limit "$limit" --budget "$budget" --attempts "$attempts" ${keep_device:+--keep-device "$keep_device"} "$app" &
    attempt_pid=$!
    wait "$attempt_pid"
}

# kill -9 to every process that the file names, one pid a line. Sets ended to how many it reached.
ended=0
kill_listed() {
    local pid
    ended=0
    while IFS= read -r pid; do
        case "$pid" in
            '' | *[!0-9]*) continue ;;
        esac
        kill -9 "$pid" 2> /dev/null && ended=$((ended + 1))
    done < "$1"
    return 0
}

# Ends the services that quiet-simulator.sh stopped, whose numbers are in the folder, and that outlived the simulated
# iPhone. A stopped process does not end by itself, and it would keep its memory. Not before the shutdown
# (quiet-simulator.sh).
end_the_stopped() {
    [ -s "$1/stopped.txt" ] || return 0
    kill_listed "$1/stopped.txt"
    rm -f "$1/stopped.txt"
}

# Ends the services of iOS that outlive their simulated iPhone, which would keep the Mac busy and its memory full.
# Their programs lie in the runtime and not in the folder of the simulated iPhone, so end_simulator does not find
# them there. The services of every other one on this Mac go too, so only GitHub's runner gets this. The ps has a
# bound of 20 s, and 9 more when it is ended; the rest is the shell's own.
end_the_orphans() {
    local pid
    local program
    local count=0
    : > "$work/processes.txt"
    bounded "ps the services" 20 "$work/processes.txt" /dev/null ps -axo pid=,comm= || true
    while read -r pid program; do
        case "$program" in
            */RuntimeRoot/*) kill -9 "$pid" 2> /dev/null && count=$((count + 1)) ;;
        esac
    done < "$work/processes.txt"
    say "$count services of iOS had outlived the simulated iPhone and are ended."
}

# Ends what attempt <number> left of the simulator: the host processes of its simulated iPhone, whose
# identifier the attempt wrote to the supervisor's folder when it made the device, and the simulator
# service, com.apple.CoreSimulator.CoreSimulatorService, which launchd starts again for the next
# simctl call. Both are found with one bounded pgrep -f (75 s, and the grace of 2 s makes a call that is
# ended 9 s longer) and ended with the builtin kill -9; nothing here asks the simulator service for
# anything, because it may answer nothing (the shutdown and the delete of job 155685620929's clean_up
# both timed out). A pgrep that times out or finds nothing is said, and the second attempt runs anyway.
# Until 2026-12-22 there were two calls of 10 s each. Both timed out in jobs 157123587883, 157113388604
# and 156895030292, so nothing was ended and the second attempt failed beside the wedged device, before
# it had one of its own; in the three jobs of 2026-12-21 where the look answered, the second attempt
# passed (157035255603, 156809511271 and 156825110627).
# Worst case: pause_check 4, the pgrep 84, the kills 1, and 5 s for launchd to see the service gone:
# 94 s, counted as 100. On GitHub's runner the services that outlived it take up to 29 s more.
end_simulator() {
    local device=
    local pattern='com\.apple\.CoreSimulator\.CoreSimulatorService'
    local saved_grace=$kill_grace
    kill_grace=2
    pause_check
    if [ -f "$work/device-$1" ]; then
        IFS= read -r device < "$work/device-$1" || true
    fi
    case "$device" in
        *[!0-9A-Fa-f-]*) device= ;;
    esac
    [ -z "$device" ] || pattern="$pattern|CoreSimulator/Devices/$device"
    : > "$work/pids.txt"
    bounded "pgrep the simulator's processes" 75 "$work/pids.txt" /dev/null pgrep -f "$pattern" || true
    end_the_stopped "$work"
    kill_listed "$work/pids.txt"
    if [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
        end_the_orphans
    fi
    kill_grace=$saved_grace
    if [ "$ended" -eq 0 ]; then
        say "no process of the simulator was found to end; the next attempt runs anyway."
    fi
    say "ended $ended processes of the simulator service and of the simulated iPhone with kill -9."
    pause 5
}

# Runs the attempts and returns the final status. Its callers test its status, so "set -e" does not
# hold in it, and every status is taken explicitly.
supervise() {
    local number=1
    local status
    while :; do
        status=0
        "$run_attempt" "$number" || status=$?
        attempt_pid=
        if [ "$status" -eq 137 ] && [ -s "$work/watchdog-kill-$number" ]; then
            say "attempt $number of $attempts printed no verdict: its own watchdog had to end it with KILL, $((budget + 360)) s after its start. The simulator or the runner stopped answering; this says nothing of a page of the app."
            status=$wedged_status
            if [ "$number" -ge "$attempts" ]; then
                annotate error "The simulator or the runner stopped answering: the walk's watchdog had to end attempt $number of $attempts with KILL, $((budget + 360)) s after its start."
            fi
        fi
        if [ "$status" -ne "$wedged_status" ] || [ "$number" -ge "$attempts" ]; then
            [ "$number" -eq 1 ] || say "attempt $number of $attempts ended with status $status, which is final."
            return "$status"
        fi
        clock
        say "$stamp UTC: attempt $number of $attempts ended with status $status (the simulator or the runner stopped answering, which says nothing of a page); ending what is left of the simulator and walking once more, with a fresh simulator service, a new simulated iPhone and a fresh budget of $budget s."
        "$restart" "$number"
        number=$((number + 1))
    done
}

# The supervisor's rule, tried with attempts that only return a status: stub_attempt takes the next of
# stub_statuses (a "k" after 137 leaves the watchdog's file), and stub_restart counts. Each case is
# "<attempts>|<statuses>|<final status>|<attempts run>|<restarts>". It starts a few processes (sleep, rm and a stub script) and
# takes no time, so it runs before every walk.
stub_statuses=
stub_runs=0
stub_restarts=0
stub_attempt() {
    local status=${stub_statuses%% *}
    stub_statuses=${stub_statuses#* }
    stub_runs=$((stub_runs + 1))
    case "$status" in
        *k)
            echo killed > "$work/watchdog-kill-$1"
            status=${status%k}
            ;;
    esac
    return "$status"
}
stub_restart() {
    stub_restarts=$((stub_restarts + 1))
}
supervisor_check() {
    local saved_attempts=$attempts
    local tried
    local fields
    local status
    local count=0
    run_attempt=stub_attempt
    restart=stub_restart
    for tried in "2|75 0|0|2|1" "2|75 75|75|2|1" "2|75 1|1|2|1" "2|1 0|1|1|0" "2|0 0|0|1|0" \
        "1|75 0|75|1|0" "1|1 0|1|1|0" "1|0 0|0|1|0" "2|137k 0|0|2|1" "2|137 0|137|1|0" \
        "2|75 137k|75|2|1" "1|137k 0|75|1|0" "2|124 0|124|1|0" "2|143 0|143|1|0"; do
        IFS='|' read -r attempts stub_statuses fields <<< "$tried"
        stub_statuses="$stub_statuses "
        stub_runs=0
        stub_restarts=0
        status=0
        : > "$work/watchdog-kill-1"
        : > "$work/watchdog-kill-2"
        supervise > /dev/null 2>&1 || status=$?
        if [ "$status|$stub_runs|$stub_restarts" != "$fields" ]; then
            attempts=$saved_attempts
            fail "The supervisor's self-check failed for $tried: status, attempts and restarts were $status|$stub_runs|$stub_restarts."
        fi
        count=$((count + 1))
    done
    : > "$work/watchdog-kill-1"
    : > "$work/watchdog-kill-2"
    attempts=$saved_attempts
    run_attempt=start_attempt
    restart=end_simulator
    # The real helpers, once each: kill_listed on a file that names a sleeping process (it ends it and
    # counts 1; a name that is no number is skipped), and start_attempt on a one-line script that ends
    # with the status of a wedge, which it must return.
    local sleeper
    sleep 60 &
    sleeper=$!
    printf '%s\nnot-a-pid\n' "$sleeper" > "$work/listed.txt"
    kill_listed "$work/listed.txt"
    wait "$sleeper" 2> /dev/null || true
    if [ "$ended" -ne 1 ] || kill -0 "$sleeper" 2> /dev/null; then
        fail "The supervisor's self-check failed: kill_listed reached $ended processes and the sleeper is $(kill -0 "$sleeper" 2> /dev/null && echo there || echo gone), not 1 and gone."
    fi
    printf 'exit %s\n' "$wedged_status" > "$work/stub-attempt.sh"
    attempt_script=$work/stub-attempt.sh
    status=0
    start_attempt 1 || status=$?
    attempt_script=$0
    attempt_pid=
    if [ "$status" -ne "$wedged_status" ]; then
        fail "The supervisor's self-check failed: start_attempt returned $status for an attempt that ends with $wedged_status."
    fi
    say "the supervisor's self-check passed ($count cases: only a first attempt that ends with status $wedged_status, or that its watchdog ended, is followed by a second, and --attempts 1 by none)."
}

if [ -z "$attempt" ]; then
    # A signal to the supervisor (the step was cancelled) goes on to the attempt, whose clean_up
    # runs; the supervisor waits for it and leaves with the signal's status.
    supervisor_signalled() {
        trap '' TERM INT HUP
        say "the supervisor got $1; ending the attempt."
        if [ -n "$attempt_pid" ]; then
            kill -TERM "$attempt_pid" 2> /dev/null || true
            wait "$attempt_pid" 2> /dev/null || true
        fi
        exit $((128 + $2))
    }
    trap 'rm -rf "$work"' EXIT
    trap 'supervisor_signalled TERM 15' TERM
    trap 'supervisor_signalled INT 2' INT
    trap 'supervisor_signalled HUP 1' HUP
    supervisor_check
    status=0
    supervise || status=$?
    exit "$status"
fi

# --- One attempt: the watchdog --------------------------------------------------------------------

# From here on the script is one attempt of the walk, a child of the supervisor.
#
# The bounds below are checked by the clock, but a runner that is starved enough takes minutes to start
# one process (PR #167, run 50429388438: calls whose bounds were 5, 12 and 8 s were reported 7, 8 and 6
# minutes apart), so the script may be late to see that a bound has passed, and the step's timeout
# would end it without a verdict. A background loop checks the clock from outside: after the budget
# and 90 s it sends USR1 to the attempt, whose handler prints the verdict with builtins only (it starts
# no process) and exits with status 75, which runs clean_up with short bounds; after the budget and
# 360 s it ends the attempt with KILL. The loop waits 5 s at a time with pause, so it starts no process
# either and clean_up can end it at its very end: the loop keeps running while clean_up runs, so that
# the KILL still comes, and it leaves when the attempt is gone. $$ is the attempt's own process, so the
# watchdog never signals the supervisor.
#
# At the KILL the loop first leaves the file that tells the supervisor who ended the attempt (a
# redirection, no process), then sends TERM to the attempt's children with a pkill that it does not
# wait for, and 2 s later KILL to the attempt. The children get TERM and not KILL because the loop is
# one of them: it ignores TERM, and a KILL to them all would end the loop before it ends the attempt.
#
# pause_check runs first, because the loop keeps the way to wait that it starts with: a read that
# does not wait would make it spin for the whole attempt.
pause_check
launch_pid=
device=
guard_pid=
quiet_pid=
# Set when the watchdog fired, so that clean_up takes short bounds.
hurried=
watchdog_fired() {
    trap '' USR1
    hurried=1
    fail_wedged "The simulator or the runner stopped answering: the run was still going $((SECONDS - budget_start)) s after its start, past its budget of $budget s and 90 s more, while $phase. The machine did not run the script fast enough for its bounds; this says nothing of a page of the app."
}
trap watchdog_fired USR1
main_pid=$$
watchdog_at=$((budget_start + budget + 90))
watchdog_kill=$((budget_start + budget + 360))
(
    trap '' TERM
    while [ "$SECONDS" -lt "$watchdog_at" ]; do kill -0 "$main_pid" 2> /dev/null || exit 0; pause 5; done
    kill -USR1 "$main_pid" 2> /dev/null || exit 0
    while [ "$SECONDS" -lt "$watchdog_kill" ]; do kill -0 "$main_pid" 2> /dev/null || exit 0; pause 5; done
    [ -z "${PANEPORT_WALK_STATE:-}" ] || echo killed > "$PANEPORT_WALK_STATE/watchdog-kill-$attempt"
    signal_children TERM "$main_pid"
    pause 2
    kill -KILL "$main_pid" 2> /dev/null || true
) > /dev/null 2>&1 &
watchdog_pid=$!

# The simulator is recovered (shut down, booted and the app installed again) once per attempt at most.
recovered=0

# What is left of the budget for a call, less the reserve, in seconds, in remaining. Zero or less:
# none. This and the two below set a variable and print nothing, so that no caller needs a command
# substitution, which is a fork that a starved runner may be slow to make.
remaining=0
budget_left() {
    remaining=$((budget - reserve - (SECONDS - budget_start)))
}

# Sets remaining to <seconds>, or to what budget_left has if that is less. Zero or less when the
# budget is spent.
capped() {
    budget_left
    [ "$remaining" -lt "$1" ] || remaining=$1
}

# For the calls that run after a launch's outcome is known and may use the reserve: sets remaining to
# <seconds>, or to what is left of the whole budget, reserve included, if that is less, but not less
# than 5 s. Nothing that runs after the budget may wait for its full bound.
hard_capped() {
    remaining=$((budget - (SECONDS - budget_start)))
    [ "$remaining" -ge 5 ] || remaining=5
    [ "$remaining" -lt "$1" ] || remaining=$1
}

# The launch whose diagnostics over_budget prints, set while one is in progress, and how long
# show_crash_reports may wait for a report.
launching=
# Whether the evidence of the launch was printed already (explain prints it once per launch).
explained=
crash_wait=60

# The budget ran out: says what the script was doing, prints what it has and the simctl processes
# that still run, and fails, which runs clean_up. The listing reads the arguments of every process,
# which can hang on one that is stuck, so ps has a bound of 5 s (14 s with the overrun of a call that
# is ended with a grace of 2 s) and writes to a file that grep reads.
over_budget() {
    local doing=$1
    clock
    say "$stamp UTC: the budget of $budget s ran out while $doing."
    if [ -n "$launching" ]; then
        crash_wait=5
        explain
    fi
    say "the simctl processes that still run:"
    : > "$work/ps.txt"
    kill_grace=2 bounded "ps" 5 "$work/ps.txt" /dev/null ps -axo pid,etime,command || true
    grep -i 'simctl' "$work/ps.txt" | head -n 20 || true
    # A launch that left no sign of the app is what launch() takes for a simulator that stopped
    # answering when the launch reaches its own limit, and it is the same when the budget ends it first
    # (job 157134294010: the calls of the launch before took 12 minutes, and this one had 70 s). Any
    # sign of the app, a line of its output too, leaves it a failure.
    if [ -n "$launching" ] && [ ! -e "$lines" ] && [ ! -e "$heartbeat" ] && simctl_only "$output" &&
        [ -z "$(crash_reports)" ]; then
        fail_wedged "The simulator or the runner stopped answering: the run's budget of $budget s ran out while $doing, which had left no line, no heartbeat, no output of the app and no crash report."
    fi
    fail "The run's budget of $budget s ran out while $doing."
}

# bounded, with the smaller of its bound and what the budget has left. A call that the budget ended
# fails the run through over_budget; one that its own bound ended returns 124.
run_bounded() {
    local what=$1
    local seconds=$2
    local left
    local status=0
    capped "$seconds"
    left=$remaining
    [ "$left" -gt 0 ] || over_budget "waiting to start $what"
    bounded "$what" "$left" "$3" "$4" "${@:5}" || status=$?
    if [ "$status" -eq 124 ] && [ "$left" -lt "$seconds" ]; then
        over_budget "$what"
    fi
    return "$status"
}

# A device that would not shut down or be deleted leaves its processes, which thrash the runner's post
# steps (PR #143: 16 and 18 minutes): every host process with the device's path in its command line is
# ended with KILL, bounded (10 s, 22 s with the overrun).
end_device_processes() {
    local ended=0
    local leftover
    rm -f "$work/leftover.txt"
    bounded "pgrep the device's processes" 10 "$work/leftover.txt" /dev/null \
        pgrep -f "CoreSimulator/Devices/$device" || true
    if [ -f "$work/leftover.txt" ]; then
        while IFS= read -r leftover; do
            [ -n "$leftover" ] || continue
            kill -9 "$leftover" 2> /dev/null && ended=$((ended + 1))
        done < "$work/leftover.txt"
    fi
    say "ended $ended host processes of the device with kill -9."
}

clean_up() {
    local bound=40
    # A late USR1 must not re-enter the handler, whose fail would exit and cut the clean-up short.
    # The watchdog keeps running until the end of this function, so that its KILL still comes.
    trap '' USR1
    # After the watchdog fired the step has a few minutes left: short bounds.
    [ -z "$hurried" ] || bound=15
    # A call that the exit cut short (the watchdog's verdict comes in the middle of one) is ended at
    # once with the builtin kill: left alone it would keep the step's output open.
    [ -z "$bounded_pid" ] || kill -KILL "$bounded_pid" 2> /dev/null || true
    bounded_pid=
    [ -z "$guard_pid" ] || kill "$guard_pid" 2> /dev/null || true
    [ -z "$quiet_pid" ] || kill "$quiet_pid" 2> /dev/null || true
    if [ -n "$launch_pid" ] && kill -0 "$launch_pid" 2> /dev/null; then
        stop_process "$launch_pid" "$((bound / 4 + 1))" || true
    fi
    if [ -n "$device" ]; then
        local shutdown_status=0
        local delete_status=0
        phase="cleaning up"
        bounded "simctl shutdown" "$bound" /dev/null /dev/null xcrun simctl shutdown "$device" || shutdown_status=$?
        end_the_stopped "${PANEPORT_WALK_STATE:-$work}"
        bounded "simctl delete" "$bound" /dev/null /dev/null xcrun simctl delete "$device" || delete_status=$?
        if [ "$shutdown_status" -eq 124 ] || [ "$delete_status" -eq 124 ]; then
            say "simctl shutdown or delete timed out."
            end_device_processes
        fi
    fi
    # The work folder holds the FIFO of pause, which stays open on descriptor 9 after this, here and
    # in the watchdog. The watchdog ignores TERM, so it is ended with KILL.
    rm -rf "$work"
    [ -z "$watchdog_pid" ] || kill -KILL "$watchdog_pid" 2> /dev/null || true
}
trap clean_up EXIT

# A short run of the helper on this machine, which proves that it ends a command, and one that
# ignores TERM, within seconds; pause_check above showed that the wait that times it really waits.
# A helper that cannot would leave the bounds below worth nothing.
self_check() {
    local begun=$SECONDS
    local status=0
    kill_grace=2 bounded "the self-check" 1 /dev/null /dev/null \
        bash -c 'trap "" TERM; while :; do sleep 1; done' > /dev/null || status=$?
    if [ "$status" -ne 124 ] || [ $((SECONDS - begun)) -ge 15 ]; then
        fail "The bound did not end a command in time (status $status, $((SECONDS - begun)) s)."
    fi
    say "the bound ended a command that ignores TERM in $((SECONDS - begun)) s."
    # A wait is capped by what the budget has left: with 3 s left, a 60 s bound becomes 3 s, and a
    # sleep of 30 s is cut short by it. The real budget is put back afterwards.
    local saved_budget=$budget
    local saved_start=$budget_start
    local cap
    budget=$((reserve + 3))
    budget_start=$SECONDS
    capped 60
    cap=$remaining
    status=0
    begun=$SECONDS
    bounded "the capped self-check" "$cap" /dev/null /dev/null sleep 30 || status=$?
    budget=$saved_budget
    budget_start=$saved_start
    if [ "$cap" -gt 3 ] || [ "$status" -ne 124 ] || [ $((SECONDS - begun)) -ge 15 ]; then
        fail "The budget did not cap a wait (cap $cap s, status $status, $((SECONDS - begun)) s)."
    fi
    say "a bound of 60 s was capped to $cap s by the budget and ended a sleep of 30 s in $((SECONDS - begun)) s."
    self_check_bounds
}

# What the check of the helpers that wrap bounded proves, in a few seconds (about 5), with no
# simulator and no process but sleep and bash: which check broke is named in the failure line. Each
# part that changes the budget does it in a subshell, so that the real budget is never touched and
# the real fail, whose exit would run clean_up, is replaced there by one that prints and exits 42.
self_check_bounds() {
    local first=$SECONDS
    local begun=$SECONDS
    local status=0
    local out
    local got
    # run_bounded ends a command that outlives its bound (TERM, then KILL, reaped) and says so.
    begun=$SECONDS
    run_bounded "the run_bounded self-check" 1 /dev/null /dev/null sleep 30 > "$work/sc-timeout.txt" || status=$?
    if [ "$status" -ne 124 ] || [ $((SECONDS - begun)) -ge 15 ] || [ -n "$unended" ] ||
        ! grep -q 'the run_bounded self-check timed out after 1 s' "$work/sc-timeout.txt"; then
        fail "Self-check run_bounded (timeout) broke: status $status, $((SECONDS - begun)) s, unended '$unended'; it must end a sleep of 30 s at its bound of 1 s with status 124 and the timed-out line."
    fi
    # run_bounded passes a quick command through with its status and its output, and says nothing.
    status=0
    run_bounded "the run_bounded quick self-check" 5 "$work/sc-quick.txt" - bash -c 'echo quick; exit 3' > "$work/sc-quiet.txt" || status=$?
    if [ "$status" -ne 3 ] || [ "$(cat "$work/sc-quick.txt")" != quick ] || [ -s "$work/sc-quiet.txt" ]; then
        fail "Self-check run_bounded (quick command) broke: status $status, output '$(cat "$work/sc-quick.txt")'; it must return the command's status 3 with its output and no timed-out line."
    fi
    # hard_capped: the smaller of its bound and what the whole budget has left, not below its floor of 5.
    # It sets remaining and prints nothing, so each case reads the variable inside its subshell.
    got=$( (budget=1000; budget_start=$SECONDS; hard_capped 100; echo "$remaining") )
    [ "$got" = 100 ] || fail "Self-check hard_capped (room) broke: it gave $got for a bound of 100 s with about 1000 s left."
    # A stalled runner may let a few seconds pass inside the subshell, so 25 to 30 is accepted.
    got=$( (budget=30; budget_start=$SECONDS; hard_capped 100; echo "$remaining") )
    case "$got" in
        25 | 26 | 27 | 28 | 29 | 30) ;;
        *) fail "Self-check hard_capped (cut) broke: it gave $got for a bound of 100 s with about 30 s left." ;;
    esac
    got=$( (budget=30; budget_start=$((SECONDS - 100)); hard_capped 100; echo "$remaining") )
    [ "$got" = 5 ] || fail "Self-check hard_capped (floor) broke: it gave $got for a bound of 100 s with the budget spent; the floor is 5 s."
    # The budget outcome: a wait that the budget cuts, and one that cannot start, reach over_budget,
    # which reports what the script was doing and fails (the replaced fail exits with 42 and also
    # prints unended, which bounded sets inside the subshell only). The budget leaves 5 s for the wait,
    # so that a stall of a few seconds before it starts does not turn it into one that cannot start.
    begun=$SECONDS
    status=0
    out=$(
        fail() { printf 'FAILED: %s\nunended=[%s]\n' "$*" "$unended"; exit 42; }
        ps() { :; }
        launching=
        unended=
        budget=$((reserve + 5))
        budget_start=$SECONDS
        run_bounded "the budget self-check" 60 /dev/null /dev/null sleep 30
    ) || status=$?
    case "$out" in
        *"FAILED: The run's budget of $((reserve + 5)) s ran out while the budget self-check."*) ;;
        *) status=99 ;;
    esac
    case "$out" in
        *"unended=[]"*) ;;
        *) status=98 ;;
    esac
    if [ "$status" -ne 42 ] || [ $((SECONDS - begun)) -ge 15 ]; then
        fail "Self-check budget outcome (a wait cut by the budget) broke: status $status after $((SECONDS - begun)) s, output '$out'; it must end the sleep and fail with the budget's line."
    fi
    status=0
    out=$(
        fail() { printf 'FAILED: %s\n' "$*"; exit 42; }
        ps() { :; }
        launching=
        budget=$reserve
        budget_start=$SECONDS
        run_bounded "the unstarted self-check" 60 /dev/null /dev/null sleep 30
    ) || status=$?
    case "$out" in
        *"FAILED: The run's budget of $reserve s ran out while waiting to start the unstarted self-check."*) ;;
        *) status=99 ;;
    esac
    [ "$status" -eq 42 ] || fail "Self-check budget outcome (no budget to start) broke: status $status, output '$out'; it must fail with the budget's line before any wait starts."
    say "run_bounded ended a sleep and passed a quick command, hard_capped cut and floored a bound, and the budget outcome was reported, in $((SECONDS - first)) s."
}
# What an attempt has finished that the next one need not repeat (see "The supervisor"): is_done <name>
# and mark_done <name>, a file in the supervisor's folder.
is_done() {
    [ -n "${PANEPORT_WALK_STATE:-}" ] && [ -e "$PANEPORT_WALK_STATE/done-$1" ]
}
mark_done() {
    [ -z "${PANEPORT_WALK_STATE:-}" ] || : > "$PANEPORT_WALK_STATE/done-$1"
}
if is_done self-check; then
    say "the self-check of the bounds passed in the attempt before; not repeated."
else
    self_check
    mark_done self-check
fi

# The app's identity, read with plutil, which has 60 s like the other calls that are not simctl.
status=0
run_bounded "plutil CFBundleIdentifier" 60 "$work/bundle.txt" - plutil -extract CFBundleIdentifier raw -o - "$app/Info.plist" ||
    status=$?
[ "$status" -ne 124 ] || fail_wedged "The runner stopped answering: plutil CFBundleIdentifier did not end in 60 s (status 124), before the simulator was used."
[ "$status" -eq 0 ] || fail "The bundle identifier of $app could not be read (status $status)."
bundle=$(cat "$work/bundle.txt")
status=0
run_bounded "plutil CFBundleExecutable" 60 "$work/executable.txt" - plutil -extract CFBundleExecutable raw -o - "$app/Info.plist" ||
    status=$?
[ "$status" -ne 124 ] || fail_wedged "The runner stopped answering: plutil CFBundleExecutable did not end in 60 s (status 124), before the simulator was used."
[ "$status" -eq 0 ] || fail "The executable of $app could not be read (status $status)."
executable=$(cat "$work/executable.txt")

# Takes what names the machine or a device out of a text: the home folder, the user and host names,
# and identifiers in the shape of a UUID.
# The user and host names are read once, so that each call starts one process and not three.
scrub_user=$(id -un)
scrub_host=$(hostname -s)
scrub() {
    sed -E -e "s|$HOME|~|g" -e "s|/Users/$scrub_user|~|g" -e "s|$scrub_host|<host>|g" \
        -e 's/[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}/<uuid>/g'
}

# --- The memory before the simulator ------------------------------------------------------------

# The steps of the job before the walk build the app for the simulator and leave build servers behind,
# and the simulator then starts on a runner of three cores and 7 GB. So once per run, before the
# simulated iPhone is made, the script prints what holds the memory, ends what the job no longer needs
# and prints it again. Nothing in it can fail the walk: its callers ignore its status, and no call in
# it ends the script.
#
# Only on GitHub's own runner (GITHUB_ACTIONS is true and RUNNER_ENVIRONMENT is github-hosted), whose
# machine is thrown away after the job, it ends and changes something. On any other Mac, a self-hosted
# runner too, it prints the figures once and leaves the rest alone.
# - dotnet build-server shutdown, which ends the servers that the .NET SDK started. Then kill -9 to those
#   of this user that are left: the compiler server and the nodes of MSBuild, which wait for the next
#   build for 10 and 15 minutes (leftover_servers). The logs of 2026-12-23 name only the compiler server as
#   left at the end of a job (158201705385), never a node, and not how much memory it held.
# - mdutil -a -i off, which turns the indexing of Spotlight off for every volume (mdutil(1)); mds_stores
#   took 11 % of a core during the walk of that job. It needs root, and the runners' sudo asks for no
#   password. A process of root can refuse this user's signals, and bounded would take a kill -0 that is
#   refused for the end of the process and then wait for it without a bound. So the process that is
#   bounded is a shell of this user, and a sudo that hangs is left behind.
# - No purge: it empties the cache of files, which the system gives up by itself when memory is short,
#   and does not touch the memory that processes allocated (purge(8)); the boot would read it all again.
#
# The whole has memory_seconds of the clock, and a call gets the smaller of its bound and what is left
# of that. The last call can take 9 s more to end, so it is 69 s at worst, all of it in the budget of
# the attempt. With tools that answer at once it takes about 6 s, and its self-check as much. The second
# attempt repeats neither.
memory_seconds=60
memory_end=0
leftover_servers='^[^ ]*/(dotnet [^ ]*/)?VBCSCompiler(\.dll)?( |$)|^[^ ]*/(dotnet [^ ]*/MSBuild\.dll|MSBuild) .*/nodemode:[0-9]'

# bounded for this section: memory_call <what> <seconds> <command> [<argument>...]. The output goes to
# memory.txt. A call that cannot start, fails or is ended is said and returns its status. A call that
# could not be ended must not mark a launch as wedged later, so unended is kept as it was.
memory_call() {
    local what=$1
    local seconds=$2
    local left=$((memory_end - SECONDS))
    local status=0
    local was_unended=$unended
    shift 2
    : > "$work/memory.txt"
    if [ "$left" -le 0 ]; then
        say "skipped $what: the $memory_seconds s for the memory are spent."
        return 124
    fi
    [ "$left" -ge "$seconds" ] || seconds=$left
    kill_grace=2 bounded "$what" "$seconds" "$work/memory.txt" = "$@" || status=$?
    unended=$was_unended
    if [ "$status" -ne 0 ]; then
        say "$what gave status $status; the walk goes on without it."
        tail -n 3 "$work/memory.txt" | scrub || true
    fi
    return "$status"
}

# The load, the used, wired, compressed and free memory, and the ten processes with the most memory.
# One sample is enough: only the CPU of a first sample is wrong (top(1)).
memory_figures() {
    say "the memory $1:"
    memory_call "top" 10 top -l 1 -n 10 -o mem -stats pid,command,mem,state || return 0
    grep -E '^(Load Avg|PhysMem|VM|PID)|^[0-9]+ ' "$work/memory.txt" | head -n 14 | scrub || true
}

# kill -9 to the build servers of this user that the shutdown left. Status 1 of pgrep: there are none.
end_leftover_servers() {
    local status=0
    ended=0
    memory_call "pgrep the build servers" 5 pgrep -U "$UID" -f "$leftover_servers" > "$work/memory-said.txt" || status=$?
    case "$status" in
        0) kill_listed "$work/memory.txt" ;;
        1) ;;
        *) cat "$work/memory-said.txt" || true; return 0 ;;
    esac
    say "ended $ended build servers that were left with kill -9."
}

free_memory() {
    local was_phase=$phase
    phase="freeing memory before the simulator"
    memory_end=$((SECONDS + memory_seconds))
    if [ "${GITHUB_ACTIONS:-}" = true ] && [ "${RUNNER_ENVIRONMENT:-}" = github-hosted ]; then
        memory_figures "before the build servers end"
        memory_call "dotnet build-server shutdown" 20 dotnet build-server shutdown || true
        end_leftover_servers
        # The shell's exit after sudo keeps the shell from becoming sudo itself.
        if memory_call "mdutil" 10 "$BASH" -c 'sudo -n mdutil -a -i off; exit $?'; then
            say "mdutil turned the indexing of Spotlight off:"
            head -n 6 "$work/memory.txt" | scrub || true
        fi
        memory_figures "after that, before the simulator"
    else
        memory_figures "before the simulator"
    fi
    phase=$was_phase
}

# The section tried with stand-ins, which are functions of a subshell and take the place of the tools:
# a tool that is missing, one that hangs, no time left, no server to end, one to end, and a Mac that is
# no runner of GitHub's own, on which nothing may be ended or changed. It ends no process but its own.
#
# A stand-in that should answer at once and outlives its bound shows a slow machine and no fault of the
# script, so memory_check_broke says it and the walk goes on. Everything else that is wrong fails the walk.
memory_check_broke() {
    case "$2" in
        *" timed out after "*)
            say "self-check $1 is undecided: a stand-in did not answer within its bound, so the machine is slow; the walk goes on."
            undecided=$((undecided + 1))
            ;;
        *) fail "Self-check $1 broke: '$2'." ;;
    esac
}
free_memory_check() {
    local begun=$SECONDS
    local undecided=0
    local runner
    local out
    local sample
    local want
    local sleeper
    out=$(
        memory_end=$((SECONDS + 30))
        PATH=$work/no-tools
        memory_call "the missing tool" 5 paneport-no-such-tool 2> /dev/null
        echo "status $?"
    ) || true
    [[ $out == *"the missing tool gave status 127"*"status 127" ]] ||
        memory_check_broke "memory_call (a missing tool)" "$out"
    out=$(
        unended=
        memory_end=$((SECONDS + 30))
        stand_in() { exec sleep 30; }
        stop_process() { kill -KILL "$1"; return 1; }
        memory_call "the hanging tool" 1 stand_in
        echo "status $? unended=[$unended]"
        memory_end=$SECONDS
        memory_call "the late tool" 60 stand_in
        echo "status $?"
    ) || true
    [[ $out == *"the hanging tool could not be ended"*"status 124 unended=[]"*"skipped the late tool"*"status 124" ]] ||
        fail "Self-check memory_call (a tool that hangs, and no time left) broke: '$out'."
    out=$(
        memory_end=$((SECONDS + 30))
        pgrep() { return 1; }
        end_leftover_servers
    ) || true
    [[ $out == "walk-pages: ended 0 build servers"* ]] ||
        memory_check_broke "end_leftover_servers (nothing to end)" "$out"
    sleep 60 &
    sleeper=$!
    out=$(
        memory_end=$((SECONDS + 30))
        pgrep() { echo "$sleeper"; }
        end_leftover_servers
    ) || true
    [[ $out == *"ended 1 build servers"* ]] ||
        memory_check_broke "end_leftover_servers (a server to end)" "$out"
    kill -KILL "$sleeper" 2> /dev/null || true
    wait "$sleeper" 2> /dev/null || true
    # "<GITHUB_ACTIONS>|<RUNNER_ENVIRONMENT>": each of the two alone must not be enough. The shell that
    # mdutil gets is a child, so the stand-ins and the folder that they write to are exported.
    for runner in "|github-hosted" "true|self-hosted"; do
        out=$(
            GITHUB_ACTIONS=${runner%|*}
            RUNNER_ENVIRONMENT=${runner#*|}
            top() { echo "PhysMem: a stand-in"; }
            dotnet() { echo called >> "$work/memory-touched.txt"; }
            pgrep() { dotnet; }
            sudo() { dotnet; }
            mdutil() { dotnet; }
            kill_listed() { dotnet; }
            export work
            export -f dotnet sudo mdutil
            free_memory
        ) || true
        [ ! -e "$work/memory-touched.txt" ] ||
            fail "Self-check free_memory (not on GitHub's runner, '$runner') broke: it must end or change nothing: '$out'."
        [[ $out == *"PhysMem: a stand-in"* ]] ||
            memory_check_broke "free_memory (not on GitHub's runner, '$runner'; it must print the figures)" "$out"
    done
    # Command lines of the .NET SDK 10 and 11, which the pattern must know (0), and others of a job (1).
    for sample in \
        "/Users/runner/.dotnet/sdk/10.0.403/Roslyn/bincore/VBCSCompiler -pipename:x|0" \
        "/usr/local/share/dotnet/dotnet /usr/local/share/dotnet/sdk/10.0.403/Roslyn/bincore/VBCSCompiler.dll -pipename:x|0" \
        "/Users/runner/.dotnet/dotnet /Users/runner/.dotnet/sdk/10.0.403/MSBuild.dll /noautoresponse /nologo /nodemode:1 /nodeReuse:true /low:false|0" \
        "/Users/runner/.dotnet/sdk/11.0.101/MSBuild /nologo /nodemode:8|0" \
        "/Users/runner/.dotnet/dotnet build tests/device/Paneport.DeviceTest.csproj -c Release|1" \
        "/Users/runner/.dotnet/dotnet /Users/runner/.dotnet/sdk/10.0.403/MSBuild.dll app.csproj|1" \
        "vi /Users/runner/VBCSCompiler|1" \
        "/bin/bash eng/mac/walk-pages.sh app|1"; do
        if [[ ${sample%|*} =~ $leftover_servers ]]; then want=0; else want=1; fi
        [ "$want" = "${sample##*|}" ] || fail "Self-check leftover_servers broke on '${sample%|*}': it answered $want."
    done
    if [ "$undecided" -gt 0 ]; then
        say "the self-check of the memory's calls left $undecided cases undecided and found no fault in the others, in $((SECONDS - begun)) s."
    else
        say "the memory's calls took a missing tool, a hanging one, no server and one to end, and left a Mac that is not GitHub's runner alone, in $((SECONDS - begun)) s."
    fi
}

if is_done free-memory; then
    say "the memory was looked at in the attempt before; not repeated."
else
    free_memory_check
    free_memory || true
    mark_done free-memory
fi

# --- The signatures ---------------------------------------------------------------------------

# Ad hoc, which takes no identity (C-0011 section 4): the build strips the runtime's libraries after
# their linker signed them, and the kernel ends a process that maps a page whose signature does not
# match. The signature holds no entitlements, because a Mac ends an ad-hoc-signed process with a
# restricted one; the simulator reads them from a section of the executable.
# Each call has 60 s, and the loop reads its list from a file, not from a pipe, so that fail ends the
# script and not a subshell. A call that its bound ended (124) is a runner that is too slow, which has
# that verdict and its status; any other status of codesign fails.
sign() {
    local status=0
    run_bounded "codesign $(basename "$1")" 60 /dev/null /dev/null \
        codesign --force --sign - --timestamp=none "$1" || status=$?
    [ "$status" -ne 124 ] || fail_wedged "The runner stopped answering: codesign of $(basename "$1") did not end in 60 s (status 124), before the simulator was used."
    [ "$status" -eq 0 ] || fail "$(basename "$1") could not be signed ad hoc (status $status)."
}
if is_done signatures; then
    say "the app was signed in the attempt before; not signed again."
else
    phase="signing the app"
    find "$app" -mindepth 1 \( -name '*.dylib' -o -name '*.framework' \) -prune -print > "$work/signed.txt"
    while IFS= read -r item; do
        sign "$item"
    done < "$work/signed.txt"
    sign "$app"
    mark_done signatures
    # The install copies all of this, so the log shows what a slow install had to copy.
    find "$app" -type f > "$work/files.txt" || true
    du -ak "$app" > "$work/sizes.txt" || true
    say "the app has $(($(wc -l < "$work/files.txt"))) files; its size and its largest parts, in KB:"
    sort -rn "$work/sizes.txt" | head -n 8 | sed "s|$app|<app>|" | scrub || true
fi

# --- The recovery of a wedged simulator ---------------------------------------------------------

# A simulator that stopped answering (a launch that never started the app with no sign of one, or an
# install or a call that could not be ended) is shut down, booted again and given the app again, once
# per run. Sets recover_reason and returns 1 when that fails. Each call has a bound, and the worst case
# is the sum of the calls with the 12 s that a call that is ended takes more: the shutdown 40 + 12 = 52,
# the kill of the device's host processes after a shutdown that was ended (pgrep 10 + 12, and the kills
# 1) 23, the boot 240 + 12 = 252 and the install 300 + 12 = 312, 639 s, 640 (recovery_worst) with the
# shell's own statements, which the callers check against the budget before they start it. A shutdown
# that is ended is followed by the kill of the device's host processes, as in clean_up. The app is
# installed again because a wedged simulator may have left a broken install, and the data container may
# be a new one, so the look for it starts over. The launch after it has relaunch_limit seconds.
recovery_worst=640
relaunch_limit=220
# What the relaunch can take beyond its limit (the poll's last find_lines starts at the limit, has the
# floor of 5 s and 12 s of overrun) and the margin that the test keeps after it; the test in launch()
# needs recovery_worst + the relaunch's limit + relaunch_overrun + recovery_margin.
relaunch_overrun=17
recovery_margin=60
recover_reason=
recover_simulator() {
    local status=0
    local begun=$SECONDS
    phase="recovering the simulator"
    recover_reason=
    clock
    say "$stamp UTC: the simulator stopped answering; shutting it down, booting it again and installing the app again (at most $recovery_worst s)."
    run_bounded "simctl shutdown (recovery)" 40 /dev/null /dev/null xcrun simctl shutdown "$device" || status=$?
    # Another status than 124 usually says that the device was not booted, which is no failure here.
    [ "$status" -ne 124 ] || end_device_processes
    end_the_stopped "${PANEPORT_WALK_STATE:-$work}"
    status=0
    run_bounded "simctl bootstatus (recovery)" 240 "$work/boot.txt" = xcrun simctl bootstatus "$device" -b || status=$?
    if [ "$status" -ne 0 ]; then
        tail -n 20 "$work/boot.txt" | scrub || true
        recover_reason="the simulator did not boot again (status $status)"
        return 1
    fi
    container=
    lines=
    heartbeat=
    status=0
    run_bounded "simctl install (recovery)" 300 - - xcrun simctl install "$device" "$app" || status=$?
    if [ "$status" -ne 0 ]; then
        recover_reason="the app could not be installed again (status $status)"
        return 1
    fi
    say "the simulator was recovered in $((SECONDS - begun)) s."
}

# --- The device -------------------------------------------------------------------------------

# The newest runtime that is not newer than the SDK of the selected Xcode, or else the oldest one
# that is newer, among those with one of the iPhones that Paneport supports (C-0001 section 2).
status=0
run_bounded "xcrun show-sdk-version" 60 "$work/sdk.txt" - xcrun --sdk iphonesimulator --show-sdk-version || status=$?
[ "$status" -ne 124 ] || fail_wedged "The runner stopped answering: xcrun show-sdk-version did not end in 60 s (status 124), before the simulator was used."
[ "$status" -eq 0 ] || fail "The SDK version of the selected Xcode could not be read (status $status)."
sdk=$(cat "$work/sdk.txt")
status=0
run_bounded "simctl list runtimes" 60 "$work/runtimes.json" - xcrun simctl list -j runtimes || status=$?
# A simctl call that its own bound ended before the app is on the device (the list, the create, the boot)
# is a simulator service that stopped answering, and gets that verdict and its status; any other
# status of such a call fails as before.
[ "$status" -ne 124 ] || fail_wedged "The installed simulator runtimes could not be listed: simctl list did not end in 60 s (status 124), so the simulator stopped answering before the app was on it."
[ "$status" -eq 0 ] || fail "The installed simulator runtimes could not be listed (status $status)."
choice=$(jq -r --arg sdk "$sdk" '
    def number: split(".") | map(tonumber);
    ["iPhone 18 Pro", "iPhone 17 Pro", "iPhone 18 Pro Max", "iPhone 17 Pro Max"] as $phones
    | [.runtimes[]
        | select(.platform == "iOS" and .isAvailable)
        | . as $runtime
        | [$phones[] as $name | $runtime.supportedDeviceTypes[]? | select(.name == $name)][0]
        | select(. != null)
        | {version: $runtime.version, runtime: $runtime.identifier, type: .identifier, name: .name}]
    | ([.[] | select((.version | number) <= ($sdk | number))] | max_by(.version | number))
        // ([.[] | select((.version | number) > ($sdk | number))] | min_by(.version | number))
        // empty
    | [.runtime, .type, .version, .name] | join("|")' "$work/runtimes.json")
[ -n "$choice" ] || fail "The selected Xcode has no iOS simulator runtime with an iPhone that Paneport supports, and the walk downloads none."
IFS='|' read -r runtime type version name <<< "$choice"
say "walking on a simulated $name with iOS $version; the selected Xcode's SDK is $sdk."

started=$SECONDS
status=0
phase="making the simulated iPhone"
run_bounded "simctl create" 120 "$work/device.txt" - xcrun simctl create "Paneport page walk" "$type" "$runtime" ||
    status=$?
[ "$status" -ne 124 ] || fail_wedged "The simulated iPhone could not be created: simctl create did not end in 120 s (status 124), so the simulator stopped answering before the app was on it."
[ "$status" -eq 0 ] || fail "The simulated iPhone could not be created (status $status)."
device=$(cat "$work/device.txt")
# For the supervisor, which ends the device's host processes before a second attempt (end_simulator).
[ -z "${PANEPORT_WALK_STATE:-}" ] || printf '%s\n' "$device" > "$PANEPORT_WALK_STATE/device-$attempt"
status=0
phase="booting the simulated iPhone"
run_bounded "simctl bootstatus" 600 "$work/boot.txt" = xcrun simctl bootstatus "$device" -b || status=$?
if [ "$status" -ne 0 ]; then
    tail -n 20 "$work/boot.txt" | scrub
    [ "$status" -ne 124 ] || fail_wedged "The simulated iPhone did not boot: simctl bootstatus did not end in 600 s (status 124), so the simulator stopped answering before the app was on it."
    fail "The simulated iPhone did not boot (status $status)."
fi
say "the simulated iPhone booted in $((SECONDS - started)) s."

# Stops the services of iOS that no page needs, which take all of a small Mac, for as long as the walk runs. It has
# bounds of its own and is never waited for.
"$(dirname "$0")/quiet-simulator.sh" "$device" "${PANEPORT_WALK_STATE:-$work}/stopped.txt" 9>&- &
quiet_pid=$!
started=$SECONDS
status=0
# A good install takes 72 to 160 s. Only a bound that ends it (124) is taken for a wedged simulator,
# which gets the one recovery; any other status fails at once.
phase="installing the app"
run_bounded "simctl install" 300 - - xcrun simctl install "$device" "$app" || status=$?
if [ "$status" -eq 124 ]; then
    reason="The app could not be installed: simctl install did not end in 300 s (status 124), and the simulator stopped answering"
    budget_left
    if [ "$remaining" -lt "$recovery_worst" ]; then
        fail_wedged "$reason; the budget has $remaining s left and a recovery needs up to $recovery_worst s, so it was not recovered."
    fi
    recovered=1
    recover_simulator || fail_wedged "$reason; its recovery failed: $recover_reason"
    status=0
fi
[ "$status" -eq 0 ] || fail "The app could not be installed (status $status)."
say "the app was installed in $((SECONDS - started)) s."

# An app in a loop that never ends can take all the memory of the Mac, and then no limit ends the job. The guard
# ends an app that takes this many megabytes, so its launch ends early and is reported as any other that does. No
# page needs a third of it. It has bounds of its own and is never waited for.
"$(dirname "$0")/guard-app.sh" "$executable" 1500 "$work/ran-away.txt" 9>&- &
guard_pid=$!

# The file of the walk's lines in the app's data container (tests/device/PageWalk.cs). The container
# stays the same for each launch of this install, but the simulator may make it only at the first
# launch, so each launch looks it up until it is found. Sets container and lines, or returns 1.
# The call has 60 s, or the first argument (the seconds that its launch has left) or what the budget
# has left, if smaller, though not less than 5 s: it never fails the run, which the launch does. The
# poll loop of a launch passes its own limit, so that a wedged CoreSimulator, where each call takes
# its whole bound, cannot make the loop check that limit late. Without an argument it takes
# lookup_cap, which a launch that never started the app sets to 5 (see launch_once), so that the
# lookups after it cost 5 s and 12 s of overrun each and not 60 and 12.
container=
lines=
heartbeat=
lookup_cap=
find_lines() {
    local cap=${1:-$lookup_cap}
    local seconds=60
    local left
    local status=0
    if [ -z "$container" ]; then
        [ -z "$cap" ] || [ "$cap" -ge "$seconds" ] || seconds=$cap
        budget_left
        left=$remaining
        [ "$left" -ge "$seconds" ] || seconds=$left
        [ "$seconds" -ge 5 ] || seconds=5
        bounded "simctl get_app_container" "$seconds" "$work/container.txt" /dev/null \
            xcrun simctl get_app_container "$device" "$bundle" data || status=$?
        container=
        [ "$status" -ne 0 ] || container=$(cat "$work/container.txt")
        if [ -z "$container" ] || [ ! -d "$container" ]; then
            container=
            return 1
        fi
        lines="$container/Library/Caches/Paneport/page-walk.txt"
        heartbeat="$container/Library/Caches/Paneport/walk-heartbeat.txt"
    fi
}

# The line that the walk prints on standard output when it cannot write the file.
unwritable="page-walk: the walk's lines could not be written to "

# What the machine and the app are doing when a launch ends with the app still running and no final
# line (outcome late or budget), captured BEFORE the terminate, because the terminate destroys it
# (PR #143's run 50195997677: the app stopped after a page, nothing said why, and the runner
# thrashed). Sets stuck_pids to every host process that matches the app (a space between them), or to
# nothing, and samples the first one. Each call is bounded and its grace after TERM is 2 s, so that a
# call that is ended takes 9 s more than its bound. The capture has a deadline of its own, 91 s of the
# clock (the sum of those worst cases: bounds 5, 12, 8, 4, 4 and 4, and six overruns of 9), and each
# step starts only if its worst case fits in what is left of that deadline and of the whole budget
# after what still follows (capture_step), and is skipped, with a line that says so, if not. So a
# runner that starts a process in a minute loses the optional parts of the capture and not the verdict.
# The steps and the checks start no process of their own that they can avoid (the pids are read with
# the shell's builtins). The planted hang takes this path on every run, which proves it. Nothing here
# fails the run.
stuck_pids=
capture_budget=91
capture_overrun=9
# What follows the capture and must still fit in the budget: the terminate 32, the end of the launch's
# simctl 17, the kill of the app 1, the report of over_budget 40 and clean_up 127.
after_capture=217
capture_end=0
cap_bound=0
# Whether a step of the capture whose bound is <seconds> may start. Sets cap_bound to it. No command
# substitution, so that the check itself costs no process.
capture_step() {
    cap_bound=$1
    [ $((capture_end - SECONDS)) -ge $(($1 + capture_overrun)) ] || return 1
    [ $((budget - (SECONDS - budget_start))) -ge $(($1 + capture_overrun + after_capture)) ] || return 1
}
capture_skipped() {
    say "skipped $1: its worst case does not fit in the $((capture_end - SECONDS)) s that the capture has left or in the $((budget - (SECONDS - budget_start))) s that the budget has left after what follows it."
}
capture_stuck() {
    local stuck_pid=
    local sampled=
    local pid
    local saved_grace=$kill_grace
    stuck_pids=
    kill_grace=2
    capture_end=$((SECONDS + capture_budget))
    phase="capturing what the stuck app and the machine do"
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::group::The app that did not finish, and the machine"
    fi
    clock
    say "$stamp UTC: the launch of $launching ended with the app still running and no final line ($outcome); what it and the machine are doing:"
    # The simulator app is a host process of the Mac, whose path holds the device and the executable.
    rm -f "$work/stuck-pid.txt"
    if capture_step 5; then
        bounded "pgrep the app" "$cap_bound" "$work/stuck-pid.txt" /dev/null \
            pgrep -f "/Devices/$device/.*/$executable" || true
        if [ -f "$work/stuck-pid.txt" ]; then
            while IFS= read -r pid; do
                [ -n "$pid" ] || continue
                [ -n "$stuck_pid" ] || stuck_pid=$pid
                stuck_pids="${stuck_pids:+$stuck_pids }$pid"
            done < "$work/stuck-pid.txt"
        fi
        if [ -z "$stuck_pid" ]; then
            say "no host process of the app was found."
        fi
    else
        capture_skipped "the look for the app's host processes"
    fi
    if [ -n "$stuck_pid" ]; then
        say "the app's host processes: $stuck_pids; the first one is sampled."
        rm -f "$work/sample.txt"
        if capture_step 12; then
            sampled=1
            bounded "sample the app" "$cap_bound" "$work/sample.log" = \
                /usr/bin/sample "$stuck_pid" 3 -file "$work/sample.txt" || true
        else
            capture_skipped "the sample of the app"
        fi
        if [ -s "$work/sample.txt" ]; then
            say "the first thread of the app (the main thread), sampled for 3 s, the first 40 lines of its call tree:"
            # sample lists the main thread first under "Call graph:"; || true because head can end awk.
            awk '/^Call graph:/ { g = 1; next }
                 g && /^Total number in stack/ { exit }
                 g && /^ +[0-9]+ Thread_/ { n++ }
                 g && n == 1' "$work/sample.txt" | head -n 40 | scrub || true
        elif [ -n "$sampled" ]; then
            say "sample gave no output."
            tail -n 3 "$work/sample.log" 2> /dev/null | scrub || true
        fi
    fi
    say "the machine:"
    # Two samples, a second apart, and only the second is printed: the CPU of the first is the
    # average since each process began, not of an interval.
    if capture_step 8; then
        bounded "top" "$cap_bound" "$work/state.txt" = \
            top -l 2 -s 1 -n 10 -o cpu -stats pid,command,cpu,mem,state || true
        awk '/^Processes:/ { n++ } n == 2' "$work/state.txt" | head -n 24 | scrub || true
    else
        capture_skipped "top"
    fi
    if capture_step 4; then
        bounded "vm_stat" "$cap_bound" "$work/state.txt" = vm_stat || true
        grep -E '^(Pages (free|active|occupied by compressor)|Swapins|Swapouts)' "$work/state.txt" | scrub || true
    else
        capture_skipped "vm_stat"
    fi
    if capture_step 4; then
        bounded "sysctl vm.swapusage" "$cap_bound" "$work/state.txt" = sysctl vm.swapusage || true
        scrub < "$work/state.txt" || true
    else
        capture_skipped "sysctl vm.swapusage"
    fi
    if capture_step 4; then
        bounded "df" "$cap_bound" "$work/state.txt" = df -h "$work" || true
        scrub < "$work/state.txt" || true
    else
        capture_skipped "df"
    fi
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::endgroup::"
    fi
    kill_grace=$saved_grace
}

# --- One launch -------------------------------------------------------------------------------

# When a launch is looked at once for the sign that it never started the app: no line of the walk, no
# heartbeat and no host process of the app. A launch that shows the sign is ended at once and taken for
# one that never started, so that the recovery has the budget it needs (PR #169: the first planted
# launch waited its 480 s for an app that was never there, and 650 s were left of a recovery that needs
# more). It counts from the launch itself, as the launch's limit does. Until 2026-12-22 both counted from
# the look for the container before it, which hangs for its 60 s after most installs, so that the first
# planted launch was cut some 30 s after it was made; the app of jobs 157116367583 and 157389662504
# started 48 and 78 s after its launch, while the script was already ending it, and the walk failed.
# 90 s is more than those and than the 55 s that a warm launch needed to write its first line on a slow
# runner, and the cut needs all three signs, so it was chosen as short as the worst case of the header
# needs (it had 120 s). That the app's host process exists from the first seconds of a launch is
# reasoned, not measured, so the launch after the recovery (a first launch after a fresh boot and the
# last attempt, with nothing left to recover it) is never ended early, and every other launch is ended
# only when pgrep itself says there is none. The check is one bounded pgrep, and it does nothing but
# wait on when pgrep times out, fails or finds a process. Until the check is made find_lines gets no
# more than the time left to start_check (not less than 5 s, so 17 s with the overrun), so that a
# wedged CoreSimulator cannot push the check past 106 s (start_check - 1 + 5 + 12); the header adds up what
# follows.
start_check=90

# Whether no host process of the app exists: only pgrep's own status 1 with no output says so. A bound
# that ended it (124), any other status and any output say nothing, and the launch goes on waiting.
# A pgrep that had to be ended must not mark the launch as wedged: unended is kept as it was.
app_absent() {
    local status=0
    local was_unended=$unended
    rm -f "$work/early-pid.txt"
    bounded "pgrep the app (early check)" 5 "$work/early-pid.txt" /dev/null \
        pgrep -f "/Devices/$device/.*/$executable" || status=$?
    unended=$was_unended
    [ "$status" -eq 1 ] && [ ! -s "$work/early-pid.txt" ]
}

# Launches the app with an argument and waits for the final line, the app's end or the time limit.
# Sets outcome to passed, or to what went wrong; output names the file with what the app printed, and
# lines the file with the walk's lines, which is deleted before the launch. The app makes it with its
# first line, so a missing file means that the walk wrote nothing. A line is in the file before the
# app goes on, and simctl ends after the app, so the file is whole once simctl has ended. Standard
# output only tells that the app could not write the file, which fails the launch; a pass comes only
# from the file. An app that starts while its launch is being ended early is judged by what it wrote: a
# final line decides as always, and without one, or with a heartbeat and no line, the outcome starts
# with early_cut, which launch() settles. With a third argument the launch also ends that many seconds after its first page
# was opened, so that a slow launch does not count as a slow page.
# A fourth argument (any text) turns the early check off for the launch, which is the one after a
# recovery, and gives the look for the container before it 5 s, which the recovery's margin covers.
early_cut="the launch was ended as one that never started the app"

# A launch whose app started with less than late_start_room seconds left of the launch's limit says nothing of a
# page when it has no final line: the runner took the time. The app of job 164106605207 wrote its first beat 346 s
# after its launch, whose limit was 300 s, on a Mac with a load of 300. Its planted page failed 7 s later, as it had
# to, and the walk reported a planted page that did not fail. A final line that came while the script looked at the
# machine decides, as it does for a launch that was ended early.
late_start="the app started too late for its launch"
late_start_room=60
launched_epoch=0

# Whether the first line of the heartbeat ("2026-12-31T16:52:53.380Z ui-age=…") says that the app started so late, for a
# launch with this limit in seconds. A missing line, or one without a time, says nothing.
started_late() {
    local first=${1:0:19}
    local was=$stamp
    local late_from
    [[ $1 == ????-??-??T??:??:??* ]] || return 1
    stamp_of $((launched_epoch + $2 - late_start_room))
    late_from=$stamp
    stamp=$was
    [[ ! ${first/T/ } < $late_from ]]
}
launch_once() {
    local argument=$1
    local seconds=$2
    local after_opening=${3:-}
    local begun
    local opened=
    local room
    local simctl
    local last
    local stuck
    local left_over
    local stalled
    local checked=
    local early_cap
    local by_limit=
    local late_app=
    [ -z "${4:-}" ] || checked=1
    output="$work/output.txt"
    explained=
    unended=
    lookup_cap=
    phase="the launch of $argument"
    if find_lines "${4:+5}"; then
        rm -f "$lines"
        [ ! -e "$lines" ] || fail "The file of the walk's lines could not be deleted."
        rm -f "$heartbeat"
    fi
    touch "$work/launched"
    clock
    launched_at=$stamp
    launched_epoch=$epoch
    # Two seconds before it, since the script's clock can be a second off.
    stamp_of $((epoch - 2))
    launched_since=$stamp
    stamp=$launched_at
    launching=$argument
    # The launch's limit and the early check count from here, not from the look for the container above.
    begun=$SECONDS
    xcrun simctl launch --console --terminate-running-process "$device" "$bundle" "$argument" \
        > "$output" 2>&1 &
    simctl=$!
    launch_pid=$simctl
    outcome=
    while [ -z "$outcome" ]; do
        # The seconds that the launch has left, which cap the look for the container.
        room=$((seconds - (SECONDS - begun)))
        if [ -n "$opened" ] && [ $((after_opening - (SECONDS - opened))) -lt "$room" ]; then
            room=$((after_opening - (SECONDS - opened)))
        fi
        [ "$room" -ge 0 ] || room=0
        if [ -z "$checked" ]; then
            early_cap=$((start_check - (SECONDS - begun)))
            [ "$early_cap" -ge "$room" ] || room=$early_cap
            [ "$room" -ge 0 ] || room=0
        fi
        find_lines "$room" || true
        if [ -n "$after_opening" ] && [ -z "$opened" ] && grep -q '^page-walk: opening ' "$lines" 2> /dev/null; then
            opened=$SECONDS
        fi
        if grep -q '^page-walk: done: ' "$lines" 2> /dev/null; then
            outcome=finished
        elif grep -qF "$unwritable" "$output"; then
            outcome=unwritable
        elif ! kill -0 "$simctl" 2> /dev/null; then
            # The last lines may have come after the look above.
            if grep -q '^page-walk: done: ' "$lines" 2> /dev/null; then outcome=finished; else outcome=ended; fi
        elif [ $((budget - reserve - (SECONDS - budget_start))) -le 0 ]; then
            # No command substitution: the clock check must not wait for a process on a starved runner.
            outcome=budget
        elif [ -z "$checked" ] && [ $((SECONDS - begun)) -ge "$start_check" ] &&
            [ $((seconds - (SECONDS - begun))) -ge 30 ] && [ $((budget - (SECONDS - budget_start))) -ge $((reserve + 30)) ] &&
            [ ! -e "$lines" ] && [ ! -e "$heartbeat" ] && { checked=1; app_absent; }; then
            # The early end of a launch that never started the app (start_check). No command substitution.
            outcome=early
            seconds="$((SECONDS - begun)) s"
        elif [ -n "$opened" ] && [ $((SECONDS - opened)) -ge "$after_opening" ]; then
            outcome=late
            seconds="$after_opening s with an open page"
        elif [ $((SECONDS - begun)) -ge "$seconds" ]; then
            outcome=late
            by_limit=$seconds
            seconds="$seconds s"
        else
            pause 1
        fi
    done
    # The script's own clock, which is within a second of date: heartbeat_clause compares it with the
    # heartbeat file's time and a threshold of 5 s.
    clock
    launch_ended_at=$epoch
    # The app is still running without a final line: what it and the machine do is lost at the
    # terminate, so it is captured first.
    stuck_pids=
    case "$outcome" in
        late | budget) capture_stuck ;;
    esac
    # None of this may block: the terminate has 20 s, and simctl, which can ignore TERM while it
    # waits on CoreSimulator, 10 s, and then KILL. The reserve of the budget pays for it.
    hard_capped 20
    bounded "simctl terminate" "$remaining" /dev/null /dev/null xcrun simctl terminate "$device" "$bundle" || true
    phase="the end of the launch of $argument"
    hard_capped 10
    if ! stop_process "$simctl" "$remaining"; then
        say "the launch's simctl could not be ended."
        unended=1
    fi
    launch_pid=
    # A stuck app can outlive the terminate, and a runner that carries it thrashes in its post steps
    # (PR #143): it is ended for good.
    left_over=
    for stuck in $stuck_pids; do
        if kill -0 "$stuck" 2> /dev/null; then
            kill -9 "$stuck" 2> /dev/null || true
            left_over="$left_over $stuck"
        fi
    done
    if [ -n "$left_over" ]; then
        pause 1
        say "the app's host processes$left_over were still there after the terminate; ended them with kill -9."
    fi
    if [ "$outcome" = budget ]; then
        over_budget "the launch of $argument"
    fi
    launching=
    # A launch that never started the app (ended early, or a simctl that could not be ended, or the
    # limit with the data container never found) gets no long lookups after it: each find_lines
    # call, here and in explain, has 5 s. Only a launch that started keeps the full ones.
    case "$outcome" in
        early) lookup_cap=5 ;;
        late | ended) [ -n "$container" ] || lookup_cap=5 ;;
    esac
    [ -z "$unended" ] || lookup_cap=5

    # A failure to write the file is the cause of any outcome but a final line in the file.
    if [ "$outcome" != finished ] && grep -qF "$unwritable" "$output"; then
        outcome="the app could not write the walk's lines: $(grep -F -m 1 "$unwritable" "$output" | cut -c $((${#unwritable} + 1))-)"
        return
    fi
    find_lines || true
    if [ -z "$lines" ] || [ ! -f "$lines" ]; then
        case "$outcome" in
            ended) outcome="the app ended before the walk started" ;;
            late) outcome="no final line after $seconds; the walk did not start" ;;
            early)
                # The heartbeat has a thread of its own and starts before the walk's first line.
                if [ -f "$heartbeat" ]; then
                    outcome="$early_cut after $seconds, and the app started while it was being ended; the last page opened: none"
                else
                    outcome="no line, no heartbeat and no host process of the app after $seconds; the walk did not start"
                fi
                ;;
        esac
        return
    fi
    last=$(sed -n 's/^page-walk: opening //p' "$lines" | tail -n 1)
    last=${last:-none}
    if [ "$outcome" = early ] && grep -q '^page-walk: done: ' "$lines"; then
        say "the app started while its launch was being ended as one that never started the app (after $seconds), and the walk reached its final line, which decides."
        outcome=finished
    fi
    if [ -n "$by_limit" ] && started_late "$(head -n 1 "$heartbeat" 2> /dev/null || true)" "$by_limit"; then
        late_app=1
        if grep -q '^page-walk: done: ' "$lines"; then
            say "$late_start of $seconds, and the walk reached its final line all the same, which decides."
            outcome=finished
        fi
    fi
    case "$outcome" in
        finished)
            if grep -q '^page-walk: done: [1-9][0-9]* pages, 0 failed$' "$lines"; then
                outcome=passed
            else
                outcome="failed pages: $(sed -n 's/^page-walk: FAIL //p' "$lines" | paste -s -d ';' -)"
            fi
            ;;
        ended) outcome="the app ended before the final line; the last page opened: $last" ;;
        early) outcome="$early_cut after $seconds, and the app started while it was being ended; the last page opened: $last" ;;
        late)
            if [ -n "$late_app" ]; then
                outcome="$late_start of $seconds; the last page opened: $last"
            elif [ "$last" != none ] && stalled=$(heartbeat_clause); then
                outcome="no final line after $seconds; the last page opened: $last; $stalled"
            else
                outcome="no final line after $seconds; the last page opened: $last"
            fi
            ;;
    esac
}

# Whether an outcome is that the launch never started the app: no line of the walk, which a slow or
# stuck simulator does and a page never does, so that no planted page expects such an outcome.
never_started() {
    case "$1" in
        *"the walk did not start" | "the app ended before the walk started") return 0 ;;
    esac
    return 1
}

# Whether the file holds no output of the app: it is missing or empty, or it is simctl's own error, so
# that an app that ran and printed before it ended is told from a simctl that could not start it. Takes
# the file and returns 0 or 1. The output is simctl's alone when its first non-empty line is one of
# simctl's header forms (simctl_error), and then every line after it counts as simctl's detail, indented
# or not ("Simulator device failed to launch <bundle>.", "The request was denied by service delegate").
# Any other first line is the app's output, even one that looks like an error ("Failed to load the
# store", "Invalid argument"), and the output is not simctl's alone.
simctl_error='^(An error was encountered|xcrun: error:|simctl: |Unable to (lookup|launch|boot|install)|Domain=.*CoreSimulator)'
simctl_only() {
    local line
    [ -s "$1" ] || return 0
    while IFS= read -r line || [ -n "$line" ]; do
        if [[ $line =~ ^[[:space:]]*$ ]]; then
            continue
        fi
        [[ $line =~ $simctl_error ]]
        return
    done < "$1"
    return 0
}

# The pure helpers on fixed samples, with no simulator and no process: a verdict that took the wrong
# one of "never started" and "the app ran" would recover a simulator for an app that crashed, or
# report a wedged simulator as a page that failed. Runs once, before the first planted launch, and
# names the sample that broke.
self_check_samples() {
    local file="$work/sc-samples.txt"
    local sample
    local expected
    local want
    # A sample of the launch's output, whether simctl_only calls it simctl's alone (0) or not (1).
    simctl_sample() {
        printf '%b' "$2" > "$file"
        if simctl_only "$file"; then want=0; else want=1; fi
        [ "$want" = "$3" ] || fail "Self-check simctl_only broke on the sample '$1': it answered $want, not $3."
    }
    rm -f "$file"
    [ "$(simctl_only "$file" && echo 0)" = 0 ] || fail "Self-check simctl_only broke on the sample 'a missing file': it must count as no output of the app."
    simctl_sample "empty output" '' 0
    simctl_sample "blank lines only" '\n  \n' 0
    simctl_sample "a multi-line simctl error with unindented detail" \
        'An error was encountered processing the command (domain=FBSOpenApplicationServiceErrorDomain, code=1):\nSimulator device failed to launch com.example.app.\nThe request was denied by service delegate (SBMainWorkspace).\n' 0
    simctl_sample "an error after blank lines" '\n\nxcrun: error: unable to find utility "simctl"\ndetail\n' 0
    simctl_sample "a header without a final newline" 'Unable to launch com.example.app' 0
    simctl_sample "a CoreSimulator domain line" 'Domain=com.apple.CoreSimulator.SimError\nCode=405\n' 0
    simctl_sample "app output first" 'page-walk: open Developer\nAn error was encountered\n' 1
    simctl_sample "an app error that looks like one" 'Failed to load the store\n' 1
    simctl_sample "app output after blank lines" '\nInvalid argument\n' 1
    # The outcomes that never_started takes for a launch that did not start the app (0), and those of
    # the planted pages and of a walk, which it must not (1).
    for sample in \
        "no final line after 300 s; the walk did not start|0" \
        "no line, no heartbeat and no host process of the app after 90 s; the walk did not start|0" \
        "the app ended before the walk started|0" \
        "failed pages: Planted load-error: load error: x|1" \
        "the app ended before the final line; the last page opened: Planted early-end|1" \
        "no final line after 15 s with an open page; the last page opened: Planted hang|1" \
        "the app could not write the walk's lines: x|1" \
        "$early_cut after 99 s, and the app started while it was being ended; the last page opened: Planted load-error|1" \
        "$late_start of 300 s; the last page opened: Developer > Planted creation-error|1" \
        "passed|1" \
        "|1"; do
        expected=${sample##*|}
        sample=${sample%|*}
        if never_started "$sample"; then want=0; else want=1; fi
        [ "$want" = "$expected" ] || fail "Self-check never_started broke on the outcome '$sample': it answered $want, not $expected."
    done
    # The times of a crash report that belong to a launch before one of 14:55:39 (0), and the others (1).
    launched_since="2026-12-31 14:55:39"
    for sample in \
        "2026-12-31 14:55:13.1239 +0000|0" \
        "2026-12-30 23:59:59.0000 +0000|0" \
        "2026-12-31 14:55:39.0001 +0000|1" \
        "2026-12-31 14:55:42.5000 +0000|1" \
        "2026-12-31 13:55:13.1239 -0100|1" \
        "unknown|1" \
        "|1"; do
        expected=${sample##*|}
        sample=${sample%|*}
        if of_an_earlier_launch "$sample"; then want=0; else want=1; fi
        [ "$want" = "$expected" ] || fail "Self-check of_an_earlier_launch broke on the time '$sample': it answered $want, not $expected."
    done
    # The first lines of a heartbeat after a launch at 16:47:07 with a limit of 300 s: the app started too late (0), or
    # with a minute or more left (1).
    launched_epoch=1798735627
    for sample in \
        "2026-12-31T16:52:53.380Z ui-age=0.0s gc=59/4/4 managed=11MB ws=0MB|0" \
        "2026-12-31T16:51:07.000Z ui-age=0.0s|0" \
        "2026-12-31T16:51:06.999Z ui-age=0.0s|1" \
        "2026-12-31T16:47:20.100Z ui-age=0.0s|1" \
        "heartbeat-error=IOException|1" \
        "|1"; do
        expected=${sample##*|}
        sample=${sample%|*}
        if started_late "$sample" 300; then want=0; else want=1; fi
        [ "$want" = "$expected" ] || fail "Self-check started_late broke on the line '$sample': it answered $want, not $expected."
    done
    say "never_started, simctl_only, of_an_earlier_launch and started_late answered their fixed samples right."
}

# Whether a crash report is of a launch before the last one, by the time at which its app was launched
# ("2026-12-31 14:55:13.1239 +0000"). A time that is missing or of another zone says nothing, and the
# report then counts as one of the last launch.
of_an_earlier_launch() {
    [[ $1 == ????-??-??\ ??:??:??*+0000 ]] && [[ ${1:0:19} < $launched_since ]]
}

# The crash reports of the app that the simulator wrote since the last launch began, without a wait. The
# one of the launch before can come late: a slow runner wrote the one of the planted layout-throw 96 s
# after the crash (run 52981766603), into the next launch, which had not started the app at all.
crash_reports() {
    local report
    find "$HOME/Library/Logs/DiagnosticReports" -name "$executable-*.ips" \
        -newer "$work/launched" 2> /dev/null | while IFS= read -r report; do
        of_an_earlier_launch "$(tail -n +2 "$report" 2> /dev/null | jq -r '.procLaunch // empty' 2> /dev/null)" ||
            printf '%s\n' "$report"
    done || true
}

# Settles the outcome of a launch that the script ended early and whose app started while it did (see
# early_cut), or whose app started too late for it (late_start), with no final line; the file of the
# lines may be missing. A page of the walk that failed and an app that crashed stay failures. Without
# either, the launch was cut by the script or by a runner that was too slow, which says nothing of a
# page. So does the failed page of a planted launch, which is what the launch is for. Takes the
# launch's argument.
settle_early_cut() {
    explain
    if [[ $1 != --page-walk-plant=* ]] && grep -q '^page-walk: FAIL ' "$lines" 2> /dev/null; then
        outcome="$outcome; pages had failed before the end: $(sed -n 's/^page-walk: FAIL //p' "$lines" | paste -s -d ';' -)"
    elif [ -n "$(crash_reports)" ]; then
        outcome="the app ended before the final line; the last page opened: ${outcome##*; the last page opened: }"
    else
        outcome="the simulator stopped answering in time: $outcome"
    fi
}

# Launches. When the launch never started the app and left no sign of one (no line of the walk, no
# heartbeat and no crash report, which is a simulator that stopped answering, and a simctl call that
# could not be ended in it is the same sign), the simulator gets its one recovery (recover_simulator)
# and the launch is made once more, if the budget has what the recovery and the launch need. A launch
# that wrote a line, a heartbeat or a crash report is a real failure and is never made again, but for one
# that the script ended early and whose app started while it did, and one that ran out with an app that
# had only just started (settle_early_cut), which the supervisor's second attempt tries again. Whatever
# keeps the recovery from happening or from helping, the outcome says "the simulator stopped answering"
# and why, as distinct from a page that failed or an app that crashed. The first launch's evidence is
# logged before the recovery stamps a new launch and overwrites the output. The launch after a recovery
# has at most 220 s (relaunch_limit): it is the first one after a boot, which took up to 172 s; a late
# outcome of it says when its limit was cut. The
# outcome of a launch that never started the app is explained with lookups of 5 s and without the
# data container's logs and the wait for a crash report that only an app that started leaves (the header
# has the worst case of the whole path to the recovery's budget test).
launch() {
    local saved_wait
    local reason
    local retry_limit=$2
    local left
    local need
    local wedged
    local cut=
    launch_once "$@"
    case "$outcome" in
        "$early_cut"* | "$late_start"*)
            settle_early_cut "$1"
            return 0
            ;;
    esac
    never_started "$outcome" || return 0
    wedged=
    case "$outcome" in
        *"the walk did not start") wedged=1 ;;
        *) simctl_only "$output" && wedged=1 ;;
    esac
    [ -z "$unended" ] || wedged=1
    [ -n "$wedged" ] || return 0
    clock
    say "$stamp UTC: the launch of $1 never started the app ($outcome); its evidence follows."
    # A launch that never started the app has nothing that only an app that started leaves: its lookups
    # have 5 s (lookup_cap) and the data container's logs are skipped; the crash report is waited for
    # only when the app may have ended at once, for 20 s, since a report can come some seconds after the
    # crash, and an app killed at start-up with no output must not be taken for a wedged simulator.
    lookup_cap=5
    saved_wait=$crash_wait
    case "$outcome" in
        "the app ended before the walk started"*) crash_wait=20 ;;
        *) crash_wait=0 ;;
    esac
    explain
    crash_wait=$saved_wait
    if [ -f "$heartbeat" ] && [[ $outcome == "no line, no heartbeat"* ]]; then
        # The heartbeat came after launch_once had looked: the app started later still.
        outcome="$early_cut, and the app started after that; the last page opened: unknown"
        settle_early_cut "$1"
        return
    fi
    if [ -f "$heartbeat" ] || [ -n "$(crash_reports)" ]; then
        say "the launch left a heartbeat or a crash report, so it is a failure of the app, and it is not made again."
        return
    fi
    reason="the simulator stopped answering: the launch of $1 never started the app ($outcome)"
    [ -z "$unended" ] || reason="$reason, and a call could not be ended"
    if [ "$recovered" -ne 0 ]; then
        outcome="$reason; the simulator had been recovered once in this run already, so it is not recovered again"
        return
    fi
    if [ "$retry_limit" -gt "$relaunch_limit" ]; then
        cut=$retry_limit
        retry_limit=$relaunch_limit
    fi
    budget_left
    left=$remaining
    need=$((recovery_worst + retry_limit + relaunch_overrun + recovery_margin))
    if [ "$left" -lt "$need" ]; then
        outcome="$reason; the budget has $left s left and a recovery with a new launch needs up to $need s, so the simulator was not recovered"
        return
    fi
    recovered=1
    if ! recover_simulator; then
        outcome="$reason; its recovery failed: $recover_reason"
        return
    fi
    launch_once "$1" "$retry_limit" "${3:-}" no-early-end
    if never_started "$outcome"; then
        case "$outcome" in
            "the app ended before the walk started"*)
                outcome="the app ended at once after the simulator was recovered ($outcome); before that, $reason. The app itself may end at start-up (a kill by code signing, for example) as much as the simulator may be at fault, so this has the status of a failure, 1, and no second attempt"
                ;;
            *)
                outcome="$reason; after the recovery the launch never started the app either ($outcome)"
                ;;
        esac
    elif [ -n "$cut" ]; then
        # The planted checks match the start of an outcome, and the walk's own success is "passed", so a
        # note at the end of a late outcome changes no verdict.
        case "$outcome" in
            "no final line after"*) outcome="$outcome (after the recovery the launch had $retry_limit s, not the $cut s of the first)" ;;
        esac
    fi
}

# --- What a failed launch recorded -------------------------------------------------------------

# What the simulator recorded about a crash since the launch: the crash report's time, exception and
# termination and the frames of the thread that crashed, never the whole report, which names the
# machine. The report can come some seconds after the crash.
show_crash_reports() {
    local give_up
    local reports
    local written
    # The wait counts the clock, not the passes of the loop: a pass on a starved runner takes longer
    # than the second that it sleeps.
    hard_capped "$crash_wait"
    give_up=$((SECONDS + remaining))
    while :; do
        reports=$(crash_reports)
        if [ -n "$reports" ] || [ "$SECONDS" -ge "$give_up" ]; then
            break
        fi
        pause 1
    done
    if [ -z "$reports" ]; then
        say "the simulator recorded no crash report."
        return
    fi
    while IFS= read -r report; do
        written=$(head -n 1 "$report" | jq -r '.timestamp // empty' 2> /dev/null || true)
        say "the simulator's crash report, of ${written:-an unknown time}:"
        tail -n +2 "$report" | jq -r '
            def frames($images): .[0:40][] |
                "  \($images[.imageIndex].name // "?") \(.symbol // "+\(.imageOffset)")";
            .usedImages as $images
            | "captured: \(.captureTime // "?"), pid \(.pid // "?"), process launched \(.procLaunch // "?")",
              "exception: \(.exception // {} | [.type, .signal, .subtype] | map(select(. != null)) | join(" "))",
              "termination: \(.termination // {} | [.namespace, .code, .indicator] | map(select(. != null) | tostring) | join(" "))",
              ((.asi // {}) | to_entries[] | "\(.key): \(.value | tostring)"),
              (if .lastExceptionBacktrace then "last exception:", (.lastExceptionBacktrace | frames($images)) else empty end),
              "crashed thread:", (.threads[.faultingThread // 0].frames // [] | frames($images))' | scrub ||
            say "the report could not be read."
    done <<< "$reports"
}

# What the heartbeat (tests/device/WalkHeartbeat.cs) says about the UI thread at the end of a launch that
# has no final line and a page opened. Prints the clause that follows the verdict's "last page opened", and
# succeeds, or fails and prints nothing when the file or its last line says no such thing. The heartbeat has
# a thread of its own, so a last line that says that the ping has not run for a time is a UI thread that
# was blocked or starved, and not an app that was never started (that has no heartbeat or no line of the
# walk). Three cases, from the last line and the file's time:
# - The last line is older than heartbeat_stale_seconds at the end of the launch (launch_ended_at): the
#   heartbeat's thread was starved or the app stood still, and the line is not taken for the end state; the
#   clause says how old it is.
# - ui-age is at least ui_stall_seconds: the clause gives the age, and the step of the line (ui-step=,
#   which the Input page marks around its calls that leave the process) or, with none, that the UI thread
#   stood outside any marked step while the Input page's question to GameController (input-prepare=) was
#   out, which is a wait that GameController does on the main queue and no marked call of the page.
# - Otherwise no clause.
# ui_stall_seconds is low (a planted page that blocks the UI thread for 15 s, of which the runner may
# spend a few before it sees the page opened, must reach it even when the heartbeat's thread is slow), which
# costs nothing: the clause is added only to a launch that already failed, and it states the measured age.
ui_stall_seconds=5
heartbeat_stale_seconds=5
launch_ended_at=0
heartbeat_clause() {
    local line
    local age
    local step
    local prepare
    local modified
    [ -f "$heartbeat" ] || return 1
    line=$(tail -n 1 "$heartbeat")
    age=$(printf '%s\n' "$line" | sed -n 's/.* ui-age=\([0-9][0-9]*\)\.[0-9]s .*/\1/p')
    case "$age" in
        '' | *[!0-9]*) return 1 ;;
    esac
    modified=$(stat -f %m "$heartbeat" 2> /dev/null || true)
    case "$modified" in
        '' | *[!0-9]*) modified=$(stat -c %Y "$heartbeat" 2> /dev/null || true) ;;
    esac
    case "$modified" in
        '' | *[!0-9]*) ;;
        *)
            if [ $((launch_ended_at - modified)) -gt "$heartbeat_stale_seconds" ]; then
                echo "the heartbeat's last line was $((launch_ended_at - modified)) s old when the launch ended, so it says nothing of the UI thread at the end"
                return 0
            fi
            ;;
    esac
    [ "$age" -ge "$ui_stall_seconds" ] || return 1
    step=$(printf '%s\n' "$line" | sed -n 's/.* ui-step=\([a-z][a-z-]*\).*/\1/p')
    prepare=$(printf '%s\n' "$line" | sed -n 's/.* input-prepare=\([0-9][0-9]*\)\.[0-9]s.*/\1/p')
    if [ -n "$step" ]; then
        echo "the UI thread had not run its ping for $age s at the last beat of the heartbeat, in the step $step"
    elif [ -n "$prepare" ]; then
        echo "the UI thread had not run its ping for $age s at the last beat of the heartbeat, outside any marked step while the Input page's question to GameController had been out for $prepare s (GameController may be working on the main queue)"
    else
        echo "the UI thread had not run its ping for $age s at the last beat of the heartbeat"
    fi
}

# The heartbeat file of the app (tests/device/WalkHeartbeat.cs), one line a second: the first <first>
# lines and the last <last>, never more, through scrub. ui-age is the seconds since the UI thread last
# ran the heartbeat's ping, gc the collections of generations 0, 1 and 2, managed the managed heap and
# ws the working set.
show_heartbeat() {
    local first=$1
    local last=$2
    local count
    if [ ! -f "$heartbeat" ]; then
        say "the app wrote no heartbeat."
        return
    fi
    count=$(($(wc -l < "$heartbeat")))
    say "the app's heartbeat ($count lines; ui-age: seconds since the UI thread last ran its ping):"
    if [ "$count" -le $((first + last)) ]; then
        cut -c 1-200 "$heartbeat" | scrub || true
    else
        { head -n "$first" "$heartbeat"; [ "$first" -eq 0 ] || echo "..."; tail -n "$last" "$heartbeat"; } | cut -c 1-200 | scrub || true
    fi
}

# The walk's lines, the end of what the app printed and logged, and the crash reports, of a launch
# that failed.
explain() {
    local file
    # A launch is explained once: launch() explains one that never started the app, and the callers
    # that fail on its outcome explain again.
    if [ -n "$explained" ]; then
        say "the evidence of this launch was printed above."
        return 0
    fi
    explained=1
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::group::What the app and the simulator recorded"
    fi
    say "the launch began at $launched_at UTC."
    if [ -f "$lines" ]; then
        say "the walk's lines:"
        tail -n 120 "$lines" | scrub
    else
        say "the walk wrote no line."
    fi
    show_heartbeat 2 15
    if [ -f "$work/ran-away.txt" ]; then
        say "the app was ended because it took $(cat "$work/ran-away.txt") MB; the lines of guard-app above say what it was at."
        rm -f "$work/ran-away.txt"
    fi
    say "the end of the app's output:"
    tail -n 120 "$output" | scrub
    if [ -n "$lookup_cap" ] && [ -z "$container" ]; then
        say "the app's logs were not looked for: the launch never started the app and its data container is not known."
    elif find_lines; then
        for file in "$container"/Library/Caches/Paneport/logs/*; do
            [ -f "$file" ] || continue
            say "the end of the app's log $(basename "$file"):"
            tail -n 80 "$file" | scrub
        done
    fi
    show_crash_reports
    if [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::endgroup::"
    fi
}

# --- The planted pages ------------------------------------------------------------------------

# Each plant, the limit of its launch in seconds, how its outcome must start, and for the page that
# blocks the UI thread the seconds it may stay open and a second start that its outcome may have instead
# (the planted hang says that the UI thread had not run its ping, or, when the heartbeat's thread was starved
# so that its last line is old, how old that line was; both state a measure that only a heartbeat that
# works can give, and a missing heartbeat gives neither). The first launch after the boot of a new device
# took up to 172 seconds, so it has 480. A later launch took 9 to 29 seconds, and up to 55 on a slow
# runner (2026-12-17), where one wrote no line in 120, so each has 300. A limit costs time only when
# a launch never opens a page.
planted() {
    local plant=$1
    local seconds=$2
    local expected=$3
    local after_opening=${4:-}
    local other=${5:-$expected}
    local begun=$SECONDS
    launch "--page-walk-plant=$plant" "$seconds" "$after_opening"
    case "$outcome" in
        "$expected"* | "$other"*)
            say "planted $plant failed as expected in $((SECONDS - begun)) s: $outcome"
            # The heartbeat shows on every run, so that a log that needs it has seen it work.
            [ "$plant" != hang ] || show_heartbeat 0 1
            ;;
        "the simulator stopped answering"*)
            explain
            fail_wedged "The planted page $plant could not be tried: $outcome"
            ;;
        *)
            explain
            fail "The planted page $plant did not fail as it must: $outcome"
            ;;
    esac
}

self_check_samples
started=$SECONDS
planted load-error 480 "failed pages: Planted load-error: load error: "
planted creation-error 300 "failed pages: Developer > Planted creation-error: FAIL: System.InvalidOperationException"
planted no-view 300 "failed pages: Planted no-view: no view template matches "
planted layout-throw 300 "the app ended before the final line; the last page opened: Planted layout-throw"
planted early-end 300 "the app ended before the final line; the last page opened: Planted early-end"
planted hang 300 "no final line after 15 s with an open page; the last page opened: Planted hang; the UI thread had not run its ping for " 15 "no final line after 15 s with an open page; the last page opened: Planted hang; the heartbeat's last line was "
say "the planted pages took $((SECONDS - started)) s."

# --- The walk ---------------------------------------------------------------------------------

started=$SECONDS
launch --page-walk "$limit"
grep '^page-walk: ' "$lines" 2> /dev/null | scrub || true
if [ "$outcome" = passed ] && ! grep -q '^page-walk: ok Developer > ' "$lines"; then
    outcome="the walk opened no page of the developer menu"
fi
if [ "$outcome" = passed ]; then
    say "every page opened, in $((SECONDS - started)) s."
    if [ -n "$keep_device" ]; then
        printf '%s\n' "$device" > "$keep_device"
        # The services that are stopped stay stopped, so their list goes with the simulated iPhone. Nothing adds to
        # it once quiet-simulator.sh has ended.
        if [ -n "$quiet_pid" ]; then
            kill "$quiet_pid" 2> /dev/null || true
            wait "$quiet_pid" 2> /dev/null || true
            quiet_pid=
        fi
        rm -f "$keep_device.stopped"
        stopped=${PANEPORT_WALK_STATE:-$work}/stopped.txt
        [ ! -f "$stopped" ] || cp "$stopped" "$keep_device.stopped"
        say "the simulated iPhone stays up for the pictures."
        # clean_up deletes what device names.
        device=
    fi
    exit 0
fi

explain
# Only the outcome that launch() gives a launch that never started the app and left no line, no
# heartbeat and no crash report, or whose app started too late (settle_early_cut), has the status of a
# simulator that stopped answering.
case "$outcome" in
    "the simulator stopped answering"*) fail_wedged "$outcome" ;;
esac
fail "$outcome"
