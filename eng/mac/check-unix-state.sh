#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks the state that all Windows processes share in the iOS Unix libraries of the forks
# (docs/design/pseudo-processes.md section 3.3). In single-process mode they run in the app's one
# process, so they have the same variables of each library, and the same environment, current
# folder, signal handlers and so on. Both are on a list in the repository, and the script fails on
# what the lists do not have:
#
#   - a variable: every symbol of the sections __data, __bss and __common, external or not, must
#     be on eng/mac/unix-state-symbols.txt, with its class from appendix A of that document. The
#     symbols of wineserver.so are left out, because one server serves all processes anyway;
#   - a call: eng/mac/unix-state-calls.txt names the calls that act on the app's whole process,
#     and which library may import which of them. That goes for wineserver.so too;
#   - an abort of the C library: every library but wineserver.so must take abort, and what a failed
#     assertion calls, from ntdll.so (section 10.1 there).
#
#   eng/mac/check-unix-state.sh [--symbols <list>] [--calls <list>] <library>...
#   eng/mac/check-unix-state.sh --new-list [--symbols <list>] <library>...
#   eng/mac/check-unix-state.sh --self-test
#
# The libraries must be as the build leaves them, because packaging strips their symbols. What a
# list lacks is printed in the form of the list, and so are its rows that no library needs any
# more, which do not fail the check.
#
# The check also prints what the libraries import weakly, and fails on none of it. By the SDK, the
# oldest iOS of the build may lack these functions and classes. One that it lacks is null there, so
# the code must look before it uses it (docs/design/runtime-ios.md section 2).
#
# --new-list prints the list of the variables as these libraries need it: the rows that still hold,
# in their order and with their classes, and a row with a ? for the class of each new variable. A
# list with a ? fails the check, because the class is a decision that appendix A records first.
#
# --self-test passes only if the check fails on each planted variable and call and names it, and
# passes libraries without one. The tools are nm and, for the self-test, clang; PANEPORT_NM and
# PANEPORT_CLANG name others, such as LLVM's on another system. Bash 3.2 (C-0010 section 1).

set -euo pipefail

say() {
    printf 'check-unix-state: %s\n' "$*"
}

fail() {
    printf 'check-unix-state: %s\n' "$*" >&2
    exit 1
}

repo=$(cd "$(dirname "$0")/../.." && pwd)
nm=${PANEPORT_NM:-nm}
clang=${PANEPORT_CLANG:-clang}
usage="usage: eng/mac/check-unix-state.sh [--new-list] [--symbols <list>] [--calls <list>] <library>... \
| --self-test"

# Compares the libraries with the lists. The mode is check, which returns 1 on a finding, or
# new-list.
judge() {
    local mode=$1 symbols=$2 calls=$3 folder library name names=' ' output status=0
    local inputs=()
    shift 3
    [ -f "$symbols" ] || fail "$symbols does not exist."
    [ -f "$calls" ] || fail "$calls does not exist."
    for library in "$@"; do
        [ -f "$library" ] || fail "$library does not exist."
        name=${library##*/}
        case "$names" in
            *" $name "*) fail "$name is named twice." ;;
        esac
        names="$names$name "
    done
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-unix-state.XXXXXX")
    cat "$symbols" > "$folder/symbols"
    cat "$calls" > "$folder/calls"
    for library in "$@"; do
        name=${library##*/}
        if ! "$nm" -m "$library" > "$folder/$name.symbols" || ! "$nm" -u "$library" > "$folder/$name.imports"; then
            rm -r "$folder"
            fail "$nm cannot read $library."
        fi
        inputs+=("library=$name" part=symbols "$folder/$name.symbols" part=imports "$folder/$name.imports")
    done

    output=$(LC_ALL=C awk -v mode="$mode" -v names="$names" -v limit=400 \
        -v symbols_list="${symbols#"$repo"/}" -v calls_list="${calls#"$repo"/}" '
        # A fault in the line of the list that is read. The awk of macOS takes a comparison in a list
        # of printf only in parentheses.
        function fault(text) {
            printf "check-unix-state: %s:%d: %s\n", (part == "calls list") ? calls_list : symbols_list, FNR, text
            faults++
        }

        # What follows the first fields of a line.
        function rest_after(fields, text) {
            while (fields-- > 0) sub(/^[ \t]*[^ \t]+/, "", text)
            gsub(/^[ \t]+|[ \t]+$/, "", text)
            return text
        }

        # Rows in the form of the lists.
        function symbol_row(library, symbol, count, class, reason,    row) {
            row = sprintf("%-16s %-47s %3s  %-12s %s", library, symbol, count, class, reason)
            sub(/ +$/, "", row)
            return row
        }
        function call_row(name, library, reason) {
            return sprintf("%-25s %-16s %s", name, library, reason)
        }

        # The namespace of a C++ name. The guard of a static and a static itself belong to the
        # namespace of their function, whose name follows the Z.
        function namespace_of(name,    size) {
            name = substr(name, 3)
            while (name ~ /^(GV|GR|TV|TT|TI|TS|Z|L)/) name = substr(name, name ~ /^[ZL]/ ? 2 : 3)
            if (name ~ /^S[tabsiod]/) return "std"
            if (name !~ /^N/) return "(none)"
            sub(/^N[rVK]*[RO]?L?/, "", name)
            if (name ~ /^S[tabsiod]/) return "std"
            if (!match(name, /^[0-9]+/)) return "(none)"
            size = substr(name, 1, RLENGTH) + 0
            name = substr(name, RLENGTH + 1, size)
            return name ~ /^_GLOBAL__N_/ ? "(anonymous)" : name
        }

        # Counts a symbol for the variable that it stands for. The compiler changes the name of a
        # static in three ways, which the list leaves out. A name that its file has twice gets a
        # number, as in warn.344. A structure that is only used by its members is split into them,
        # numbered from 0, as in taken.0 and taken.1. A flag that only ever takes two values gets
        # the ending .b. A static that is itself called b has a name like that, function.b, so
        # the ending is only taken off where a function and a name stay, or a name of the list.
        function note(library, symbol,    name, shorter, stem, number, key) {
            sub(/^_/, "", symbol)
            name = symbol
            number = ""
            if (name ~ /^_Z/) {
                name = namespace_of(name) "::*"
            } else {
                for (;;) {
                    if (match(name, /\.[0-9]+$/)) {
                        if (number == "") {
                            number = substr(name, RSTART + 1)
                            stem = substr(name, 1, RSTART - 1)
                        }
                        name = substr(name, 1, RSTART - 1)
                    } else if (name ~ /\.b$/) {
                        shorter = substr(name, 1, length(name) - 2)
                        if (shorter !~ /\./ && !((library, shorter) in row_of)) break
                        name = shorter
                    } else {
                        break
                    }
                }
            }
            if (!((library, name) in variable_of)) {
                variables++
                variable_of[library, name] = variables
                variable_library[variables] = library
                variable_name[variables] = name
                variable_symbol[variables] = symbol
            }
            key = variable_of[library, name]
            if (number == "") times[key]++
            else numbered[key, stem, number]++
        }

        # Counts the symbols with a number. The members of a split structure, which are numbered
        # without a gap from 0, are one variable together, and any other number is one of its own.
        function count_numbered(    symbol, id, before, members) {
            for (symbol in numbered) {
                split(symbol, id, SUBSEP)
                members = id[3] + 0 == 0 ? 0 : numbered[symbol]
                for (before = id[3] - 1; before >= 0 && members > 0; before--) {
                    if (!((id[1], id[2], before) in numbered)) members = 0
                    else if (numbered[id[1], id[2], before] < members) members = numbered[id[1], id[2], before]
                }
                times[id[1]] += numbered[symbol] - members
            }
        }

        # The row for a variable: the one of its name, or the longest beginning with a * that fits.
        function row_for(library, name,    list, count, i, beginning, longest, row) {
            if ((library, name) in row_of) return row_of[library, name]
            count = split(families[library], list, " ")
            longest = 0
            row = 0
            for (i = 1; i <= count; i++) {
                beginning = row_symbol[list[i]]
                sub(/\*$/, "", beginning)
                if (index(name, beginning) != 1 || length(beginning) <= longest) continue
                longest = length(beginning)
                row = list[i]
            }
            return row
        }

        # A name that a library imports weakly, from a line of nm -m.
        function weak_import(library, text) {
            sub(/^.*\(undefined\) weak external _?/, "", text)
            sub(/ .*$/, "", text)
            return sprintf("%-16s %s", library, text)
        }

        # An abort that does not come from ntdll.so, from a line of nm -m.
        function foreign_abort(library, text,    name) {
            name = "__assert_rtn"
            if (text ~ / _abort \(/) name = "abort"
            sub(/^.* _(abort|__assert_rtn) \(/, "", text)
            sub(/\)$/, "", text)
            return call_row(name, library, text)
        }

        # Prints the rows of one kind below what is to say about them.
        function show(count, rows, text,    i) {
            if (count + 0 == 0) return
            printf "check-unix-state: %s\n", text
            for (i = 1; i <= count && i <= limit; i++) print rows[i]
            if (count > limit + 0) printf "check-unix-state: %d more are not shown\n", count - limit
        }

        # A row for a variable that the list lacks. A namespace is shown with one of its symbols.
        function new_row(key,    name) {
            name = variable_name[key]
            if (name !~ /::\*$/) return symbol_row(variable_library[key], name, times[key], "?", "")
            return symbol_row(variable_library[key], name, "*", "?", "such as " variable_symbol[key])
        }

        # Prints the new variables of a library that belong before a name of the list, or all.
        function print_new(library, before,    i, key) {
            for (i = 1; i <= missing; i++) {
                key = missing_key[i]
                if (shown[key] || variable_library[key] != library) continue
                if (before != "" && (variable_name[key] "") > (before "")) continue
                print new_row(key)
                shown[key] = 1
            }
        }

        function print_new_list(    i, row, library, comments) {
            library = ""
            comments = ""
            for (i = 1; i <= lines; i++) {
                if (!(i in line_row)) {
                    comments = comments line[i] "\n"
                    continue
                }
                row = line_row[i]
                if (library != "" && library != row_library[row]) print_new(library, "")
                library = row_library[row]
                printf "%s", comments
                comments = ""
                print_new(library, row_symbol[row])
                if (!(library in given) || (row_count[row] == "*" ? has[row] : has[row] == row_count[row])) {
                    print line[i]
                } else if (row_count[row] != "*" && has[row] > row_count[row] + 0) {
                    print symbol_row(library, row_symbol[row], has[row], "?",
                        row_reason[row] " (" row_count[row] " of them " row_class[row] ")")
                } else if (has[row]) {
                    print symbol_row(library, row_symbol[row], has[row], row_class[row], row_reason[row])
                }
            }
            if (library != "") print_new(library, "")
            printf "%s", comments
            for (i = 1; i <= libraries; i++) print_new(library_name[i], "")
        }

        BEGIN {
            libraries = split(names, library_name, " ")
            for (i = 1; i <= libraries; i++) given[library_name[i]] = 1
            classes["shared"] = classes["needs-change"] = classes["per-process"] = 0
        }

        { sub(/\r$/, "") }

        part == "symbols list" {
            line[++lines] = $0
            if ($0 ~ /^[ \t]*(#|$)/) next
            rows++
            line_row[lines] = rows
            row_library[rows] = $1
            row_symbol[rows] = $2
            row_count[rows] = $3
            row_class[rows] = $4
            row_reason[rows] = rest_after(4, $0)
            if (NF < 4 || (NF < 5 && $4 != "?")) {
                fault("a row has a library, a symbol, a count, a class and a reason")
            } else if ($1 == "wineserver.so") {
                fault("the variables of wineserver.so are not checked")
            } else if ($2 ~ /\*$/ && $3 != "*") {
                fault("the count of " $2 " must be *, as that of every name that ends in *")
            } else if ($2 !~ /\*$/ && $3 !~ /^[1-9][0-9]*$/) {
                fault("the count of " $2 " must be a number above 0")
            } else if ($4 !~ /^(shared|needs-change|per-process|\?)$/) {
                fault("the class of " $2 " must be shared, needs-change or per-process")
            } else if (($1, $2) in row_of) {
                fault($1 " " $2 " has a row already")
            }
            row_of[$1, $2] = rows
            if ($2 ~ /\*$/) families[$1] = families[$1] " " rows
            next
        }

        part == "calls list" {
            if ($0 ~ /^[ \t]*(#|$)/) next
            call_rows++
            call_name[call_rows] = $1
            call_library[call_rows] = $2
            call_reason[call_rows] = rest_after(2, $0)
            if (NF < 3 || $3 == "?") {
                fault("a row has a call, a library or -, and a reason")
            } else if (($2, $1) in call_of) {
                fault($1 " " $2 " has a row already")
            } else if (($1 in watched) && (watched[$1] == "-" || $2 == "-")) {
                fault($1 " has a row for no library, -, and one for a library")
            }
            call_of[$2, $1] = call_rows
            watched[$1] = $2
            next
        }

        part == "symbols" {
            if ($0 ~ / non-external /) locals[library]++
            if (library != "wineserver.so" && $0 ~ /\(__DATA[A-Z_]*,__(data|bss|common)\) /) note(library, $NF)
            if ($0 ~ /\(undefined\) weak external /) weak_row[++weak] = weak_import(library, $0)
            # An object file does not say where a symbol comes from.
            if (library != "wineserver.so" && $0 ~ /\(undefined\) (weak )?external _(abort|__assert_rtn) \(/ &&
                $0 !~ /\(from [^()]*ntdll[^()]*\)$/) foreign[++foreigners] = foreign_abort(library, $0)
            next
        }

        part == "imports" && NF > 0 {
            name = $NF
            sub(/^_/, "", name)
            sub(/\$.*$/, "", name)
            if (!(name in watched)) next
            if ((library, name) in call_of) call_used[call_of[library, name]] = 1
            else if (!((library, name) in refused)) refusal[++refusals] = call_row(name, library, "?")
            refused[library, name] = 1
        }

        END {
            if (faults) exit 1

            count_numbered()
            for (key = 1; key <= variables; key++) {
                row = row_for(variable_library[key], variable_name[key])
                if (row) has[row] += times[key]
                else missing_key[++missing] = key
            }
            if (mode == "new-list") {
                print_new_list()
                exit 0
            }

            for (i = 1; i <= missing; i++) missing_row[i] = new_row(missing_key[i])
            for (row = 1; row <= rows; row++) {
                if (!(row_library[row] in given)) {
                    if (!absent[row_library[row]]++) absent_libraries = absent_libraries " " row_library[row]
                    continue
                }
                classes[row_class[row]]++
                text = symbol_row(row_library[row], row_symbol[row], row_count[row], row_class[row], row_reason[row])
                if (row_class[row] == "?") undecided_row[++undecided] = text
                if (!has[row]) {
                    unused_row[++unused] = text
                } else if (row_count[row] != "*" && has[row] > row_count[row] + 0) {
                    more_row[++more] = symbol_row(row_library[row], row_symbol[row], has[row], "?", row_reason[row])
                } else if (row_count[row] != "*" && has[row] < row_count[row] + 0) {
                    fewer_row[++fewer] = symbol_row(row_library[row], row_symbol[row], has[row], row_class[row],
                        row_reason[row])
                }
            }
            for (row = 1; row <= call_rows; row++) {
                if (!(call_library[row] in given)) continue
                if (call_used[row]) allowed++
                else unused_call[++unused_calls] = call_row(call_name[row], call_library[row], call_reason[row])
            }

            for (i = 1; i <= libraries; i++) {
                if (locals[library_name[i]]) continue
                printf "check-unix-state: %s has no local symbol, so it was stripped and shows no static variable\n",
                    library_name[i]
                stripped++
            }
            show(missing, missing_row, "variables that " symbols_list " lacks: " missing ". Give each a row in " \
                "appendix A of docs/design/pseudo-processes.md, then one here with that class for the ?:")
            show(more, more_row, "names with more variables than their row counts: " more ". Give each new one a row " \
                "in appendix A, then correct the row here, which needs this count:")
            show(undecided, undecided_row, "rows without a class: " undecided ". Appendix A decides it:")
            show(refusals, refusal, "calls that " calls_list " does not allow: " refusals ". Each acts on the " \
                "app\047s process, which all Windows processes share (section 6 of the design). Take the call " \
                "out of the library, or add its row with the reason for the ?:")
            show(foreigners, foreign, "aborts that do not come from ntdll.so: " foreigners ". That of the C library " \
                "takes the signals of all other threads of the app (section 10.1 of the design). Give the " \
                "library ntdll.so before the C library when it is linked:")
            show(unused, unused_row, "rows of " symbols_list " that no library needs any more: " unused)
            show(fewer, fewer_row, "rows of " symbols_list " that count more variables than there are: " fewer \
                ". They need this count:")
            show(unused_calls, unused_call, "rows of " calls_list " that no library needs any more: " unused_calls)
            show(weak, weak_row, "weak imports: " weak ". The oldest iOS of the build may lack them, so the code " \
                "must look for each before it uses it:")
            if (absent_libraries != "") printf "check-unix-state: not given, so not checked:%s\n", absent_libraries

            if (missing || more || undecided || refusals || foreigners || stripped) exit 1
            printf "check-unix-state: %d libraries checked. The lists hold all of their variables, in %d rows " \
                "(%d shared, %d needs-change, %d per-process), and all of their calls, in %d rows\n", libraries,
                classes["shared"] + classes["needs-change"] + classes["per-process"], classes["shared"],
                classes["needs-change"], classes["per-process"], allowed
        }' part='symbols list' "$folder/symbols" part='calls list' "$folder/calls" "${inputs[@]}") || status=$?
    rm -r "$folder"
    [ "$status" -le 1 ] || fail "awk failed with $status."
    if [ "$status" -ne 0 ]; then
        printf '%s\n' "$output" >&2
        return 1
    fi
    printf '%s\n' "$output"
}

# Rows as the check prints them, for the self-test.
symbol_row() {
    printf '%-16s %-47s %3s  %-12s %s\n' "$1" "$2" "$3" "${4:-?}" "${5:-}" | sed 's/ *$//'
}
call_row() {
    printf '%-25s %-16s %s\n' "$1" "$2" "${3:-?}"
}

# The first part of the self-test compiles small libraries, so that the check reads what the
# compiler and nm make of a variable and of a call. Object files stand for the libraries: nm prints
# both alike, but for the compiler's own labels, ltmp0 and so on, which the linker drops, and for
# a variable without a value, which Apple's compiler leaves to the linker to place unless it gets
# -fno-common. The source includes nothing, so that no SDK is needed.
compile() {
    "$clang" -target arm64-apple-ios26.0 -Wno-incompatible-sysroot -O2 -fno-common -mno-global-merge -x c -c -o "$1" - \
        || fail "self-test: $1 does not compile."
}

# The check must print each of the texts as a line of its own.
expect_lines() {
    local name=$1 output=$2 wanted
    shift 2
    for wanted in "$@"; do
        if ! grep -qxF -- "$wanted" <<< "$output"; then
            printf '%s\n' "$output" >&2
            fail "self-test: the check did not print for $name: $wanted"
        fi
    done
}

# The check must pass the libraries of a folder and print the texts.
expect_pass() {
    local folder=$1 output
    shift
    if ! output=$(judge check "$symbols" "$calls" "$folder"/*.so 2>&1); then
        printf '%s\n' "$output" >&2
        fail "self-test: the check failed on ${folder##*/}, where nothing is planted."
    fi
    expect_lines "${folder##*/}" "$output" "$@"
}

# The check must fail on the libraries of a folder and print the texts.
expect_failure() {
    local folder=$1 output status=0
    shift
    output=$(judge check "$symbols" "$calls" "$folder"/*.so 2>&1) || status=$?
    if [ "$status" -eq 0 ]; then
        printf '%s\n' "$output" >&2
        fail "self-test: the check passed what is planted in ${folder##*/}: $1"
    fi
    expect_lines "${folder##*/}" "$output" "$@"
    planted=$((planted + $#))
}

# The second part has an nm of its own, which prints the files that this function writes, so that
# names can be planted that only another compiler or a large library brings. A symbol is given as
# its section and its name, an import as u and its name, one from ntdll.so as n and its name, and a
# weak import as w and its name.
describe() {
    local library=$1 symbol
    shift
    : > "$library"
    {
        printf '0000000000001000 (__TEXT,__text) non-external _local_function\n'
        for symbol in "$@"; do
            case "$symbol" in
                u:*) printf '                 (undefined) external %s (from libSystem)\n' "${symbol#u:}" ;;
                n:*) printf '                 (undefined) external %s (from @rpath/ntdll.so)\n' "${symbol#n:}" ;;
                w:*) printf '                 (undefined) weak external %s (from libSystem)\n' "${symbol#w:}" ;;
                *,*:*) printf '0000000000008000 (%s) %s\n' "${symbol%%:*}" "${symbol#*:}" ;;
                *) printf '0000000000008000 (__DATA,__%s) non-external %s\n' "${symbol%%:*}" "${symbol#*:}" ;;
            esac
        done
    } > "$library-m"
    for symbol in "$@"; do
        case "$symbol" in
            u:* | n:* | w:*) printf '%s\n' "${symbol#?:}" ;;
        esac
    done > "$library-u"
}

# Copies the described libraries, in which nothing is planted, and adds symbols to one of them.
plant() {
    local copy="$folder/$1" library=$2
    shift 2
    cp -R "$folder/described" "$copy"
    describe "$copy/planted" "$@"
    sed 1d "$copy/planted-m" >> "$copy/$library-m"
    cat "$copy/planted-u" >> "$copy/$library-u"
}

# Runs one of the two functions above on the described libraries with a list that sed changed.
with_symbols() {
    local expectation=$1 change=$2 symbols="$folder/changed-symbols.txt"
    shift 2
    sed "$change" "$folder/symbols.txt" > "$symbols"
    "$expectation" "$folder/described" "$@"
}
with_calls() {
    local expectation=$1 change=$2 calls="$folder/changed-calls.txt"
    shift 2
    sed "$change" "$folder/calls.txt" > "$calls"
    "$expectation" "$folder/described" "$@"
}

self_test() {
    local folder symbols calls output symbols_fault calls_fault planted=0
    folder=$(mktemp -d "${TMPDIR:-/tmp}/paneport-unix-state-test.XXXXXX")
    symbols="$folder/symbols.txt"
    calls="$folder/calls.txt"

    cat > "$symbols" << 'EOF'
# The labels of an object file, which no linked library has.
ntdll.so ltmp* * shared a label
win32u.so ltmp* * shared a label
ntdll.so external 1 shared a variable with a value
ntdll.so external_zero 1 shared a variable without one
ntdll.so file_static 1 needs-change a static of the file
ntdll.so counter.times 1 shared a static of a function
EOF
    cat > "$calls" << 'EOF'
chdir ntdll.so the function change_folder
umask wineserver.so the function read_mask
setenv - no library may
EOF
    mkdir "$folder/clean"
    compile "$folder/clean/ntdll.so" << 'EOF'
int external = 1;
int external_zero;
static int file_static;
const int constant = 2;
const char *text( void ) { return "a string"; }
int chdir( const char * );
int puts( const char * );
int counter( void ) { static int times = 3; return ++times + ++file_static; }
int change_folder( void ) { puts( text() ); return chdir( "/" ); }
EOF
    compile "$folder/clean/wineserver.so" << 'EOF'
int state_of_the_server;
unsigned short umask( unsigned short );
int read_mask( void ) { static int calls; return umask( 0 ) + ++calls + ++state_of_the_server; }
EOF
    compile "$folder/clean/win32u.so" <<< 'int function( void ) { return 1; }'
    expect_pass "$folder/clean" "check-unix-state: 3 libraries checked. The lists hold all of their variables, \
in 6 rows (5 shared, 1 needs-change, 0 per-process), and all of their calls, in 2 rows"

    # A variable of each kind, and a second static with a name of the list.
    cp -R "$folder/clean" "$folder/variables"
    compile "$folder/variables/win32u.so" << 'EOF'
int planted_external = 1;
int planted_zero;
static int planted_static;
int function( void ) { static int planted; return ++planted + ++planted_static + planted_external + planted_zero; }
EOF
    expect_failure "$folder/variables" "$(symbol_row win32u.so planted_external 1)" \
        "$(symbol_row win32u.so planted_zero 1)" "$(symbol_row win32u.so planted_static 1)" \
        "$(symbol_row win32u.so function.planted 1)"
    cp -R "$folder/clean" "$folder/second"
    compile "$folder/second/ntdll.so" << 'EOF'
int external = 1;
int external_zero;
static int file_static;
int chdir( const char * );
int counter( int again )
{
    if (again) { static int times = 5; chdir( "/" ); return ++times; }
    else { static int times = 3; return ++times + ++file_static; }
}
EOF
    expect_failure "$folder/second" "$(symbol_row ntdll.so counter.times 2 '?' 'a static of a function')"

    # A call that only another library may make, and in the server one that no library may.
    cp -R "$folder/clean" "$folder/call"
    compile "$folder/call/win32u.so" <<< 'int chdir( const char * ); int planted( void ) { return chdir( "/" ); }'
    expect_failure "$folder/call" "$(call_row chdir win32u.so)"
    cp -R "$folder/clean" "$folder/call-of-the-server"
    compile "$folder/call-of-the-server/wineserver.so" << 'EOF'
int setenv( const char *, const char *, int );
unsigned short umask( unsigned short );
int planted( void ) { return setenv( "planted", "1", 1 ) + umask( 0 ); }
EOF
    expect_failure "$folder/call-of-the-server" "$(call_row setenv wineserver.so)"

    nm="$folder/nm"
    # shellcheck disable=SC2016 # The variables are the script's own.
    printf '#!/bin/bash\ncat "$2$1"\n' > "$nm"
    chmod +x "$nm"
    cat > "$symbols" << 'EOF'
# A comment, and the first library.
ntdll.so __wine_dbch_* * shared a family
ntdll.so flag 1 shared a flag of the file
ntdll.so function.b 1 shared a static that is called b
ntdll.so function.flag 1 shared a flag of a function
ntdll.so function.warn 3 shared one variable and two with a number
ntdll.so split 1 shared a structure

# The second library.
winemetal.so (anonymous)::* * shared the unnamed namespace
winemetal.so (none)::* * shared no namespace
winemetal.so _MergedGlobals 1 shared joined statics
winemetal.so _OBJC_PROTOCOL_$_* * shared a family
winemetal.so draw:with:.once 1 shared a static of a method
winemetal.so llvm::* * shared a namespace
winemetal.so split 2 shared a structure and a variable
winemetal.so std::* * shared a namespace
EOF
    cat > "$calls" << 'EOF'
chdir ntdll.so a reason
exit ntdll.so a reason
exit wineserver.so a reason
system - no library may
EOF
    mkdir "$folder/described"
    describe "$folder/described/ntdll.so" data:___wine_dbch_a data:___wine_dbch_b bss:_flag.b bss:_function.b \
        bss:_function.flag.b bss:_function.warn bss:_function.warn.344 bss:_function.warn.347 bss:_split.0 \
        bss:_split.1 bss:_split.2 const:_constant thread_bss:_of_a_thread '__TEXT,__cstring:non-external _text' \
        u:_chdir u:_exit u:_puts w:_newer
    describe "$folder/described/winemetal.so" data:__MergedGlobals 'data:__OBJC_PROTOCOL_$_CAMetalDrawable' \
        bss:_draw:with:.once bss:_split common:_split.0 common:_split.1 objc_data:_a_class \
        bss:__ZN4llvm3optE bss:__ZGVZN4llvm3runEvE4once bss:__ZZNK4llvm3Set3getEvE4once.12 data:__ZL6option \
        data:__ZN12_GLOBAL__N_16optionE bss:__ZNSt3__14coutE data:__ZTVN4llvm3SetE n:_abort n:___assert_rtn
    describe "$folder/described/wineserver.so" data:_state u:_exit u:_abort
    expect_pass "$folder/described" "check-unix-state: 3 libraries checked. The lists hold all of their variables, \
in 14 rows (14 shared, 0 needs-change, 0 per-process), and all of their calls, in 3 rows" \
        "$(printf '%-16s %s' ntdll.so newer)"

    # Names that the compiler changed, which must be counted and named as the source has them.
    plant numbered ntdll.so bss:_function.warn.350
    expect_failure "$folder/numbered" \
        "$(symbol_row ntdll.so function.warn 4 '?' 'one variable and two with a number')"
    plant split-again ntdll.so bss:_split.0 bss:_split.1
    expect_failure "$folder/split-again" "$(symbol_row ntdll.so split 2 '?' 'a structure')"
    plant split-and-numbered ntdll.so bss:_split.7.0 bss:_split.7.1
    expect_failure "$folder/split-and-numbered" "$(symbol_row ntdll.so split 2 '?' 'a structure')"
    plant new-splits ntdll.so bss:_planted.0 bss:_planted.1 bss:_planted.2 bss:_function.planted.0
    expect_failure "$folder/new-splits" "$(symbol_row ntdll.so planted 1)" \
        "$(symbol_row ntdll.so function.planted 1)"
    plant new-flags ntdll.so bss:_function.planted.b bss:_planted.b bss:_function.other.3.b
    expect_failure "$folder/new-flags" "$(symbol_row ntdll.so function.planted 1)" \
        "$(symbol_row ntdll.so planted.b 1)" "$(symbol_row ntdll.so function.other 1)"
    plant merged winemetal.so data:__MergedGlobals.4
    expect_failure "$folder/merged" "$(symbol_row winemetal.so _MergedGlobals 2 '?' 'joined statics')"

    # C++ names of a namespace without a row, and in a library without a row for any.
    plant namespace winemetal.so bss:__ZZNK5other3getEvE4once
    expect_failure "$folder/namespace" \
        "$(symbol_row winemetal.so 'other::*' '*' '?' 'such as _ZZNK5other3getEvE4once')"
    plant other-library ntdll.so bss:__ZN4llvm3optE bss:__ZL3opt
    expect_failure "$folder/other-library" "$(symbol_row ntdll.so 'llvm::*' '*' '?' 'such as _ZN4llvm3optE')" \
        "$(symbol_row ntdll.so '(none)::*' '*' '?' 'such as _ZL3opt')"

    # The ways in which nm prints a symbol of the three sections, and a name without underscore.
    plant forms winemetal.so '__DATA,__data:external _planted_1' '__DATA,__bss:weak external _planted_2' \
        '__DATA,__common:non-external (was a private external) _planted_3' \
        '__DATA,__data:non-external [no dead strip] _planted_4' '__DATA_DIRTY,__data:external _planted_5' \
        data:planted_6
    expect_failure "$folder/forms" "$(symbol_row winemetal.so planted_1 1)" "$(symbol_row winemetal.so planted_2 1)" \
        "$(symbol_row winemetal.so planted_3 1)" "$(symbol_row winemetal.so planted_4 1)" \
        "$(symbol_row winemetal.so planted_5 1)" "$(symbol_row winemetal.so planted_6 1)"

    # A call with an ending of the system's, one that no library may make, and one in the server.
    plant variant winemetal.so 'u:_chdir$NOCANCEL'
    expect_failure "$folder/variant" "$(call_row chdir winemetal.so)"
    plant forbidden ntdll.so u:_system
    expect_failure "$folder/forbidden" "$(call_row system ntdll.so)"
    plant server wineserver.so u:_chdir
    expect_failure "$folder/server" "$(call_row chdir wineserver.so)"

    # The abort of the C library, and what a failed assertion calls there.
    plant abort winemetal.so u:_abort
    expect_failure "$folder/abort" "$(call_row abort winemetal.so 'from libSystem')"
    plant assertion ntdll.so u:___assert_rtn
    expect_failure "$folder/assertion" "$(call_row __assert_rtn ntdll.so 'from libSystem')"

    # A library that was stripped, and one that nm cannot read.
    cp -R "$folder/described" "$folder/stripped"
    sed '/ non-external /d' "$folder/described/ntdll.so-m" > "$folder/stripped/ntdll.so-m"
    expect_failure "$folder/stripped" \
        "check-unix-state: ntdll.so has no local symbol, so it was stripped and shows no static variable"
    cp -R "$folder/described" "$folder/unreadable"
    rm "$folder/unreadable/winemetal.so-m"
    expect_failure "$folder/unreadable" "check-unix-state: $nm cannot read $folder/unreadable/winemetal.so."

    # Lists that have more than the libraries need pass, and what is too much is printed. Of two
    # rows that end in *, a variable belongs to the longer one.
    with_symbols expect_pass '$ a\
ntdll.so gone 1 shared A.1 loader.c\
ntdll.so gone_* * shared A.1 loader.c' \
        "$(symbol_row ntdll.so gone 1 shared 'A.1 loader.c')" "$(symbol_row ntdll.so 'gone_*' '*' shared 'A.1 loader.c')"
    with_symbols expect_pass '$ a\
ntdll.so __wine_* * shared A.1 loader.c' "$(symbol_row ntdll.so '__wine_*' '*' shared 'A.1 loader.c')"
    with_symbols expect_pass 's/function.warn 3/function.warn 5/' \
        "$(symbol_row ntdll.so function.warn 3 shared 'one variable and two with a number')"
    with_symbols expect_pass '$ a\
wineios.so elsewhere 1 shared A.4 cursor.c' "check-unix-state: not given, so not checked: wineios.so"
    with_calls expect_pass '$ a\
chdir winemetal.so a reason' "$(call_row chdir winemetal.so 'a reason')"

    # Lists with a fault fail whatever the libraries hold.
    symbols_fault="check-unix-state: $folder/changed-symbols.txt:3:"
    calls_fault="check-unix-state: $folder/changed-calls.txt:2:"
    with_symbols expect_failure '3 s/shared/?/' "$(symbol_row ntdll.so flag 1 '?' 'a flag of the file')"
    with_symbols expect_failure '3 s/shared.*//' \
        "$symbols_fault a row has a library, a symbol, a count, a class and a reason"
    with_symbols expect_failure '3 s/shared.*/shared/' \
        "$symbols_fault a row has a library, a symbol, a count, a class and a reason"
    with_symbols expect_failure '3 s/shared/session/' \
        "$symbols_fault the class of flag must be shared, needs-change or per-process"
    with_symbols expect_failure '3 s/ 1 / 0 /' "$symbols_fault the count of flag must be a number above 0"
    with_symbols expect_failure '3 s/ 1 / * /' "$symbols_fault the count of flag must be a number above 0"
    with_symbols expect_failure '3 s/flag/fl*/' \
        "$symbols_fault the count of fl* must be *, as that of every name that ends in *"
    with_symbols expect_failure '3 s/ntdll.so/wineserver.so/' \
        "$symbols_fault the variables of wineserver.so are not checked"
    with_symbols expect_failure '3 s/.*/ntdll.so __wine_dbch_* * shared a family/' \
        "$symbols_fault ntdll.so __wine_dbch_* has a row already"
    with_calls expect_failure '2 s/a reason/?/' "$calls_fault a row has a call, a library or -, and a reason"
    with_calls expect_failure '2 s/.*/chdir ntdll.so again/' "$calls_fault chdir ntdll.so has a row already"
    with_calls expect_failure '2 s/.*/chdir - no library may/' \
        "$calls_fault chdir has a row for no library, -, and one for a library"

    # A new list for the first library: rows that stay, new ones in their places, one with another
    # count and two that go. The rows of the library that is not given stay as they are.
    plant new-list ntdll.so bss:_again bss:_function.new bss:_function.warn.350 bss:_zero
    sed '/_function\.b$/d; /_split/d' "$folder/new-list/ntdll.so-m" > "$folder/new-list/changed"
    mv "$folder/new-list/changed" "$folder/new-list/ntdll.so-m"
    output=$(judge new-list "$symbols" "$calls" "$folder/new-list/ntdll.so") || fail "self-test: --new-list failed."
    {
        sed -n '1,2p' "$symbols"
        symbol_row ntdll.so again 1
        sed -n '3p; 5p' "$symbols"
        symbol_row ntdll.so function.new 1
        symbol_row ntdll.so function.warn 4 '?' 'one variable and two with a number (3 of them shared)'
        symbol_row ntdll.so zero 1
        sed -n '8,$p' "$symbols"
    } > "$folder/expected"
    diff "$folder/expected" - <<< "$output" >&2 \
        || fail "self-test: --new-list did not print the list that these libraries need."

    rm -r "$folder"
    say "self-test: the check failed on each of $planted planted faults and named it, and passed the libraries" \
        "without one"
}

mode=check
symbols="$repo/eng/mac/unix-state-symbols.txt"
calls="$repo/eng/mac/unix-state-calls.txt"
while [ $# -gt 0 ]; do
    case "$1" in
        --self-test)
            [ $# -eq 1 ] || fail "$usage"
            self_test
            exit 0
            ;;
        --new-list)
            mode=new-list
            shift
            ;;
        --symbols | --calls)
            [ $# -ge 2 ] || fail "$1 needs a file. $usage"
            if [ "$1" = --symbols ]; then symbols=$2; else calls=$2; fi
            shift 2
            ;;
        -*) fail "unknown option $1. $usage" ;;
        *) break ;;
    esac
done
[ $# -gt 0 ] || fail "$usage"
judge "$mode" "$symbols" "$calls" "$@"
