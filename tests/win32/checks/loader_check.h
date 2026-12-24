// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The loader report of S7.3.1: what the headers of the running program say about where it wants
// to be mapped, and where the loader mapped it. loader_report.exe and loader_report_fixed.exe
// print it, each built for x86-64 and for i686, so that the loader of Windows, of Wine and of the
// runtime of M7.3 can be told apart by the lines that they give.
//
// On Windows 11 the lines are those that tests/win32/README.md lists: the programs are linked
// without address space layout randomization (eng/mac/build-win32-tests.sh), because with it
// Windows moves every image, and the report would differ from run to run. Under Wine they are the
// same when the loader gives the image its preferred base; the line about the base says where the
// image went when it did not.

#ifndef PP_LOADER_CHECK_H
#define PP_LOADER_CHECK_H

#include "test_output.h"

// How the program was linked. A relocatable image carries base relocations, so a loader that
// cannot give it the base that it prefers can still map it elsewhere. A fixed-base image has none,
// and a loader can only map it at its preferred base or refuse it.
enum pp_loader_kind {
    PP_LOADER_RELOCATABLE,
    PP_LOADER_FIXED_BASE,
};

// Reads the headers of the running program twice, from its file and from the image that the loader
// mapped, and prints
//
//     <area>: machine: <x86-64 or i686> (0x<machine type>)
//     <area>: image base: 0x<preferred base, from the file>
//     <area>: relocation directory: <present or none>
//     <area>: loaded at its preferred base: yes
//
// The last line says "no, at 0x<base>: " when the loader put the image elsewhere, and then what is
// at the preferred base: "the system has something there", which no loader can help, or
// "something of this process is there" or "nothing is there", which are faults of the loader.
//
// The headers come from the file because Windows writes the base that it chose into the headers of
// a moved image. An i686 program also prints "<area>: large address aware: yes", and checks that it
// can use memory above 2 GiB. The kind says what the linker was asked for, and the check fails when
// the headers say another. Every program also checks that the pointers in its data hold the
// addresses of their objects, which only holds when the loader applied the relocations, or put the
// image where it had no need of them. Returns whether every check passed.
bool pp_loader_report(struct pp_test_run *run, const char *area, enum pp_loader_kind kind);

#endif
