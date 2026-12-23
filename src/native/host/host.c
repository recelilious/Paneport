// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The life cycle group of C-0005 section 2, pp_abi_version and pp_free.

#include <stdatomic.h>
#include <stddef.h>
#include <stdlib.h>

#include "address_space.h"
#include "crash_record.h"
#include "display_state.h"
#include "error.h"
#include "event_thread.h"
#include "governor/governor.h"
#include "host_state.h"
#include "input_state.h"
#include "jit/jit_provider.h"
#include "log.h"
#include "paneport/host.h"
#include "platform.h"
#include "signals/signals.h"
#include "steam_token.h"
#include "thread_role.h"
#include "uncaught_guard.h"
#include "wine_session.h"

enum {
    PP_HOST_NOT_STARTED = 0,
    PP_HOST_STARTING = 1,
    PP_HOST_RUNNING = 2,
    PP_HOST_STOPPED = 3,
};

// The life cycle: a process-wide singleton (C-0010 section 3).
static struct {
    _Atomic(int) state;
} s_host;

bool pp_host_on_main_thread(void) { return pp_thread_role_is_main_thread(); }

PP_EXPORT uint32_t pp_abi_version(void) {
    return ((uint32_t)PP_ABI_VERSION_MAJOR << 16U) | (uint32_t)PP_ABI_VERSION_MINOR;
}

PP_EXPORT void pp_free(void *memory) { free(memory); }

bool pp_host_is_running(void) {
    return atomic_load_explicit(&s_host.state, memory_order_acquire) == PP_HOST_RUNNING;
}

pp_status_t pp_host_check_main_call(const char *function) {
    if (atomic_load_explicit(&s_host.state, memory_order_acquire) != PP_HOST_RUNNING) {
        return pp_error_set(PP_E_NOT_INITIALIZED, "%s needs a running host: call pp_init first.",
                            function);
    }
    if (!pp_host_on_main_thread()) {
        return pp_error_set(PP_E_WRONG_THREAD, "%s runs only on the main thread.", function);
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_init(const pp_init_config_t *config) {
    pp_error_clear();
    // Before anything else maps memory: the range at the preferred base of an x86-64 EXE,
    // which the session hands to the Wine fork (docs/design/native-host.md section 3).
    pp_address_space_reserve_early();
#ifndef PANEPORT_TEST_BUILD
    if (!pp_platform_is_main_thread()) {
        return pp_error_set(PP_E_WRONG_THREAD, "pp_init runs only on the main thread.");
    }
#endif
    if (config == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_init needs a configuration.");
    }
    if (config->struct_size < sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_init needs a struct_size of at least 4, not %u.",
                            (unsigned)config->struct_size);
    }

    int expected = PP_HOST_NOT_STARTED;
    if (!atomic_compare_exchange_strong(&s_host.state, &expected, PP_HOST_STARTING)) {
        return pp_error_set(PP_E_ALREADY_INITIALIZED,
                            "pp_init runs once per process, and it already ran.");
    }

    const size_t folder_end =
        offsetof(pp_init_config_t, crash_record_folder) + sizeof config->crash_record_folder;
    const char *folder = config->struct_size >= folder_end ? config->crash_record_folder : NULL;
    pp_status_t status = PP_OK;
    if (folder != NULL) {
        status = pp_crash_record_prepare(folder);
    }
    // The input queue is plain memory, so it comes before anything that can fail for a reason of
    // the system.
    if (status == PP_OK) {
        status = pp_input_start();
    }
    // The dispatcher comes after the crash record folder, so that a fault it ends the app with
    // leaves a record, and before any guest thread can exist (C-0005 section 4).
    if (status == PP_OK) {
        status = pp_signals_install();
    }
    if (status == PP_OK) {
        status = pp_event_thread_start();
        if (status != PP_OK) {
            (void)pp_error_set(status, "The host event thread could not start.");
        }
    }
    // The governor posts its events through the event thread, which runs now.
    if (status == PP_OK) {
        status = pp_governor_start();
        if (status != PP_OK) {
            (void)pp_error_set(status, "The memory governor's thread could not start.");
            pp_event_thread_stop();
        }
    }
#ifdef PANEPORT_TEST_BUILD
    // Test builds check that each signal still has the dispatcher's handler.
    if (status == PP_OK) {
        status = pp_signals_check_installed(NULL);
        if (status != PP_OK) {
            pp_governor_stop();
            pp_event_thread_stop();
        }
    }
#endif
    if (status != PP_OK) {
        // Nothing that pp_init set up before the failure may outlive it.
        pp_signals_uninstall();
        pp_crash_record_reset();
        atomic_store_explicit(&s_host.state, PP_HOST_NOT_STARTED, memory_order_release);
        return status;
    }

#ifdef PANEPORT_TEST_BUILD
    pp_thread_role_set_main_thread();
#endif
    // The last step of a pp_init that succeeds: from here on the process's uncaught-exception
    // handler is the host's, and the handler that was set stays the one it calls (C-0005
    // section 4).
    pp_uncaught_guard_install();
    atomic_store_explicit(&s_host.state, PP_HOST_RUNNING, memory_order_release);
    (void)pp_log(PP_LOG_INFO, "The native host started, with interface version %d.%d.",
                 PP_ABI_VERSION_MAJOR, PP_ABI_VERSION_MINOR);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_shutdown(void) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_shutdown");
    if (status != PP_OK) {
        return status;
    }
    // The session's threads and its Windows process would outlive the event thread, and the
    // session could no longer be stopped; a launch still inside the runtime would post its
    // process's end and the session's after the event thread stopped.
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY,
                            "pp_shutdown needs the Wine session stopped and no pp_process_launch "
                            "inside the runtime: call pp_session_stop first, and let the launch "
                            "return.");
    }
    // The fork must stop using the layer before the host goes, so an attached layer is detached
    // first, and the fork's display handler hears of it as of any detach (paneport/display.h).
    pp_display_detach_for_shutdown();
    // A session that ended by itself may still owe its process's last lines, its process's end
    // and its own, and have threads to join: they come while the event thread still delivers.
    pp_session_collect();
    pp_steam_token_end();
    pp_input_stop();

    (void)pp_log(PP_LOG_INFO, "The native host is stopping.");
    // The JIT provider's last events still reach the callback, before the event thread stops.
    pp_jit_provider_stop();
    pp_governor_stop();
    pp_event_thread_stop();
    atomic_store_explicit(&s_host.state, PP_HOST_STOPPED, memory_order_release);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_set_event_callback(pp_event_callback_t callback, void *user_data) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_set_event_callback");
    if (status != PP_OK) {
        return status;
    }
    pp_event_thread_set_event_callback(callback, user_data);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_set_log_callback(pp_log_callback_t callback, void *user_data) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_set_log_callback");
    if (status != PP_OK) {
        return status;
    }
    pp_event_thread_set_log_callback(callback, user_data);
    return PP_OK;
}
