// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Everything of the signal dispatcher that runs in a signal handler (docs/design/signals.md
// sections 3 to 6): the dispatcher's handler, the routing reads, the calls of the guest and
// probe handlers, the chain to the saved actions, the end of the app with a crash record, and
// the last-resort handler that the host installs when it is loaded. It calls only functions
// that POSIX lists as async-signal-safe, the host's own crash record writer
// (pp_crash_record_write and pp_crash_record_writer_idle), the thread role and stack bounds of
// thread_role.c, and the handlers it chains to. A CTest test lists the undefined symbols of
// this file's object and thread_role.c's with nm and fails on any other call
// (tests/native/check_signal_safe_calls.cmake).

#include <errno.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include <sys/select.h>
#include <time.h>

#include "crash_record.h"
#include "signal_context.h"
#include "signal_state.h"
#include "signals.h"
#include "thread_role.h"

// How far below the lowest address of a thread's stack a fault still counts as a stack overflow:
// the guard pages, and the frame of a function that skipped them.
#define PP_SIGNAL_STACK_OVERFLOW_REACH (UINT64_C(1024) * 1024U)

// How long a fault that found the crash record writer busy waits for it at most, and how long
// it sleeps between two looks.
#define PP_SIGNAL_WRITER_WAIT_SECONDS INT64_C(2)
#define PP_SIGNAL_WRITER_LOOK_MICROSECONDS 1000
#define PP_SIGNAL_NANOSECONDS_PER_SECOND INT64_C(1000000000)

// How old the text of a fatal log line may be to name an abort, in seconds. The Wine fork logs
// and aborts on one thread at once; an older line must not name an unrelated abort.
#define PP_SIGNAL_FATAL_TEXT_SECONDS INT64_C(10)

// The messages of the crash records that the dispatcher writes, at most 63 bytes each.
#define PP_MESSAGE_RUNTIME_DEFAULT "A fault outside the guest path that nothing handled."
#define PP_MESSAGE_LAST_RESORT "A fault that the runtime did not handle."
#define PP_MESSAGE_RUNTIME_CRASH "A fault that ended in the runtime's crash path."
#define PP_MESSAGE_ABORT "An abort: abort() was called, or SIGABRT was sent."
#define PP_MESSAGE_GUEST_DECLINED "The guest fault handler declined a fault."
#define PP_MESSAGE_PROBE_DECLINED "The JIT probe handler declined a fault."
#define PP_MESSAGE_GUEST_FAULTED "A fault inside the guest fault handler."
#define PP_MESSAGE_PROBE_FAULTED "A fault inside the JIT probe handler."
#define PP_MESSAGE_STACK_OVERFLOW "A stack overflow outside the guest path."

pp_signal_state_t pp_signal_state;

// Whether the kernel raised the signal for the faulting instruction. Such a signal carries one
// of the small positive codes of its signal, such as SEGV_MAPERR; a signal that a thread sent
// carries SI_USER or one of its kin, which Darwin numbers from 0x10001, or 0. Darwin on arm64
// gives every SIGSEGV, SIGBUS and SIGILL a fault code, though, a sent one too, with the address
// of the thread's last fault for SIGSEGV and SIGBUS and the program counter for SIGILL, so a
// sent one counts as a fault there and is routed by that address. Nothing in Paneport sends
// these three signals (signals.md section 3).
static bool from_instruction(const siginfo_t *info) {
    if (info == NULL || info->si_code <= 0) {
        return false;
    }
    return info->si_code < 0x10000;
}

static uint64_t fault_address(const siginfo_t *info) {
    return info != NULL ? (uint64_t)(uintptr_t)info->si_addr : 0U;
}

// The calling thread's slot, or NULL for a thread without a mark. Only the thread itself
// writes its slot, so a thread that never marked itself finds none, whatever other threads do
// meanwhile.
static pp_signal_thread_slot_t *own_slot(void) {
    const uintptr_t self = (uintptr_t)pthread_self();
    const uint32_t used = atomic_load_explicit(&pp_signal_state.threads_used, memory_order_acquire);
    for (uint32_t index = 0U; index < used && index < PP_SIGNAL_MARKED_THREADS; index++) {
        pp_signal_thread_slot_t *slot = &pp_signal_state.threads[index];
        if (atomic_load_explicit(&slot->thread, memory_order_acquire) == self) {
            return slot;
        }
    }
    return NULL;
}

static uint32_t mark_of(const pp_signal_thread_slot_t *slot) {
    if (slot == NULL) {
        return PP_THREAD_MARK_NONE;
    }
    return atomic_load_explicit(&slot->mark, memory_order_relaxed);
}

// Reads a slot as a whole. A slot that a writer is changing, or changed while it was read, is
// read again a few times and then taken as empty: a range is registered before anything can
// fault in it, and removed after.
static bool slot_contains(const pp_signal_range_slot_t *slot, uint64_t address) {
    for (int attempt = 0; attempt < PP_SIGNAL_READ_ATTEMPTS; attempt++) {
        const uint32_t before = atomic_load_explicit(&slot->sequence, memory_order_acquire);
        if ((before & 1U) != 0U) {
            continue;
        }
        const uint64_t start = atomic_load_explicit(&slot->start, memory_order_relaxed);
        const uint64_t end = atomic_load_explicit(&slot->end, memory_order_relaxed);
        atomic_thread_fence(memory_order_acquire);
        if (atomic_load_explicit(&slot->sequence, memory_order_relaxed) == before) {
            if (address < start) {
                return false;
            }
            return address < end;
        }
    }
    return false;
}

static bool table_contains(const pp_signal_range_slot_t *slots, uint32_t capacity,
                           const _Atomic(uint32_t) *used, uint64_t address) {
    const uint32_t count = atomic_load_explicit(used, memory_order_acquire);
    for (uint32_t index = 0U; index < count && index < capacity; index++) {
        if (slot_contains(&slots[index], address)) {
            return true;
        }
    }
    return false;
}

static bool in_pool(uint64_t address) {
    if (address == 0U) {
        return false;
    }
    return table_contains(pp_signal_state.pool, PP_SIGNAL_POOL_RANGES, &pp_signal_state.pool_used,
                          address);
}

static bool in_reservation(uint64_t address) {
    if (address == 0U) {
        return false;
    }
    return table_contains(pp_signal_state.reservations, PP_SIGNAL_RESERVATIONS,
                          &pp_signal_state.reservations_used, address);
}

// The route of C-0005 section 4. The address of a signal that a thread sent means nothing, so
// such a signal follows the thread's mark and the program counter only. A fault in the pool
// counts by its address or by its program counter, because translated code runs there.
static uint32_t choose_route(const siginfo_t *info, const void *context, uint32_t mark) {
    uint64_t address = 0U;
    if (from_instruction(info)) {
        address = fault_address(info);
    }
    bool pool = in_pool(address);
    if (!pool) {
        pool = in_pool(pp_signal_context_pc(context));
    }
    if (pool && atomic_load_explicit(&pp_signal_state.probe_mode, memory_order_acquire) != 0U) {
        return PP_FAULT_ROUTE_JIT_PROBE;
    }
    if (mark != PP_THREAD_MARK_NONE) {
        return PP_FAULT_ROUTE_THREAD_MARK;
    }
    if (pool) {
        return PP_FAULT_ROUTE_JIT_POOL;
    }
    if (in_reservation(address)) {
        return PP_FAULT_ROUTE_RESERVATION;
    }
    return PP_FAULT_ROUTE_RUNTIME;
}

static uint32_t thread_role(uint32_t mark) {
    switch (mark) {
    case PP_THREAD_MARK_GUEST:
        return PP_THREAD_ROLE_GUEST;
    case PP_THREAD_MARK_TRANSLATOR:
        return PP_THREAD_ROLE_TRANSLATOR;
    default:
        return pp_host_thread_role();
    }
}

// The nanoseconds from start to now.
static int64_t nanoseconds_between(const struct timespec *start, const struct timespec *now) {
    const int64_t seconds = (int64_t)now->tv_sec - (int64_t)start->tv_sec;
    return (seconds * PP_SIGNAL_NANOSECONDS_PER_SECOND) + ((int64_t)now->tv_nsec - start->tv_nsec);
}

// Waits until no thread writes a crash record, at most PP_SIGNAL_WRITER_WAIT_SECONDS. A fault
// that ended the app while another thread was writing its record would end the process before
// that record was renamed into place, and neither record would remain. The bound covers a
// writer that never finishes, such as this very thread when the fault interrupted its write.
static void wait_for_writer(void) {
    struct timespec start;
    if (clock_gettime(CLOCK_MONOTONIC, &start) != 0) {
        return;
    }
    while (!pp_crash_record_writer_idle()) {
        struct timespec now;
        if (clock_gettime(CLOCK_MONOTONIC, &now) != 0 ||
            nanoseconds_between(&start, &now) >=
                PP_SIGNAL_WRITER_WAIT_SECONDS * PP_SIGNAL_NANOSECONDS_PER_SECOND) {
            return;
        }
        struct timeval pause = {.tv_sec = 0, .tv_usec = PP_SIGNAL_WRITER_LOOK_MICROSECONDS};
        (void)select(0, NULL, NULL, NULL, &pause);
    }
}

// Writes the crash record of a fault (C-0005 section 2). When another thread is writing a
// record, this fault waits for it and writes none of its own, which keeps that record for now.
// A later write may still replace it: when the runtime chains this fault to the last-resort
// handler, that handler writes the record of this fault, after a second wait if the writer is
// busy again (signals.md section 3). first is the slot of a thread whose fault came inside its
// guest or probe handler, whose first fault the record names too, or NULL.
static void write_record(int signal_number, const siginfo_t *info, const void *context,
                         uint32_t mark, const char *message, const pp_signal_thread_slot_t *first) {
    pp_crash_info_t crash = {
        .signal = signal_number,
        .code = info != NULL ? info->si_code : 0,
        .fault_address = fault_address(info),
        .program_counter = pp_signal_context_pc(context),
        .link_register = pp_signal_context_lr(context),
        .thread_role = thread_role(mark),
        .is_test = 0U,
        .message = message,
    };
    if (first != NULL) {
        // The handler of this thread stored them before it set in_handler (to_guest).
        atomic_signal_fence(memory_order_acquire);
        crash.first_signal = atomic_load_explicit(&first->first_signal, memory_order_relaxed);
        crash.first_code = atomic_load_explicit(&first->first_code, memory_order_relaxed);
        crash.first_fault_address =
            atomic_load_explicit(&first->first_fault_address, memory_order_relaxed);
        crash.first_program_counter =
            atomic_load_explicit(&first->first_program_counter, memory_order_relaxed);
    }
    if (pp_crash_record_write(&crash) == PP_E_BUSY) {
        wait_for_writer();
    }
}

// Writes the crash record and ends the app by the same signal: the default action comes back,
// and the signal, raised again, is delivered with it at once, because the dispatcher's action
// leaves it unblocked, or once a handler that blocks it returns (C-0005 section 2). A second
// fault while the first record is written waits for it and ends the app too. first is as for
// write_record.
static void end_app(int signal_number, const siginfo_t *info, const void *context, uint32_t mark,
                    const char *message, const pp_signal_thread_slot_t *first) {
    write_record(signal_number, info, context, mark, message, first);

    struct sigaction action;
    (void)memset(&action, 0, sizeof action);
    action.sa_handler = SIG_DFL;
    (void)sigemptyset(&action.sa_mask);
    (void)sigaction(signal_number, &action, NULL);
    (void)raise(signal_number);
}

// Calls a handler box, unless writers switch boxes under the caller more often than
// PP_SIGNAL_READ_ATTEMPTS times, which counts as no handler. The count of callers keeps a
// writer from returning while the box it replaced is in use.
static uint32_t call_handler(pp_signal_handler_slot_t *slot, pp_guest_fault_t *fault) {
    for (int attempt = 0; attempt < PP_SIGNAL_READ_ATTEMPTS; attempt++) {
        const uint32_t index = atomic_load_explicit(&slot->active, memory_order_seq_cst) & 1U;
        pp_signal_handler_box_t *box = &slot->boxes[index];
        (void)atomic_fetch_add_explicit(&box->callers, 1U, memory_order_seq_cst);
        if (atomic_load_explicit(&slot->active, memory_order_seq_cst) == index) {
            const pp_guest_fault_handler_t handler =
                atomic_load_explicit(&box->handler, memory_order_relaxed);
            void *user_data = atomic_load_explicit(&box->user_data, memory_order_relaxed);
            uint32_t result = PP_GUEST_FAULT_DECLINED;
            if (handler != NULL) {
                result = handler(fault, user_data);
            }
            (void)atomic_fetch_sub_explicit(&box->callers, 1U, memory_order_release);
            return result == PP_GUEST_FAULT_HANDLED ? PP_GUEST_FAULT_HANDLED
                                                    : PP_GUEST_FAULT_DECLINED;
        }
        (void)atomic_fetch_sub_explicit(&box->callers, 1U, memory_order_release);
    }
    return PP_GUEST_FAULT_DECLINED;
}

// Calls the guest or the probe handler. On a marked thread the slot says, for as long as the
// handler runs, that the thread is inside it, so that a fault in the handler ends the app.
static void to_guest(uint32_t route, pp_signal_thread_slot_t *own, int signal_number,
                     siginfo_t *info, void *context) {
    const uint32_t mark = mark_of(own);
    pp_guest_fault_t fault = {
        .struct_size = (uint32_t)sizeof(pp_guest_fault_t),
        .route = route,
        .thread_mark = mark,
        .signal = signal_number,
        .code = info != NULL ? info->si_code : 0,
        .fault_address = fault_address(info),
        .program_counter = pp_signal_context_pc(context),
        .signal_info = info,
        .context = context,
    };
    pp_signal_handler_slot_t *slot = &pp_signal_state.guest;
    _Atomic(uint64_t) *handled = &pp_signal_state.guest_handled_count;
    _Atomic(uint64_t) *declined = &pp_signal_state.guest_declined_count;
    // Wine's handler declines a SIGABRT that its own abort() did not raise, such as the C
    // library's for a corrupted heap, and the record says that it is an abort. It gets the fixed
    // text: a line that this thread logged for a failed call may be recent and is not the reason.
    const char *message = signal_number == SIGABRT ? PP_MESSAGE_ABORT : PP_MESSAGE_GUEST_DECLINED;
    uint32_t inside = PP_SIGNAL_IN_GUEST;
    if (route == PP_FAULT_ROUTE_JIT_PROBE) {
        slot = &pp_signal_state.probe;
        handled = &pp_signal_state.probe_handled_count;
        declined = &pp_signal_state.probe_declined_count;
        message = PP_MESSAGE_PROBE_DECLINED;
        inside = PP_SIGNAL_IN_PROBE;
    }
#ifdef PANEPORT_TEST_BUILD
    // The trail keeps the first faults of the guest route before the handler runs, which may
    // never return (fault_trail.h).
    if (route != PP_FAULT_ROUTE_JIT_PROBE) {
        pp_fault_trail_record(&pp_signal_state.fault_trail, &fault);
    }
#endif
    if (own != NULL) {
        // The fault that opens the handler, for the record of a fault inside it.
        atomic_store_explicit(&own->first_signal, fault.signal, memory_order_relaxed);
        atomic_store_explicit(&own->first_code, fault.code, memory_order_relaxed);
        atomic_store_explicit(&own->first_fault_address, fault.fault_address, memory_order_relaxed);
        atomic_store_explicit(&own->first_program_counter, fault.program_counter,
                              memory_order_relaxed);
        atomic_signal_fence(memory_order_release);
        atomic_store_explicit(&own->in_handler, inside, memory_order_relaxed);
    }
    const uint32_t result = call_handler(slot, &fault);
    if (own != NULL) {
        atomic_store_explicit(&own->in_handler, PP_SIGNAL_IN_NONE, memory_order_relaxed);
    }
    if (result == PP_GUEST_FAULT_HANDLED) {
        (void)atomic_fetch_add_explicit(handled, 1U, memory_order_relaxed);
        return;
    }
    (void)atomic_fetch_add_explicit(declined, 1U, memory_order_relaxed);
    end_app(signal_number, info, context, mark, message, NULL);
}

// Whether a fault lies just below the calling thread's stack: a stack overflow, which the
// handler can only see on an alternate stack. The record names it, whichever handler writes it.
static bool stack_overflow(int signal_number, const siginfo_t *info) {
    if ((signal_number != SIGSEGV && signal_number != SIGBUS) || !from_instruction(info)) {
        return false;
    }
    uintptr_t low = 0U;
    uintptr_t high = 0U;
    if (!pp_thread_stack_bounds(&low, &high)) {
        return false;
    }
    const uint64_t address = fault_address(info);
    if (address >= low) {
        return false;
    }
    return low - address <= PP_SIGNAL_STACK_OVERFLOW_REACH;
}

// Runs a saved action's handler as the kernel would have: with the action's mask added to the
// blocked signals, and the signal itself too unless the action asked for SA_NODEFER. The
// dispatcher's own action has SA_NODEFER, so the kernel left the signal unblocked.
static void call_saved(const struct sigaction *saved, int signal_number, siginfo_t *info,
                       void *context) {
    sigset_t blocked = saved->sa_mask;
    if (!pp_signal_has_flag(saved->sa_flags, SA_NODEFER)) {
        (void)sigaddset(&blocked, signal_number);
    }
    sigset_t previous;
    (void)pthread_sigmask(SIG_BLOCK, &blocked, &previous);
    if (pp_signal_has_flag(saved->sa_flags, SA_SIGINFO)) {
        saved->sa_sigaction(signal_number, info, context);
    } else {
        saved->sa_handler(signal_number);
    }
    (void)pthread_sigmask(SIG_SETMASK, &previous, NULL);
}

// Whether an ignored signal would come back at once: a fault of an instruction faults again
// when the handler returns, and Darwin gives the SIGTRAP of a breakpoint instruction the code of
// a sent signal, so an ignored SIGILL or SIGTRAP counts as one too.
static bool ignoring_repeats(int signal_number, const siginfo_t *info) {
    if (signal_number == SIGILL || signal_number == SIGTRAP) {
        return true;
    }
    return from_instruction(info);
}

// Whether Mono's handler may end the app without a record of its own: with crash chaining off,
// Mono does so in its crash path for every SIGILL, and for a SIGSEGV or SIGBUS in managed code
// above the page of its null-reference checks, a stack overflow among them (signals.md
// section 5). Which code faulted, the handler cannot tell, so every such SIGSEGV or SIGBUS
// counts. A SIGABRT counts too, because a managed exception that nothing caught ends in
// abort(). Its record never describes a crash that did not happen: on a thread without a mark no
// abort() returns, neither the C library's nor the Wine fork's, since a handler that returns finds
// the default action back and the signal raised again.
static bool mono_may_end(int signal_number, const siginfo_t *info) {
    if (signal_number == SIGILL || signal_number == SIGABRT) {
        return true;
    }
    if ((signal_number != SIGSEGV && signal_number != SIGBUS) || !from_instruction(info)) {
        return false;
    }
    return fault_address(info) > PP_SIGNAL_RUNTIME_NULL_LIMIT;
}

// Whether the runtime's saved handler, which is not the last-resort handler, may end the app
// without a record of its own, for the signal at index (C-0005 section 4, the crash record on
// the runtime route). On Mono the rule of mono_may_end holds. On CoreCLR the rule is the
// signal's alone: its handlers call the action they saved, so for a signal that had the
// last-resort handler when the library loaded the runtime's handler reaches that handler, which
// writes the record. Only a signal that did not have it then, as in the test host on macOS,
// where the runtime starts before the library is loaded, needs the record first
// (coreclr-signals.md section 9).
static bool runtime_may_end(int signal_number, int index, const siginfo_t *info) {
    if (atomic_load_explicit(&pp_signal_state.runtime, memory_order_relaxed) ==
        PP_SIGNAL_RUNTIME_CORECLR) {
        if (atomic_load_explicit(&pp_signal_state.last_resort_at_load[index],
                                 memory_order_relaxed)) {
            return false;
        }
        return true;
    }
    return mono_may_end(signal_number, info);
}

// The message of an abort's record: the text that pp_signals_note_fatal_text kept, when the
// calling thread logged it and it is recent, else the fixed text. The Wine fork logs why it ends
// the app and calls abort() on the same thread at once, while Mono aborts for an unhandled
// managed exception long after, and on another thread, an old error line of which must not name
// it. buffer receives the copy and must hold PP_CRASH_RECORD_MESSAGE_SIZE bytes. Reads the
// sequence lock of the writer; a text that changes under it is read again a few times, then
// the fixed text is used. Calls only pthread_self and clock_gettime, and atomics.
static const char *abort_message(char *buffer) {
    struct timespec now;
    if (clock_gettime(CLOCK_MONOTONIC, &now) != 0) {
        return PP_MESSAGE_ABORT;
    }
    for (int attempt = 0; attempt < PP_SIGNAL_READ_ATTEMPTS; attempt++) {
        const uint32_t before =
            atomic_load_explicit(&pp_signal_state.fatal_sequence, memory_order_acquire);
        if ((before & 1U) != 0U) {
            continue;
        }
        const uintptr_t thread =
            atomic_load_explicit(&pp_signal_state.fatal_thread, memory_order_relaxed);
        const int64_t seconds =
            atomic_load_explicit(&pp_signal_state.fatal_seconds, memory_order_relaxed);
        uint64_t words[PP_CRASH_RECORD_MESSAGE_SIZE / 8U];
        for (size_t index = 0U; index < PP_CRASH_RECORD_MESSAGE_SIZE / 8U; index++) {
            words[index] =
                atomic_load_explicit(&pp_signal_state.fatal_words[index], memory_order_relaxed);
        }
        atomic_thread_fence(memory_order_acquire);
        if (atomic_load_explicit(&pp_signal_state.fatal_sequence, memory_order_relaxed) != before) {
            continue;
        }
        const int64_t age = (int64_t)now.tv_sec - seconds;
        if (before == 0U || thread != (uintptr_t)pthread_self() || age < 0 ||
            age > PP_SIGNAL_FATAL_TEXT_SECONDS) {
            return PP_MESSAGE_ABORT;
        }
        for (size_t index = 0U; index < PP_CRASH_RECORD_MESSAGE_SIZE; index++) {
            buffer[index] = (char)(unsigned char)(words[index / 8U] >> (8U * (index % 8U)));
        }
        buffer[PP_CRASH_RECORD_MESSAGE_SIZE - 1U] = '\0';
        return buffer[0] == '\0' ? PP_MESSAGE_ABORT : buffer;
    }
    return PP_MESSAGE_ABORT;
}

// Hands a fault to the action that the signal had before the dispatcher, with the original
// arguments. The default action ends the app with a record; ignore returns, unless the signal
// would come back at once, which counts as the default action. The handler of the action is
// checked before its flags, which may be stale (pp_signal_is_default). A saved handler other
// than the last-resort handler that may end the app without a record of its own gets the record
// first (runtime_may_end); when the saved handler is the last-resort handler, it writes the
// record and the dispatcher writes none, and when the runtime's own handler chains to it, that
// handler writes the record again. A SIGABRT has a message of its own in each record, chosen by
// the signal.
static void to_runtime(int signal_number, siginfo_t *info, void *context) {
    (void)atomic_fetch_add_explicit(&pp_signal_state.runtime_count, 1U, memory_order_relaxed);
    const bool overflow = stack_overflow(signal_number, info);
    const char *message = PP_MESSAGE_RUNTIME_DEFAULT;
    char abort_text[PP_CRASH_RECORD_MESSAGE_SIZE];
    const char *first_message = PP_MESSAGE_RUNTIME_CRASH;
    if (signal_number == SIGABRT) {
        message = abort_message(abort_text);
        first_message = message;
    }
    if (overflow) {
        message = PP_MESSAGE_STACK_OVERFLOW;
        first_message = PP_MESSAGE_STACK_OVERFLOW;
    }

    const int index = pp_signal_index(signal_number);
    if (index < 0 || !atomic_load_explicit(&pp_signal_state.installed, memory_order_acquire)) {
        end_app(signal_number, info, context, PP_THREAD_MARK_NONE, message, NULL);
        return;
    }
    const struct sigaction *saved = &pp_signal_state.saved[index];
    if (pp_signal_is_ignored(saved)) {
        if (ignoring_repeats(signal_number, info)) {
            end_app(signal_number, info, context, PP_THREAD_MARK_NONE, message, NULL);
        }
        return;
    }
    if (pp_signal_is_default(saved) || saved->sa_sigaction == pp_signal_dispatch) {
        end_app(signal_number, info, context, PP_THREAD_MARK_NONE, message, NULL);
        return;
    }
    if (saved->sa_sigaction != pp_signal_last_resort &&
        runtime_may_end(signal_number, index, info)) {
        write_record(signal_number, info, context, PP_THREAD_MARK_NONE, first_message, NULL);
    }
    call_saved(saved, signal_number, info, context);
}

// A marked thread that faults again while its own fault is in the guest or the probe handler
// ends the app: the handler faulted, or a signal came while it ran (signals.md section 6).
static bool inside_own_handler(int signal_number, const siginfo_t *info, const void *context,
                               const pp_signal_thread_slot_t *own) {
    if (own == NULL) {
        return false;
    }
    const uint32_t inside = atomic_load_explicit(&own->in_handler, memory_order_relaxed);
    if (inside == PP_SIGNAL_IN_NONE) {
        return false;
    }
    const char *message = PP_MESSAGE_GUEST_FAULTED;
    if (inside == PP_SIGNAL_IN_PROBE) {
        message = PP_MESSAGE_PROBE_FAULTED;
    }
    end_app(signal_number, info, context, mark_of(own), message, own);
    return true;
}

void pp_signal_dispatch(int signal_number, siginfo_t *info, void *context) {
    const int saved_errno = errno;
    pp_signal_thread_slot_t *own = own_slot();
    if (!inside_own_handler(signal_number, info, context, own)) {
        const uint32_t route = choose_route(info, context, mark_of(own));
        if (route == PP_FAULT_ROUTE_RUNTIME) {
            to_runtime(signal_number, info, context);
        } else {
            to_guest(route, own, signal_number, info, context);
        }
    }
    errno = saved_errno;
}

uint32_t pp_signals_current_mark(void) { return mark_of(own_slot()); }

// The handler that the runtime's own handler chains to for a fault it does not take, such as a
// fault in native code: with Mono's crash chaining off, Mono calls the handler that it found
// when it started, before its own crash path (signals.md section 5).
void pp_signal_last_resort(int signal_number, siginfo_t *info, void *context) {
    const int saved_errno = errno;
    char abort_text[PP_CRASH_RECORD_MESSAGE_SIZE];
    const char *message = PP_MESSAGE_LAST_RESORT;
    if (signal_number == SIGABRT) {
        message = abort_message(abort_text);
    }
    if (stack_overflow(signal_number, info)) {
        message = PP_MESSAGE_STACK_OVERFLOW;
    }
    end_app(signal_number, info, context, mark_of(own_slot()), message, NULL);
    errno = saved_errno;
}

// Installs the last-resort handler for each of the six signals that still has the default
// action when the host is loaded: before main, and so before the runtime installs its own
// handlers and saves what it found. A signal that already has another action keeps it, as in
// a test host that loads the host's library after its runtime started, and its flag in
// last_resort_at_load stays false, which the CoreCLR rule of runtime_may_end reads.
__attribute__((constructor)) static void install_last_resort(void) {
    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        const int signal_number = pp_signal_number(index);
        struct sigaction current;
        if (sigaction(signal_number, NULL, &current) != 0 || !pp_signal_is_default(&current)) {
            continue;
        }
        struct sigaction action;
        (void)memset(&action, 0, sizeof action);
        action.sa_sigaction = pp_signal_last_resort;
        action.sa_flags = pp_signal_action_flags();
        (void)sigemptyset(&action.sa_mask);
        if (sigaction(signal_number, &action, NULL) == 0) {
            atomic_store_explicit(&pp_signal_state.last_resort_at_load[index], true,
                                  memory_order_relaxed);
        }
    }
}

#ifdef PANEPORT_TEST_BUILD
void pp_signals_end_app(const char *message) {
    end_app(SIGABRT, NULL, NULL, mark_of(own_slot()), message, NULL);
}
#endif
