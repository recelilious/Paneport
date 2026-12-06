// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Takes the directories out of a line of text before the host keeps it where a developer reads
// it later: the message of an abort's crash record. C-0010 section 2 allows no
// personal data in a crash record, and C-0012 section 4 no local path in evidence; a path in
// the app's container holds identifiers. A pure function: it touches no state and calls
// nothing that a signal handler may not, though the host calls it from normal context only.

#ifndef PANEPORT_HOST_REDACT_H
#define PANEPORT_HOST_REDACT_H

#include <stddef.h>

// Copies the first length bytes of text to out without directories, and ends the copy with a
// NUL. The first word (a run of bytes other than white space) that holds a slash or a backslash
// starts a path; the text from there up to and including the last separator of the whole text is
// dropped, so a path with spaces in a directory name loses all of its directories and keeps its
// file name. A text without a separator is copied as it is. The copy is cut to out_size - 1
// bytes at a UTF-8 boundary. Returns the length of the copy. Any thread; out must hold out_size
// bytes, which must be at least 1, and does not overlap text.
//
// Two limits are documented, not bugs: the leaf of a directory path stays (the last component
// is kept whether it names a file or a directory), and the words before the first word that
// holds a separator stay, even when they are part of a path with spaces.
size_t pp_redact_paths(const char *text, size_t length, char *out, size_t out_size);

#endif // PANEPORT_HOST_REDACT_H
