// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Threads in known places, for the programs that end them there (S8.1.4,
// docs/design/pseudo-processes.md section 11). When a thread is ended it may be anywhere, in the
// program's code or in Wine's Unix side, and in single-process mode it leaves each place in another
// way. This file takes a thread to a place that a case names and keeps it there, or lets it go
// there over and over, so that a kill at any moment finds it at the place or on its way.
// proc_states.c, proc_stragglers.c and unix_abort.c use it, and no other program links it, because
// it needs user32. process_identity.c makes the harness's call itself, with the layout below.
//
// Two kinds of place need help from Wine's Unix side: a callback into the program under a lock, and
// long work without a point where a thread may leave. The functions of Wine that do such things do
// them when they like. So Paneport's Wine fork has a call for the harness, a class of
// NtSetInformationProcess that takes a lock of its own, calls back and works for as long as it is
// told (dlls/ntdll/unix/unix_process.c there). A build for iOS does not have it, nor has Windows or
// the part of Wine that serves 32-bit programs, and there every call fails. The same call gives up
// in the ways of Wine's Unix side, for unix_abort.c.
//
// The functions print nothing and run on any thread, but for pp_places_open.

#ifndef PP_THREAD_PLACES_H
#define PP_THREAD_PLACES_H

#include <stdbool.h>

#include <windows.h>

// ---- the harness's call ----

// Its class, for a caller that has winternl.h. No version of Windows has it.
#define PP_HARNESS_CLASS ((PROCESSINFOCLASS)1003)

// What the call does, in this order: it takes the lock and holds it to the end, calls back into the
// program, and works, for which work_ms says how long. PP_HARNESS_SLEEP lets it work in sleeps of
// the host instead of a loop on the clock, and PP_HARNESS_MEASURE makes it return two counts more.
// After the work it can give up, still under the lock: PP_HARNESS_ABORT calls abort as Wine's Unix
// libraries do, PP_HARNESS_ASSERT fails an assertion, and PP_HARNESS_C_ABORT calls the abort of the
// C library, which ends the app.
#define PP_HARNESS_LOCK 1U
#define PP_HARNESS_CALLBACK 2U
#define PP_HARNESS_SLEEP 4U
#define PP_HARNESS_MEASURE 8U
#define PP_HARNESS_ABORT 16U
#define PP_HARNESS_ASSERT 32U
#define PP_HARNESS_C_ABORT 64U

// The values of state: the call has not begun to work, works, or has worked.
#define PP_HARNESS_NOT_YET 0
#define PP_HARNESS_WORKS 1
#define PP_HARNESS_WORKED 2

// The call's parameters and what it returns, with the layout that the fork knows. release and state
// also serve another process that sees the memory: the first ends the work, and the second tells
// how far the call is, also after the caller's process has ended.
struct pp_harness_call {
    ULONG flags;
    ULONG lock_ms;
    ULONG work_ms;
    volatile LONG release;
    volatile LONG state;
    // What the callback returned.
    ULONG status;
    // Counts of the session's one Unix process: how many callbacks under the lock were turned back
    // because their thread had ended, how many lines the log got about threads that had not left in
    // time, and how many processes have ended whose record is still there.
    ULONG turned_back;
    ULONG late_ends;
    ULONG processes;
    // How many threads of the caller's process nobody has joined, the caller among them. 0 outside
    // of single-process mode, where the counts mean nothing.
    ULONG threads;
    // The open descriptors and the memory of the Unix process, with PP_HARNESS_MEASURE.
    ULONG descriptors;
    ULONG memory_kib;
    // Set by pp_harness_make.
    ULONGLONG callback;
};

_Static_assert(sizeof(struct pp_harness_call) == 56U, "the layout is the one that the fork knows");

// Makes the call. With PP_HARNESS_CALLBACK it calls the function of pp_thread's place. Returns
// whether it worked; one that could not have the lock within lock_ms did not.
bool pp_harness_make(struct pp_harness_call *call);

// The same, but returns the call's NTSTATUS.
LONG pp_harness_status(struct pp_harness_call *call);

// Reads the counts, of the descriptors and the memory too when measure says so.
bool pp_harness_count(struct pp_harness_call *counts, bool measure);

// ---- the places ----

enum pp_place {
    // The program's own code, and code of Wine's DLLs in the program's process.
    PP_PLACE_GUEST,
    PP_PLACE_HEAP,
    PP_PLACE_EXCEPTION,
    // Waits: for an object, for time, for a critical section, for a message.
    PP_PLACE_WAIT,
    PP_PLACE_SLEEP,
    PP_PLACE_SECTION,
    PP_PLACE_MESSAGE,
    // System calls without a pause, on handles of a file, on windows, and to start threads that end
    // at once.
    PP_PLACE_HANDLES,
    PP_PLACE_WINDOWS,
    PP_PLACE_THREADS,
    // The program's code again, called back from Wine's Unix side: a window procedure and a hook.
    PP_PLACE_PROCEDURE,
    PP_PLACE_HOOK,
    // The same under the harness's lock, from a plain call and from one that a window procedure
    // made.
    PP_PLACE_LOCK,
    PP_PLACE_NESTED,
    // Wine's Unix side: a wait for the lock, and work.
    PP_PLACE_QUEUE,
    PP_PLACE_WORK,
    PP_PLACE_COUNT,
};

// How far a thread has come: about to go to its place, or in the program's code there. A place that
// is no code of the program lets no thread say the second.
#define PP_THREAD_ON_ITS_WAY 1
#define PP_THREAD_THERE 2

struct pp_thread;

// What a thread does in the program's code at its place: computes, waits for an object, or makes
// system calls without a pause, each until it is ended. A function of the program's own can take
// their part.
typedef void (*pp_stay_t)(struct pp_thread *thread);
void pp_stay_compute(struct pp_thread *thread);
void pp_stay_wait(struct pp_thread *thread);
void pp_stay_call(struct pp_thread *thread);

// A thread and its place. The caller sets the first members and keeps the rest zeroed, and leaves
// the structure alone for as long as the thread may run.
struct pp_thread {
    enum pp_place place;
    // What it does there, or NULL for a thread that goes there over and over, for a moment each
    // time.
    pp_stay_t stay;
    // For PP_PLACE_WORK, a call of the program's, with what it shall do, or NULL for a short one.
    struct pp_harness_call *call;
    // For PP_PLACE_WORK with a call: raised by the thread once the call has returned.
    volatile LONG *returned;

    HANDLE handle;
    volatile LONG progress;
    volatile ULONG counts;
    HWND window;
    struct pp_harness_call own_call;
};

// Makes what the threads of this process share, once, on a thread that then holds the critical
// section of PP_PLACE_SECTION for as long as it lives.
bool pp_places_open(void);

// Starts the thread, which goes to its place.
bool pp_thread_start(struct pp_thread *thread);

// Waits until the thread has come this far, within PP_CHILD_COUNT_BOUND_MS.
bool pp_thread_wait(const struct pp_thread *thread, LONG progress);

// Waits until the thread is at its place, within the same bound. In a wait or in Wine's Unix side a
// thread cannot say that it is there, so it gets PP_PLACE_SETTLE_MS after its word that it goes
// there.
bool pp_thread_arrive(const struct pp_thread *thread);

#define PP_PLACE_SETTLE_MS 100U

#endif
