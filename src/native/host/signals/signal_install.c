// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Installing the dispatcher, the installed check and the alternate signal stacks
// (docs/design/signals.md sections 3 and 7). None of this runs in a signal handler.

#include <dlfcn.h>
#ifdef __APPLE__
#include <mach-o/dyld.h>
#endif
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include "error.h"
#include "signal_state.h"
#include "signals.h"
#ifdef PANEPORT_TEST_BUILD
#include "signal_ownership.h"
#endif

#ifdef PANEPORT_TEST_BUILD
// The hook of the tests that runs after the actions are saved and before the dispatcher is
// installed: the race window of install_dispatcher. Set before pp_signals_install, one thread.
static pp_signals_saved_hook_t s_saved_hook;

void pp_signals_set_saved_hook(pp_signals_saved_hook_t hook) { s_saved_hook = hook; }
#endif

// The alternate stack that pp_signals_install gave the thread that installed the dispatcher,
// the main thread, and that pp_signals_uninstall takes away again: a process-wide singleton
// (C-0010 section 3), which only that thread reads and writes.
static struct {
    void *stack;
    size_t size;
} s_main_stack;

// Whether the process has loaded an image whose file name is libcoreclr, in any form: the
// library itself, or a framework of that name. The hosting function coreclr_initialize lives in
// that image, and the image is loaded by hostfxr or by the app, not linked into the executable,
// so a lookup in the global scope can miss it. Only Apple's dyld knows the list of images; the
// Linux stand-ins of the native tests have none and report false.
static bool libcoreclr_is_loaded(void) {
#ifdef __APPLE__
    const uint32_t count = _dyld_image_count();
    for (uint32_t index = 0U; index < count; index++) {
        const char *name = _dyld_get_image_name(index);
        if (name == NULL) {
            continue;
        }
        const char *base = strrchr(name, '/');
        base = base != NULL ? base + 1 : name;
        if (strncmp(base, "libcoreclr", strlen("libcoreclr")) == 0) {
            return true;
        }
    }
#endif
    return false;
}

// Which .NET runtime the process runs, as far as the host can tell when pp_init runs. The runtime
// is loaded and started by then, in the app and in the test host. Each runtime exports an entry
// point: Mono's `mono_set_crash_chaining`, which Paneport.Interop imports from the executable on
// the device (signals.md section 5), and CoreCLR's `coreclr_initialize`, the hosting function
// that starts it (coreclr-signals.md section 3). The decision, in this order:
//   1. `mono_set_crash_chaining` resolves in the global scope: Mono.
//   2. `coreclr_initialize` resolves in the global scope, or an image named libcoreclr is in
//      dyld's list of loaded images: CoreCLR. The image list covers the case that the symbol is
//      in a separately loaded library, which dlsym(RTLD_DEFAULT) may not see.
//   3. Neither: Mono. This is the default on purpose: a process without a runtime, such as the
//      native tests, keeps the rules that main has until M10.2, and a CoreCLR app that wrongly
//      counted as Mono is caught by the start-up facts, whose PP_TEST_FACT_CORECLR bit shows
//      the decision on the first run (signals.md section 15).
// Mono's name is looked up first, so a process that somehow has both keeps Mono's rules.
static uint32_t detect_runtime(void) {
    if (dlsym(RTLD_DEFAULT, "mono_set_crash_chaining") != NULL) {
        return PP_SIGNAL_RUNTIME_MONO;
    }
    if (dlsym(RTLD_DEFAULT, "coreclr_initialize") != NULL || libcoreclr_is_loaded()) {
        return PP_SIGNAL_RUNTIME_CORECLR;
    }
    return PP_SIGNAL_RUNTIME_MONO;
}

// Whether two actions name the same handler. sa_handler and sa_sigaction share their storage,
// so the handler compares as one whatever the flags say.
static bool same_action(const struct sigaction *first, const struct sigaction *second) {
    return first->sa_handler == second->sa_handler;
}

// Puts the saved actions of the first count signals back.
static void restore_saved(size_t count) {
    for (size_t index = 0U; index < count && index < PP_SIGNAL_COUNT; index++) {
        (void)sigaction(pp_signal_number(index), &pp_signal_state.saved[index], NULL);
    }
}

// Installs the dispatcher for each signal. An action that changed between reading it and
// replacing it would leave the dispatcher chaining to the wrong handler, so that undoes all.
// The signals before it get their saved actions back; the changed one gets the newer action
// back, which the sigaction call returned, because that is not ours to discard.
static pp_status_t install_dispatcher(void) {
    struct sigaction action;
    (void)memset(&action, 0, sizeof action);
    action.sa_sigaction = pp_signal_dispatch;
    action.sa_flags = pp_signal_action_flags();
    (void)sigemptyset(&action.sa_mask);

    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        const int signal_number = pp_signal_number(index);
        struct sigaction replaced;
        if (sigaction(signal_number, &action, &replaced) != 0) {
            restore_saved(index);
            return pp_error_set(PP_E_SYSTEM, "The system refused the dispatcher's handler of %s.",
                                pp_signals_name(signal_number));
        }
        if (!same_action(&replaced, &pp_signal_state.saved[index])) {
            restore_saved(index);
            (void)sigaction(signal_number, &replaced, NULL);
            return pp_error_set(PP_E_SYSTEM,
                                "The action of %s changed while the dispatcher was installed.",
                                pp_signals_name(signal_number));
        }
    }
    return PP_OK;
}

pp_status_t pp_signals_install(void) {
    if (atomic_load_explicit(&pp_signal_state.installed, memory_order_acquire)) {
        return pp_error_set(PP_E_ALREADY_INITIALIZED,
                            "The signal dispatcher is installed already.");
    }

    // The previous actions are saved before the dispatcher can run, because it reads them as
    // soon as it is installed.
    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        if (sigaction(pp_signal_number(index), NULL, &pp_signal_state.saved[index]) != 0) {
            return pp_error_set(PP_E_SYSTEM, "The action of %s could not be read.",
                                pp_signals_name(pp_signal_number(index)));
        }
    }
#ifdef PANEPORT_TEST_BUILD
    if (s_saved_hook != NULL) {
        s_saved_hook();
    }
#endif
    atomic_store_explicit(&pp_signal_state.runtime, detect_runtime(), memory_order_relaxed);
    atomic_store_explicit(&pp_signal_state.installed, true, memory_order_release);

    pp_status_t status = install_dispatcher();
    if (status == PP_OK) {
        // The main thread's stack stays for the life of the process, unless pp_init fails
        // after this and uninstalls the dispatcher again.
        status = pp_signal_stack_ensure(&s_main_stack.stack, &s_main_stack.size);
        if (status != PP_OK) {
            restore_saved(PP_SIGNAL_COUNT);
        }
    }
#ifdef PANEPORT_TEST_BUILD
    // What the ownership check of test builds compares with later (signal_ownership.c).
    if (status == PP_OK) {
        status = pp_signal_ownership_record();
        if (status != PP_OK) {
            restore_saved(PP_SIGNAL_COUNT);
            pp_signal_stack_release(s_main_stack.stack, s_main_stack.size);
            s_main_stack.stack = NULL;
            s_main_stack.size = 0U;
        }
    }
#endif
    if (status != PP_OK) {
        atomic_store_explicit(&pp_signal_state.installed, false, memory_order_release);
    }
    return status;
}

void pp_signals_uninstall(void) {
    if (atomic_load_explicit(&pp_signal_state.installed, memory_order_acquire)) {
        restore_saved(PP_SIGNAL_COUNT);
        atomic_store_explicit(&pp_signal_state.installed, false, memory_order_release);
#ifdef PANEPORT_TEST_BUILD
        pp_signal_ownership_forget();
#endif
        pp_signal_stack_release(s_main_stack.stack, s_main_stack.size);
        s_main_stack.stack = NULL;
        s_main_stack.size = 0U;
    }
}

pp_status_t pp_signals_check_installed(int32_t *replaced_signal) {
    if (replaced_signal != NULL) {
        *replaced_signal = 0;
    }
    if (!atomic_load_explicit(&pp_signal_state.installed, memory_order_acquire)) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "The signal dispatcher is not installed: pp_init installs it.");
    }
    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        const int signal_number = pp_signal_number(index);
        struct sigaction current;
        const bool read = sigaction(signal_number, NULL, &current) == 0;
        if (!read || !pp_signal_has_flag(current.sa_flags, SA_SIGINFO) ||
            current.sa_sigaction != pp_signal_dispatch) {
            if (replaced_signal != NULL) {
                *replaced_signal = signal_number;
            }
            return pp_error_set(PP_E_SYSTEM, "%s no longer has the signal dispatcher's handler.",
                                pp_signals_name(signal_number));
        }
    }
    return PP_OK;
}

const char *pp_signals_name(int32_t signal) {
    switch (signal) {
    case SIGSEGV:
        return "SIGSEGV";
    case SIGBUS:
        return "SIGBUS";
    case SIGILL:
        return "SIGILL";
    case SIGFPE:
        return "SIGFPE";
    case SIGTRAP:
        return "SIGTRAP";
    case SIGABRT:
        return "SIGABRT";
    default:
        return "an unknown signal";
    }
}

const char *pp_signals_comparison_name(int32_t comparison) {
    switch (comparison) {
    case SIGUSR1:
        return "SIGUSR1";
    case SIGTERM:
        return "SIGTERM";
    case SIGPIPE:
        return "SIGPIPE";
    case SIGINT:
        return "SIGINT";
    case SIGQUIT:
        return "SIGQUIT";
    case PP_TEST_OWNERSHIP_THREAD_PORT:
        return "The exception port for EXC_MASK_BAD_ACCESS of the thread that called pp_init";
    case PP_TEST_OWNERSHIP_TASK_PORTS:
        return "The task's exception ports for the kinds that CoreCLR takes";
    default:
        return pp_signals_name(comparison);
    }
}

pp_status_t pp_signal_stack_ensure(void **stack, size_t *size) {
    *stack = NULL;
    *size = 0U;
    stack_t current;
    if (sigaltstack(NULL, &current) != 0) {
        return pp_error_set(PP_E_SYSTEM, "The thread's alternate signal stack could not be read.");
    }
    // A stack that another part of the process set, such as a sanitizer's or the Wine fork's,
    // stays: whoever set it frees it.
    if (!pp_signal_has_flag(current.ss_flags, SS_DISABLE)) {
        return PP_OK;
    }

    const long page = sysconf(_SC_PAGESIZE);
    if (page <= 0) {
        return pp_error_set(PP_E_SYSTEM, "The system did not report its page size.");
    }
    const size_t guard = (size_t)page;
    const size_t mapped = guard + PP_SIGNAL_STACK_SIZE;
    unsigned char *memory =
        mmap(NULL, mapped, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANON, -1, 0);
    if (memory == MAP_FAILED) {
        return pp_error_set(PP_E_OUT_OF_MEMORY, "The alternate signal stack could not be mapped.");
    }
    // A handler that overflows the stack faults on the guard page instead of writing below it.
    if (mprotect(memory, guard, PROT_NONE) != 0) {
        (void)munmap(memory, mapped);
        return pp_error_set(PP_E_SYSTEM, "The guard page of the alternate signal stack could not "
                                         "be set.");
    }

    const stack_t replacement = {
        .ss_sp = memory + guard,
        .ss_size = PP_SIGNAL_STACK_SIZE,
        .ss_flags = 0,
    };
    if (sigaltstack(&replacement, NULL) != 0) {
        (void)munmap(memory, mapped);
        return pp_error_set(PP_E_SYSTEM, "The alternate signal stack could not be set.");
    }
    *stack = memory;
    *size = mapped;
    return PP_OK;
}

void pp_signal_stack_release(void *stack, size_t size) {
    if (stack == NULL) {
        return;
    }
    // The addresses are compared as integers: the stack that the system reports and the mapping
    // are not one C object.
    const uintptr_t low = (uintptr_t)stack;
    stack_t current;
    if (sigaltstack(NULL, &current) != 0) {
        return;
    }
    const uintptr_t base = (uintptr_t)current.ss_sp;
    if (!pp_signal_has_flag(current.ss_flags, SS_DISABLE) && base >= low && base < low + size) {
        // The thread still runs its handlers on this stack, so it is disabled before it is
        // unmapped, with its own base and size: Apple's C library refuses any new stack smaller
        // than MINSIGSTKSZ, a disabling one included. When the system refuses, the mapping
        // stays rather than leave a stack that the next signal could not use.
        const stack_t disabled = {
            .ss_sp = current.ss_sp,
            .ss_size = current.ss_size,
            .ss_flags = SS_DISABLE,
        };
        if (sigaltstack(&disabled, NULL) != 0) {
            return;
        }
    }
    (void)munmap(stack, size);
}
