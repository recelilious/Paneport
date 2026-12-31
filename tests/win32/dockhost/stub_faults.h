// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The faults that the stub client makes, for the lines that a round writes of them
// (docs/design/dock-host.md section 7.5).

#ifndef PP_STUB_FAULTS_H
#define PP_STUB_FAULTS_H

// Writes to address 0, and comes back only when somebody steps over the write.
void pp_stub_write_nowhere(void);

// Calls the address 0.
void pp_stub_call_nothing(void);

// Jumps to the address 0, so that the top of the stack still holds the return address of whoever
// called this. It can stand in a table of functions.
void pp_stub_jump_nowhere(void);

// Uses up the thread's stack.
void pp_stub_overflow(void);

// Makes ten faults of every kind, the first of them nine times, and exceptions that are none,
// handles each one itself and comes back.
void pp_stub_fault_often(void);

#endif
