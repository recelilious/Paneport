#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks what the processes of a session cost on the hot paths of the Wine fork's ntdll.so:
#
#   - get_unix_process(), the inline function of include/wine/unix_process.h that finds the record
#     of the calling thread's Windows process (docs/design/pseudo-processes.md section 4.2). Every
#     function of a Unix library that reads the state of a process runs it.
#   - The test of whether the thread was ended, which stands at each of the two returns to the
#     program, that of a system call and that of a Unix call, and before a callback into it
#     (section 10.1 of the design).
#
#   eng/mac/check-process-accessor.sh <Wine build folder>
#   eng/mac/check-process-accessor.sh --self-test <Wine build folder>
#
# The folder is a build of the fork for arm64 macOS or iOS that is configured and not yet made. The
# script asks its Makefile for the commands that compile two objects of ntdll.so. With the compiler
# and flags of the one it compiles a function that only returns the record. The other is the file of
# the returns itself. It reads the assembly of both.
#
# The bound of the function is 5 instructions, of which 2 are loads, on the way that a guest thread takes: read the
# register that points at the thread-specific data, clear its low bits, load slot 6, test it for a
# TEB, and load the record from the TEB. None of them can be left out, so the bound is also the
# least that the function can cost. That way must hold no call. The other way, of a thread without a
# TEB in the slot, must be one jump to __wine_unix_process. With the return, the function has 7
# instructions at most.
#
# The bound of a return is also 5 instructions, of which 2 are loads: the TEB in the same three
# steps, the mark in it, and the branch. Before a callback the TEB is in a register already, so the
# test is one load and the branch. The label of each test, which ends in _tested, must stand right
# before its branch, because a signal that comes after it counts as one in the program's code.
#
# --self-test compiles planted accessors and reads planted returns, and passes only if the check
# fails on each and passes those that are as they should be. eng/mac/build-wine.sh and
# build-wine-ios.sh run both after they have configured. Bash 3.2 (C-0010 section 1).

set -euo pipefail

say() {
    printf 'check-process-accessor: %s\n' "$*"
}

fail() {
    printf 'check-process-accessor: %s\n' "$*" >&2
    exit 1
}

usage="usage: eng/mac/check-process-accessor.sh [--self-test] <Wine build folder>"
self_test=false
if [ "${1:-}" = --self-test ]; then
    self_test=true
    shift
fi
[ $# -eq 1 ] || fail "$usage"
build=$1
[ -f "$build/Makefile" ] || fail "$build holds no Makefile, so it is no configured build of the Wine fork."

# Sets compiler, source and flags to the parts of the command that compiles an object, which the
# Makefile breaks into lines with backslashes.
read_command() {
    local object=$1 plan command
    plan=$(cd "$build" && make -n "$object") || fail "make cannot say how it would build $object in $build."
    command=$(LC_ALL=C awk -v wanted=" -c -o $object " '
        {
            whole = whole $0
            if (sub(/\\$/, "", whole)) next
            if (index(whole, wanted)) print whole
            whole = ""
        }' <<< "$plan")
    [ -n "$command" ] \
        || fail "make would not compile $object in $build. The build must be configured and not yet made."
    compiler=${command%% -c -o "$object" *}
    flags=${command#* -c -o "$object" }
    source=${flags%% *}
    flags=${flags#* }
}
object=dlls/ntdll/unix/unix_process.o
read_command "$object"

folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-accessor.XXXXXX")
cat > "$folder/probe.c" << 'EOF'
#include "wine/unix_process.h"
struct unix_process *probe(void);
struct unix_process *probe(void) { return get_unix_process(); }
EOF

# Compiles the probe with the header of the build, or with the one in a folder that is named, and
# judges its instructions. Prints what it counted, or each fault and the code and returns 1.
check_accessor() {
    local headers=${1:-} assembly="$folder/probe.s"
    (cd "$build" && sh -c "$compiler -S -o '$assembly' ${headers:+-I'$headers'} '$folder/probe.c' $flags") \
        || fail "the probe does not compile with the command of $object."
    # The file holds one function, so every instruction in it counts, also those of an accessor that
    # was not put in place. A directive starts with a dot and a comment with a semicolon.
    LC_ALL=C awk '
        /^[ \t]*\.section[ \t]+__DWARF/ { exit }
        /^[A-Za-z_][A-Za-z0-9_]*:/ && !/^L(tmp|func)/ { code = code $0 "\n" }
        /^[ \t]+[a-z]/ {
            code = code $0 "\n"
            instructions++
            if ($1 ~ /^ld/) loads++
            else if ($1 == "ret") returns++
            else if ($1 ~ /^bl/) calls = calls " " $2
            else if ($1 == "b" && $2 == "___wine_unix_process") slow++
            else if ($1 ~ /^br/ || ($1 == "b" && $2 !~ /^L/)) calls = calls " " $2
        }
        function fault(text) {
            printf "check-process-accessor: get_unix_process has %s\n", text
            faults++
        }
        END {
            if (instructions > 7) fault(instructions " instructions, not 7 at most")
            if (loads > 2) fault(loads " loads, not 2 at most")
            if (calls != "") fault("a call or a jump out of the function:" calls)
            if (returns != 1) fault(returns + 0 " returns, not 1: a guest thread must come back without a call")
            if (slow != 1) fault(slow + 0 " jumps to __wine_unix_process, not 1")
            if (faults) printf "%s", code
            else printf "check-process-accessor: get_unix_process has %d instructions, %d of them loads, and %s\n",
                instructions - returns - slow, loads, "no call, beside the return and the jump of the slow way"
            exit faults ? 1 : 0
        }' "$assembly"
}

# Judges the tests of the thread's mark in the assembly of signal_arm64.c, which holds the text of
# the dispatchers as the file has it, but for the names of local labels. A test begins at the last
# label, call or branch before it.
# Prints the bounds, or each fault with the code and returns 1.
check_returns() {
    LC_ALL=C awk '
        BEGIN {
            split("__wine_syscall_dispatcher __wine_unix_call_dispatcher call_user_mode_callback", names, " ")
            what["__wine_syscall_dispatcher"] = "the return of a system call"
            what["__wine_unix_call_dispatcher"] = "the return of a Unix call"
            what["call_user_mode_callback"] = "the way into a callback"
            begin["__wine_syscall_dispatcher"] = "L__wine_syscall_dispatcher_return"
            begin["__wine_unix_call_dispatcher"] = "blr"
            begin["call_user_mode_callback"] = "a local label"
            most["__wine_syscall_dispatcher"] = most["__wine_unix_call_dispatcher"] = 5
            most["call_user_mode_callback"] = 2
        }
        function fault(text) {
            printf "check-process-accessor: %s\n", text
            faults++
        }
        function restart(text) {
            since = text
            count = loads = 0
            code = ""
        }
        function judge(name, first,    before) {
            seen[name] = 1
            before = faults
            if (first != "cbnz") fault(what[name] " has " first ", not cbnz, after the label of its test")
            if (since != begin[name]) fault("the test at " what[name] " follows " since ", not " begin[name])
            if (count > most[name])
                fault("the test at " what[name] " has " count " instructions, not " most[name] " at most")
            if (loads > int(most[name] / 2))
                fault("the test at " what[name] " has " loads " loads, not " int(most[name] / 2) " at most")
            if (faults > before) printf "%s", code
        }
        {
            line = $0
            while (match(line, /^[ \t]*[A-Za-z0-9_.$]+:/)) {
                label = substr(line, RSTART, RLENGTH - 1)
                line = substr(line, RSTART + RLENGTH)
                sub(/^[ \t]*/, "", label)
                name = label
                if (sub(/^L/, "", name) && sub(/_tested$/, "", name) && name in what) pending = name
                else restart(label ~ /^(Ltmp)?[0-9]+$/ ? "a local label" : label)
            }
            if (line !~ /^[ \t]*[a-z]/) next
            split(line, word)
            count++
            code = code line "\n"
            if (word[1] ~ /^ld/) loads++
            if (pending != "") judge(pending, word[1])
            pending = ""
            if (word[1] ~ /^(b|bl|blr|br|ret|b\..*|cbn?z|tbn?z)$/) restart(word[1])
        }
        END {
            for (i = 1; i in names; i++)
                if (!(names[i] in seen)) fault(what[names[i]] " has no test of whether the thread was ended")
            if (!faults) {
                printf "check-process-accessor: the test of an ended thread has at most 5 instructions, 2 of them "
                print "loads, at both returns to the program, and 2, 1 of them a load, before a callback"
            }
            exit faults ? 1 : 0
        }' "$1"
}

# Compiles the file of the returns as the build does, and judges it.
check_dispatchers() {
    local object=dlls/ntdll/unix/signal_arm64.o assembly="$folder/signal.s"
    read_command "$object"
    (cd "$build" && sh -c "$compiler -S -o '$assembly' $source $flags") \
        || fail "$source does not compile with the command of $object."
    check_returns "$assembly"
}

# Plants a header whose accessor has this body, after these declarations.
plant() {
    local name=$1 declarations=$2 body=$3
    mkdir -p "$folder/$name/wine"
    cat > "$folder/$name/wine/unix_process.h" << EOF
struct unix_process { unsigned int slot; };
extern struct unix_process *__wine_unix_process(void);
$declarations
static inline struct unix_process *get_unix_process(void)
{
    char **tsd;
    __asm__( "mrs %0, tpidrro_el0" : "=r" (tsd) );
    tsd = (char **)((unsigned long)tsd & ~7ul);
    $body
}
EOF
}

# The check must fail on the planted accessor and print the text.
expect_fault() {
    local name=$1 wanted=$2 output status=0
    plant "$name" "$3" "$4"
    output=$(check_accessor "$folder/$name" 2>&1) || status=$?
    if [ "$status" -eq 0 ]; then
        fail "self-test: the check passed the planted accessor $name."
    fi
    if ! grep -qF -- "$wanted" <<< "$output"; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check did not print for the planted accessor $name: $wanted"
    fi
}

# Plants returns as they should be, changed by a script of sed. The first uses x16 for its test and
# the second x17, so that a script can name the one or the other.
plant_returns() {
    sed -e "$1" > "$folder/returns.s" << 'EOF'
_call_user_mode_callback:
	str	x1, [x4, #0x378]
	cbz	w11, 1f
	mov	x4, x22
1:	ldr	w11, [x4, #0x384]
	; one more
Lcall_user_mode_callback_tested:
	cbnz	w11, 2f
	mov	sp, x0
	br	x3
2:	bl	_leave_killed_thread
___wine_syscall_dispatcher:
	blr	x23
	mov	sp, x22
L__wine_syscall_dispatcher_return:
	mrs	x16, tpidrro_el0
	and	x16, x16, #0xfffffffffffffff8
	ldr	x16, [x16, #0x30]
	ldr	w16, [x16, #0x384]
L__wine_syscall_dispatcher_tested:
	cbnz	w16, 3f
	ldr	w16, [sp, #0x10c]
	br	x16
___wine_unix_call_dispatcher:
	mov	x0, x2
	blr	x16
	mrs	x17, tpidrro_el0
	and	x17, x17, #0xfffffffffffffff8
	ldr	x17, [x17, #0x30]
	ldr	w17, [x17, #0x384]
L__wine_unix_call_dispatcher_tested:
	cbnz	w17, 1f
	br	x17
EOF
}

# The check must fail on the planted returns and print the text.
expect_return_fault() {
    local wanted=$1 output status=0
    plant_returns "$2"
    output=$(check_returns "$folder/returns.s" 2>&1) || status=$?
    [ "$status" -ne 0 ] || fail "self-test: the check passed planted returns, which should give: $wanted"
    if ! grep -qF -- "$wanted" <<< "$output"; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check did not print for planted returns: $wanted"
    fi
}

if [ "$self_test" = true ]; then
    slow='return __wine_unix_process();'
    plant good '' "if (tsd[6]) return *(struct unix_process **)(tsd[6] + 0x388); $slow"
    if ! output=$(check_accessor "$folder/good" 2>&1); then
        printf '%s\n' "$output" >&2
        fail "self-test: the check failed on an accessor that is as it should be."
    fi
    expect_fault always_calls "0 returns, not 1" '' "$slow"
    expect_fault third_load "3 loads, not 2 at most" '' \
        "if (tsd[6]) return **(struct unix_process ***)(tsd[6] + 0x388); $slow"
    expect_fault longer "8 instructions, not 7 at most" '' \
        "if (tsd[6]) return *(struct unix_process **)(tsd[6] + 0x388) + 1; $slow"
    expect_fault calls "a call or a jump out of the function: _in_guest" 'extern int in_guest( void * );' \
        "if (in_guest( tsd[6] )) return *(struct unix_process **)(tsd[6] + 0x388); $slow"
    expect_fault other_slow_way "0 jumps to __wine_unix_process, not 1" \
        'extern struct unix_process *other(void);' \
        "if (tsd[6]) return *(struct unix_process **)(tsd[6] + 0x388); return other();"
    expect_fault not_inline "a call or a jump out of the function: _find" \
        "__attribute__((noinline)) static struct unix_process *find( char **tsd ) \
{ if (tsd[6]) return *(struct unix_process **)(tsd[6] + 0x388); $slow }" 'return find( tsd );'

    plant_returns ''
    if ! output=$(check_returns "$folder/returns.s" 2>&1); then
        printf '%s\n' "$output" >&2
        fail "self-test: the check failed on returns that are as they should be."
    fi
    expect_return_fault "the test at the return of a system call has 3 loads, not 2 at most" \
        's/and.*x16, x16, .*/ldr x16, [x16, #0x8]/'
    expect_return_fault "the test at the way into a callback has 3 instructions, not 2 at most" \
        's/; one more/nop/'
    expect_return_fault "the return of a Unix call has no test of whether the thread was ended" \
        '/unix_call_dispatcher_tested/d'
    expect_return_fault "the return of a system call has mov, not cbnz, after the label of its test" \
        's/cbnz.*w16, 3f/mov x0, x0/'
    expect_return_fault "the test at the return of a Unix call follows bl, not blr" \
        's/mrs.*x17, .*/bl _other/'
    say "self-test: the check failed on each of 6 planted accessors and 5 planted returns, and passed good ones"
    rm -r "$folder"
    exit 0
fi

accessor=good returns=good
check_accessor || accessor=bad
check_dispatchers || returns=bad
rm -r "$folder"
[ "$accessor" = good ] \
    || fail "the accessor costs more than docs/design/pseudo-processes.md section 4.2 allows; its code is above."
[ "$returns" = good ] \
    || fail "a way back to the program is not as section 10.1 of the design has it; what is wrong is above."
