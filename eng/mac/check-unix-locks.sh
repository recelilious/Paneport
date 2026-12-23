#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks that the Unix libraries of the Wine fork take every lock through the counted helpers
# (docs/design/pseudo-processes.md section 10.1). In single-process mode several Windows
# processes share these locks, so no thread may end while it holds one. ntdll counts the locks
# of each thread in the helpers of include/wine/unix_process.h, and does not see a lock that a
# library takes without them.
#
#   eng/mac/check-unix-locks.sh <Wine source folder>
#   eng/mac/check-unix-locks.sh --self-test
#
# It reads every .c, .h and .m file of the folders below, except those of a folder named tests.
# The files of the PE side are read too: they hold no such call, and a rule that sorted them out
# could leave out a file of the Unix side. A name counts wherever it stands as a whole word of the
# code, so in a macro, as an address and under an #if as well, but not in a comment or a string.
# Every finding is printed with its file and line and with what to use instead, and the script
# exits with 1 when there is one.
#
# --self-test plants one fault of each kind in a small source tree and passes only if the check
# fails on each, with its file and line, and passes the tree without them. eng/mac/build-wine.sh
# runs both before it builds, and holds this script's SHA-256, so that the cache of the Wine build
# follows it. The script needs only awk, so it also runs on a checkout on another system.
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

say() {
    printf 'check-unix-locks: %s\n' "$*"
}

fail() {
    printf 'check-unix-locks: %s\n' "$*" >&2
    exit 1
}

folders='dlls/ntdll/unix dlls/win32u dlls/wineios.drv dlls/winecoreaudio.drv dlls/opengl32
dlls/ws2_32 dlls/crypt32 dlls/secur32 dlls/nsiproxy.sys dlls/dwrite include/wine'

# The names that count, each with what to use instead. A * stands for any ending but that of a
# type, _t. A semaphore and a dispatch queue have no owner that could end, so they are not here.
locks='
pthread_mutex_lock|unix_mutex_lock, or mutex_lock in ntdll
pthread_mutex_trylock|unix_mutex_trylock, which returns 1 when it took the lock
pthread_mutex_timedlock|unix_mutex_lock, because no helper gives up after a time
pthread_mutex_unlock|unix_mutex_unlock, or mutex_unlock in ntdll
pthread_once|unix_once, whose routine returns whether it succeeded
dispatch_once|unix_once, whose routine returns whether it succeeded
dispatch_once_f|unix_once, whose routine returns whether it succeeded
pthread_rwlock_*|a mutex with unix_mutex_lock, because no helper counts a read-write lock
os_unfair_lock_lock|unix_unfair_lock
os_unfair_lock_lock_with_options|unix_unfair_lock
os_unfair_lock_lock_with_flags|unix_unfair_lock
os_unfair_lock_trylock|unix_unfair_trylock
os_unfair_lock_unlock|unix_unfair_unlock
@synchronized|a mutex with unix_mutex_lock
NSLock|a mutex with unix_mutex_lock
NSRecursiveLock|a mutex with unix_mutex_lock
NSCondition|a mutex with unix_mutex_lock
NSConditionLock|a mutex with unix_mutex_lock
pthread_cond_wait|pthread_cond_timedwait, and list it in this script with what ends the wait
pthread_cond_timedwait|it only where this script lists it with what ends the wait
pthread_cond_timedwait_relative_np|it only where this script lists it with what ends the wait
'

# Where such a name may stand: the file, the name, how often, and why. The number is exact. One
# more is a finding, and so is one less, so that the list neither covers a new call nor outlives an
# old one.
#
# A condition wait is not a lock call, but it gives its mutex back and takes it again. The count is
# right before and after it, because a helper took the mutex and the thread has it again. During the
# wait the thread still counts as holding it, so nothing can end the thread there, and the end of
# its process waits for it. So a wait may stand only where something ends it, and the reason says
# what: a deadline, or a signal that the end of the process sends.
#
# A function may count a lock itself, where no helper fits. Its rows then name the function that
# counts as well, so that the check fails when the count goes and the lock stays. In a file with
# such a row, and in no other, that name counts as the names above do.
exceptions='
include/wine/unix_process.h|pthread_mutex_lock|1|the helper unix_mutex_lock
include/wine/unix_process.h|pthread_mutex_trylock|1|the helper unix_mutex_trylock
include/wine/unix_process.h|pthread_mutex_unlock|1|the helper unix_mutex_unlock
include/wine/unix_process.h|os_unfair_lock_lock|1|the helper unix_unfair_lock
include/wine/unix_process.h|os_unfair_lock_trylock|1|the helper unix_unfair_trylock
include/wine/unix_process.h|os_unfair_lock_unlock|1|the helper unix_unfair_unlock
dlls/ntdll/unix/unix_private.h|pthread_mutex_lock|1|the helper mutex_lock
dlls/ntdll/unix/unix_private.h|pthread_mutex_unlock|1|the helper mutex_unlock
dlls/ntdll/unix/paneport.c|pthread_mutex_lock|2|interrupt_mutex, which only the server and the reaper take
dlls/ntdll/unix/paneport.c|pthread_mutex_unlock|2|the end of the two
dlls/ntdll/unix/unix_process.c|pthread_mutex_unlock|1|paneport_fault_in_call, for a system call that crashed
dlls/ntdll/unix/unix_process.c|os_unfair_lock_unlock|1|the same, for the other kind of lock
dlls/ntdll/unix/virtual.c|enter_unix_lock_type|1|lock_virtual_mutex, which counts the lock itself
dlls/ntdll/unix/virtual.c|pthread_mutex_trylock|1|lock_virtual_mutex, after it counted the lock
dlls/ntdll/unix/virtual.c|pthread_mutex_lock|1|lock_virtual_mutex, when the lock was not free
dlls/win32u/vulkan.c|__wine_unix_lock_enter|3|before each of the three locks below
dlls/win32u/vulkan.c|__wine_unix_lock_leave|3|after each of the three unlocks below
dlls/win32u/vulkan.c|pthread_rwlock_init|1|the start of the lock, which takes nothing
dlls/win32u/vulkan.c|pthread_rwlock_rdlock|1|a look for an object, counted there
dlls/win32u/vulkan.c|pthread_rwlock_wrlock|2|an object added and one removed, counted there
dlls/win32u/vulkan.c|pthread_rwlock_unlock|3|the end of the three
dlls/win32u/vulkan.c|pthread_rwlock_destroy|1|the end of the lock, which takes nothing
dlls/wineios.drv/iosdrv_main.c|pthread_cond_timedwait|1|iosdrv_wait: its deadline ends the wait
dlls/winecoreaudio.drv/coremidi.c|pthread_cond_wait|1|unix_midi_notify_wait: the reap step STOP signals it
dlls/nsiproxy.sys/icmp_echo.c|pthread_mutex_lock|8|echo requests of the driver, which single-process mode does not run
dlls/nsiproxy.sys/icmp_echo.c|pthread_mutex_unlock|13|the same
dlls/nsiproxy.sys/icmp_echo.c|pthread_once|2|the same
'

# Checks a source tree. Prints each finding and returns 1 when there is one.
check_tree() {
    local source=$1 folder files findings line status=0 count
    for folder in $folders; do
        [ -d "$source/$folder" ] || fail "$source has no folder $folder, so it is not the source of the Wine fork."
    done
    # shellcheck disable=SC2086 # The folders are words of their own.
    files=$(cd "$source" && find $folders -name tests -prune -o -type f \
        \( -name '*.c' -o -name '*.h' -o -name '*.m' \) -print | LC_ALL=C sort) \
        || fail "the files of $source cannot be listed."
    [ -n "$files" ] || fail "$source has no source file in the folders to check."
    findings=$({
        sed -n 's/^\(.*|\)/lock|\1/p' <<< "$locks"
        sed -n 's/^\(.*|\)/exception|\1/p' <<< "$exceptions"
        sed 's/^/file|/' <<< "$files"
    } | (cd "$source" && LC_ALL=C awk -F '|' '
        # The code of a line, without comments and without what strings and characters hold. A
        # comment and a string that ends in a backslash go on in the next line. Anything else that
        # is open at the end of the line, such as the apostrophe of an #error, ends there.
        function code_of(line,    code, two) {
            code = ""
            for (;;) {
                if (comment) {
                    if (!match(line, /\*\//)) return code
                    comment = 0
                    code = code " "
                    line = substr(line, RSTART + 2)
                } else if (quote != "") {
                    if (!match(line, quote_ends[quote])) {
                        quote = ""
                        return code
                    }
                    if (substr(line, RSTART, 1) == quote) {
                        quote = ""
                        code = code " "
                        line = substr(line, RSTART + 1)
                    } else if (RSTART < length(line)) {
                        line = substr(line, RSTART + 2)
                    } else {
                        return code
                    }
                } else {
                    if (!match(line, marks)) return code line
                    code = code substr(line, 1, RSTART - 1)
                    two = substr(line, RSTART, 2)
                    line = substr(line, RSTART + 1)
                    if (two == "//") return code
                    if (two == "/*") {
                        comment = 1
                        line = substr(line, 2)
                    } else if (substr(two, 1, 1) == "/") {
                        code = code "/"
                    } else {
                        quote = substr(two, 1, 1)
                    }
                }
            }
        }

        # The advice for a word of the code, or "" when it is no lock.
        function advice_for(word,    i) {
            if (word in advice) return advice[word]
            if (word ~ /_t$/) return ""
            for (i = 1; i <= prefixes; i++)
                if (index(word, prefix[i]) == 1) return prefix_advice[i]
            return ""
        }

        function check_file(file,    line, number, result, word, before, instead) {
            comment = 0
            quote = ""
            number = 0
            while ((result = (getline line < file)) > 0) {
                number++
                sub(/\r$/, "", line)
                line = code_of(line)
                if (line !~ /[Ll]ock|once|[Cc]ond|synchronized/) continue
                while (match(line, /[A-Za-z_][A-Za-z0-9_]*/)) {
                    word = substr(line, RSTART, RLENGTH)
                    before = substr(line, 1, RSTART - 1)
                    line = substr(line, RSTART + RLENGTH)
                    if (word == "synchronized" && before ~ /@[ \t]*$/) word = "@synchronized"
                    if ((instead = advice_for(word)) == "") {
                        if (!((file, word) in allowed)) continue
                        instead = "it only as often as this script lists it"
                    }
                    found++
                    found_file[found] = file
                    found_line[found] = number
                    found_word[found] = word
                    found_advice[found] = instead
                    seen[file, word]++
                }
            }
            close(file)
            if (result < 0) {
                printf "%s: cannot be read\n", file
                findings++
            }
        }

        BEGIN {
            marks = "[\"\047/]"
            quote_ends["\""] = "[\"\\\\]"
            quote_ends["\047"] = "[\047\\\\]"
        }

        $1 == "lock" {
            if ($2 ~ /\*$/) {
                prefixes++
                prefix[prefixes] = substr($2, 1, length($2) - 1)
                prefix_advice[prefixes] = $3
            } else {
                advice[$2] = $3
            }
        }

        $1 == "exception" {
            listed++
            listed_file[listed] = $2
            listed_word[listed] = $3
            allowed[$2, $3] = $4
        }

        $1 == "file" { check_file($2) }

        END {
            for (i = 1; i <= found; i++) {
                times = allowed[found_file[i], found_word[i]] + 0
                count = seen[found_file[i], found_word[i]]
                if (count <= times) continue
                printf "%s:%d: %s: use %s", found_file[i], found_line[i], found_word[i], found_advice[i]
                if (times) printf " (the list allows %d in this file, which has %d)", times, count
                printf "\n"
                findings++
            }
            for (i = 1; i <= listed; i++) {
                times = allowed[listed_file[i], listed_word[i]]
                count = seen[listed_file[i], listed_word[i]] + 0
                if (count >= times) continue
                printf "%s: %s: the list allows %d in this file, which has %d: correct the list\n",
                    listed_file[i], listed_word[i], times, count
                findings++
            }
            exit findings ? 1 : 0
        }')) || status=$?
    [ "$status" -le 1 ] || fail "awk failed with $status."
    if [ "$status" -ne 0 ]; then
        while IFS= read -r line; do
            say "$line" >&2
        done <<< "$findings"
        count="$(wc -l <<< "$findings" | tr -d ' ') findings"
        [ "$count" != "1 findings" ] || count="1 finding"
        say "$count: a thread that ends can leave a lock held for good when no helper of" \
            "include/wine/unix_process.h counts it" >&2
        return 1
    fi
    say "$(wc -l <<< "$files" | tr -d ' ') files checked: every lock goes through the counted helpers," \
        "but for the $(grep -c '|' <<< "$exceptions") listed exceptions"
}

# Makes a tree that the check passes, with every folder and with each listed exception as often as
# the list allows it.
make_clean_tree() {
    local tree=$1 folder file name times reason
    for folder in $folders; do
        mkdir -p "$tree/$folder"
    done
    while IFS='|' read -r file name times reason; do
        [ -n "$file" ] || continue
        [ -n "$reason" ] || fail "self-test: the exception $file, $name has no reason."
        while [ "$times" -gt 0 ]; do
            printf '    %s( &lock );\n' "$name" >> "$tree/$file"
            times=$((times - 1))
        done
    done <<< "$exceptions"
    mkdir -p "$tree/dlls/win32u/tests"
    printf 'pthread_mutex_lock( &lock );\n' > "$tree/dlls/win32u/tests/planted.c"
    # Names in comments, strings and characters, types, and words that only hold a name.
    cat > "$tree/dlls/win32u/clean.c" << 'EOF'
/* pthread_mutex_lock( &lock ) and "a quote,
 * pthread_mutex_unlock( &lock ) in the comment's second line */
static pthread_once_t once = PTHREAD_ONCE_INIT; // pthread_once( &once, init )
static pthread_rwlock_t *rwlock; /* " */ static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
static const char text[] = "/* pthread_mutex_lock( &lock )", other[] = "\"pthread_once( &once, init )";
static const char more[] = "a string that goes on \
in the next line: pthread_mutex_lock( &lock )";
static const char quote = '"', apostrophe = '\'', slash = '/'; /* pthread_rwlock_rdlock( rwlock ) */
#error An apostrophe that nothing closes isn't pthread_mutex_lock( &lock )
static int my_pthread_mutex_lock, pthread_mutex_lock_count, synchronized = 6 / 2;
void clean(void) { unix_mutex_lock( &lock ); unix_mutex_unlock( &lock ); os_unfair_lock_assert_owner( u ); }
void counted(void) { __wine_unix_lock_enter(); work(); __wine_unix_lock_leave(); }
EOF
}

# The check must fail on the tree and print each of the texts.
expect_finding() {
    local tree=$1 wanted output status=0
    shift
    output=$(check_tree "$tree" 2>&1) || status=$?
    if [ "$status" -eq 0 ]; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check passed a planted fault ($1)."
    fi
    for wanted in "$@"; do
        if ! grep -qF -- "$wanted" <<< "$output"; then
            printf '%s\n' "$output" >&2
            fail "self-test: the check did not print: $wanted"
        fi
    done
    planted=$((planted + 1))
}

# Plants a file whose last line holds the fault, which must be the only finding.
plant() {
    local tree=$1 file=$2 name=$3 text=$4 line
    printf '%s\n' "$text" > "$tree/$file"
    line=$(wc -l < "$tree/$file" | tr -d ' ')
    expect_finding "$tree" "check-unix-locks: $file:$line: $name: use " "check-unix-locks: 1 finding:"
    rm "$tree/$file"
}

self_test() {
    local folder tree planted=0
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-unix-locks.XXXXXX")
    tree="$folder/clean"
    make_clean_tree "$tree"
    check_tree "$tree" || fail "self-test: the check failed on a tree without a fault."

    # Each kind of lock, over the folders and the kinds of files.
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock $'\n    pthread_mutex_lock( &lock );'
    plant "$tree" dlls/ntdll/unix/planted.h pthread_mutex_trylock 'if (!pthread_mutex_trylock( &lock )) return;'
    plant "$tree" dlls/ws2_32/planted.c pthread_mutex_unlock '    pthread_mutex_unlock( &lock );'
    plant "$tree" dlls/ws2_32/planted.c pthread_mutex_timedlock 'pthread_mutex_timedlock( &lock, &time );'
    plant "$tree" dlls/opengl32/planted.c pthread_once 'pthread_once( &once, init );'
    plant "$tree" dlls/wineios.drv/planted.m dispatch_once 'dispatch_once( &once, ^{ init(); } );'
    plant "$tree" dlls/wineios.drv/planted.m dispatch_once_f 'dispatch_once_f( &once, NULL, init );'
    plant "$tree" dlls/win32u/planted.c pthread_rwlock_rdlock 'pthread_rwlock_rdlock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_rwlock_tryrdlock 'pthread_rwlock_tryrdlock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_rwlock_wrlock 'pthread_rwlock_wrlock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_rwlock_unlock 'pthread_rwlock_unlock( &lock );'
    plant "$tree" dlls/winecoreaudio.drv/planted.c os_unfair_lock_lock 'os_unfair_lock_lock( &lock );'
    plant "$tree" dlls/winecoreaudio.drv/planted.c os_unfair_lock_lock_with_options \
        'os_unfair_lock_lock_with_options( &lock, 0 );'
    plant "$tree" dlls/winecoreaudio.drv/planted.c os_unfair_lock_lock_with_flags \
        'os_unfair_lock_lock_with_flags( &lock, 0 );'
    plant "$tree" dlls/winecoreaudio.drv/planted.c os_unfair_lock_trylock 'os_unfair_lock_trylock( &lock );'
    plant "$tree" dlls/winecoreaudio.drv/planted.c os_unfair_lock_unlock 'os_unfair_lock_unlock( &lock );'
    plant "$tree" dlls/wineios.drv/planted.m @synchronized '    @synchronized (self) { count++; }'
    plant "$tree" dlls/wineios.drv/planted.m @synchronized '    @ synchronized(self) { count++; }'
    plant "$tree" dlls/wineios.drv/planted.m NSLock 'NSLock *lock;'
    plant "$tree" dlls/wineios.drv/planted.m NSRecursiveLock 'NSRecursiveLock *lock;'
    plant "$tree" dlls/wineios.drv/planted.m NSCondition 'NSCondition *condition;'
    plant "$tree" dlls/wineios.drv/planted.m NSConditionLock 'NSConditionLock *lock;'
    plant "$tree" dlls/winecoreaudio.drv/planted.c pthread_cond_wait 'pthread_cond_wait( &cond, &lock );'
    plant "$tree" dlls/ntdll/unix/planted.c pthread_cond_timedwait 'pthread_cond_timedwait( &cond, &lock, &t );'
    plant "$tree" dlls/ntdll/unix/planted.c pthread_cond_timedwait_relative_np \
        'pthread_cond_timedwait_relative_np( &cond, &lock, &t );'

    # A folder below the ones that are named, and a header that a library could include.
    mkdir "$tree/dlls/win32u/dibdrv"
    plant "$tree" dlls/win32u/dibdrv/planted.c pthread_mutex_lock 'pthread_mutex_lock( &lock );'
    plant "$tree" include/wine/planted.h pthread_mutex_lock '    pthread_mutex_lock( &surface->mutex );'

    # Code after what looks like the start of a comment or a string, and uses in other forms.
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock '/* a comment */ pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock $'/* two\nlines */ pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock 'puts( "/*" ); pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock 'puts( "http://" ); pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock 'puts( "\\" ); pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock $'puts( "a \\\nb" ); pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock "c = '\"'; pthread_mutex_lock( &lock );"
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock "c = '\\''; pthread_mutex_lock( &lock );"
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock $'#error isn\'t closed\npthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock 'x = a / b; pthread_mutex_lock( &lock );'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock '#define TAKE(l) pthread_mutex_lock( l )'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock 'static int (*take)( void * ) = &pthread_mutex_lock;'
    plant "$tree" dlls/win32u/planted.c pthread_mutex_lock $'pthread_mutex_lock( &lock );\r'

    # The list is exact: one call more than it allows, one less, and a folder that is not there.
    cp -R "$tree" "$folder/more"
    printf '    pthread_cond_timedwait( &cond, &lock, &time );\n' >> "$folder/more/dlls/wineios.drv/iosdrv_main.c"
    expect_finding "$folder/more" "dlls/wineios.drv/iosdrv_main.c:2: pthread_cond_timedwait: use " \
        "(the list allows 1 in this file, which has 2)"
    cp -R "$tree" "$folder/less"
    : > "$folder/less/dlls/winecoreaudio.drv/coremidi.c"
    expect_finding "$folder/less" "coremidi.c: pthread_cond_wait: the list allows 1 in this file, which has 0"

    # So are the rows of a function that counts its lock itself: a lock without its count, and a
    # count that is not on the list.
    cp -R "$tree" "$folder/uncounted"
    grep -v enter_unix_lock_type "$tree/dlls/ntdll/unix/virtual.c" > "$folder/uncounted/dlls/ntdll/unix/virtual.c"
    expect_finding "$folder/uncounted" "check-unix-locks: 1 finding:" \
        "virtual.c: enter_unix_lock_type: the list allows 1 in this file, which has 0: correct the list"
    cp -R "$tree" "$folder/counted"
    printf '    __wine_unix_lock_enter();\n' >> "$folder/counted/dlls/win32u/vulkan.c"
    expect_finding "$folder/counted" "vulkan.c:15: __wine_unix_lock_enter: use it only as often as this script" \
        "(the list allows 3 in this file, which has 4)" "check-unix-locks: 4 findings:"
    cp -R "$tree" "$folder/missing"
    rm -r "$folder/missing/dlls/ws2_32"
    expect_finding "$folder/missing" "has no folder dlls/ws2_32"

    rm -r "$folder"
    say "self-test: the check failed on each of $planted planted faults and passed the tree without them"
}

[ $# -eq 1 ] || fail "usage: eng/mac/check-unix-locks.sh <Wine source folder> | --self-test"
case "$1" in
    --self-test) self_test ;;
    -*) fail "unknown option $1. Usage: eng/mac/check-unix-locks.sh <Wine source folder> | --self-test" ;;
    *) check_tree "$1" ;;
esac
