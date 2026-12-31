#!/bin/bash
# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Takes the debug sections off copies of PE modules, on as many modules at once as the machine has
# cores. eng/mac/package-wine-frameworks.sh calls it for the modules that the app holds, and
# eng/mac/make-template-prefix.sh for those of the template prefix and for those that it compares
# them with: all of them must stay identical, so the options stand here alone.
#
#   eng/mac/strip-modules.sh <llvm-strip> < <list>
#
# The list names the files, each ended by a NUL. The output names each file that the tool could not
# strip, a line for each, sorted; such a file stays whole.
#
# The debug sections hold DWARF and are most of a module's size (1.6 GB for the 748 modules of a Wine
# build, which an app cannot carry). No section that holds code or data, and no table that the loader
# reads, is touched. An i386 module (machine 0x014c) loses its symbol table too, which nothing reads
# at run time: there clang names a variable of a function <function>@<bytes of arguments>.<variable>,
# which has the form of an e-mail address, and tools/ScanPackage.cs found hundreds of them.
#
# Bash 3.2 (C-0010 section 1).

set -euo pipefail

if [ $# -ne 1 ] || [ ! -x "$1" ]; then
    echo "usage: eng/mac/strip-modules.sh <llvm-strip> < <list>" >&2
    exit 2
fi

# The offset of the PE header stands at byte 60 of the file, and the machine type 4 bytes into it.
strip_some='tool=$1
shift
for file in "$@"; do
    header=$(od -An -t u4 -j 60 -N 4 "$file" | tr -d " ")
    option=--strip-debug
    if [ "$(od -An -t x1 -j "$((header + 4))" -N 2 "$file" 2> /dev/null | tr -d " ")" = 4c01 ]; then
        option=--strip-all
    fi
    "$tool" "$option" "$file" 2> /dev/null || printf "%s\n" "$file"
done'
xargs -0 -n 16 -P "$(getconf _NPROCESSORS_ONLN)" bash -c "$strip_some" strip-modules "$1" | LC_ALL=C sort
