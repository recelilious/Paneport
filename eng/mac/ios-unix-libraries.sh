#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Reads eng/mac/ios-unix-libraries.txt, the list of the Unix libraries that the iOS app carries,
# for the scripts that need it (docs/design/runtime-ios.md section 2).
#
#   eng/mac/ios-unix-libraries.sh names     the modules, one per line, in the list's order
#   eng/mac/ios-unix-libraries.sh targets   the make targets of the modules that the Wine fork
#                                           builds, one per line
#   eng/mac/ios-unix-libraries.sh check     fails unless the list is well formed and the
#                                           frameworks of eng/bundle-layout.json that start with
#                                           wine_ are exactly its modules, and so are the
#                                           names in the self-test of tools/CheckBundle.cs
#
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd)
list="$repo/eng/mac/ios-unix-libraries.txt"
layout="$repo/eng/bundle-layout.json"

fail() {
    printf 'ios-unix-libraries: %s\n' "$*" >&2
    exit 1
}

[ -f "$list" ] || fail "$list is missing."

# The rows of the list: the lines that hold more than a comment.
rows() {
    sed -e 's/#.*//' "$list" | awk 'NF'
}

case ${1:-} in
    names)
        rows | awk '{ print $1 }'
        ;;
    targets)
        rows | awk '$2 == "wine" { print $3 }'
        ;;
    check)
        [ -n "$(rows)" ] || fail "$list names no module."
        problems=0
        while read -r module builder target extra; do
            if [ -n "$extra" ] || [ -z "$target" ]; then
                echo "ios-unix-libraries: the row of $module has other than three columns." >&2
                problems=1
                continue
            fi
            case $module in
                *[!A-Za-z0-9_]*) echo "ios-unix-libraries: $module is no module name." >&2; problems=1 ;;
            esac
            case $builder in
                wine)
                    [ "${target##*/}" = "$module.so" ] || {
                        echo "ios-unix-libraries: the target of $module is $target, which does not end in $module.so." >&2
                        problems=1
                    }
                    ;;
                dxmt)
                    [ "$target" = - ] || {
                        echo "ios-unix-libraries: the target of $module must be a dash, not $target." >&2
                        problems=1
                    }
                    ;;
                *)
                    echo "ios-unix-libraries: the builder of $module is $builder, not wine or dxmt." >&2
                    problems=1
                    ;;
            esac
        done < <(rows)
        [ "$(rows | awk '{ print $1 }' | sort | uniq -d | wc -l | tr -d ' ')" -eq 0 ] \
            || { echo "ios-unix-libraries: a module is listed twice." >&2; problems=1; }
        [ -f "$layout" ] || fail "$layout is missing."
        listed=$(rows | awk '{ print $1 }' | sort)
        framed=$(sed -n 's/.*"name": *"wine_\(.*\)\.framework".*/\1/p' "$layout" | sort)
        if [ "$listed" != "$framed" ]; then
            echo "ios-unix-libraries: eng/bundle-layout.json names the frameworks wine_<module> for:" >&2
            printf '    %s\n' $framed >&2
            echo "ios-unix-libraries: eng/mac/ios-unix-libraries.txt lists:" >&2
            printf '    %s\n' $listed >&2
            problems=1
        fi
        # The self-test of tools/CheckBundle.cs makes the frameworks from a literal array of the
        # same names; the array is the foreach line before the wine_{module}.framework Put.
        checker="$repo/tools/CheckBundle.cs"
        [ -f "$checker" ] || fail "$checker is missing."
        tested=$(awk '
            /foreach \(var module in new\[\] \{/ {
                names = $0
                sub(/.*new\[\] \{/, "", names)
                sub(/\}.*/, "", names)
                gsub(/[ ",]+/, "\n", names)
                held = names
                next
            }
            /wine_\{module\}\.framework/ && held != "" { printf "%s\n", held; held = "" }
        ' "$checker" | awk 'NF' | sort)
        if [ "$listed" != "$tested" ]; then
            echo "ios-unix-libraries: the self-test of tools/CheckBundle.cs makes the frameworks for:" >&2
            printf '    %s\n' $tested >&2
            echo "ios-unix-libraries: eng/mac/ios-unix-libraries.txt lists:" >&2
            printf '    %s\n' $listed >&2
            problems=1
        fi
        [ "$problems" -eq 0 ] || fail "the list of the Unix libraries of the app is not consistent."
        echo "ios-unix-libraries: $(rows | wc -l | tr -d ' ') modules, as eng/bundle-layout.json has them."
        ;;
    *)
        echo "usage: eng/mac/ios-unix-libraries.sh names|targets|check" >&2
        exit 2
        ;;
esac
