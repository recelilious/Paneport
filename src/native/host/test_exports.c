// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The exports of paneport/testing.h. CMake compiles this file into test builds only
// (PANEPORT_TEST_BUILD), so the framework that the main app ships exports none of them.

#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>

#include "address_space.h"
#include "crash_record.h"
#include "error.h"
#include "event_thread.h"
#include "frames.h"
#include "governor/governor_platform.h"
#include "host_state.h"
#include "input_state.h"
#include "jit/jit_layout_probe.h"
#include "jit/jit_layout_suite.h"
#include "jit/jit_provider.h"
#include "jit/jit_self_test.h"
#include "jit_state.h"
#include "log.h"
#include "memory_budget.h"
#include "paneport/display.h"
#include "paneport/host.h"
#include "paneport/input.h"
#include "paneport/jit.h"
#include "paneport/memory.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "paneport/threads.h"
#include "paneport/wine_bridge.h"
#include "region_scan.h"
#include "signals/signals.h"
#include "steam_token.h"
#include "thread_role.h"
#include "tier/tier.h"
#include "tier/tier_canary.h"
#include "vulkan/vulkan_probe.h"
#include "wine_session.h"

#define PP_MEMBER(type, member)                                                                    \
    {(uint32_t)sizeof(pp_test_layout_member_t), #member, (uint32_t)offsetof(type, member),         \
     (uint32_t)sizeof(((type *)NULL)->member)}

#define PP_STRUCT(type, members)                                                                   \
    {(uint32_t)sizeof(pp_test_layout_struct_t), #type, (uint32_t)sizeof(type),                     \
     (uint32_t)(sizeof(members) / sizeof((members)[0])), members}

static const pp_test_layout_member_t k_init_config_members[] = {
    PP_MEMBER(pp_init_config_t, struct_size),
    PP_MEMBER(pp_init_config_t, crash_record_folder),
};

static const pp_test_layout_member_t k_event_members[] = {
    PP_MEMBER(pp_event_t, struct_size), PP_MEMBER(pp_event_t, kind),
    PP_MEMBER(pp_event_t, code),        PP_MEMBER(pp_event_t, handle),
    PP_MEMBER(pp_event_t, address),     PP_MEMBER(pp_event_t, parent),
    PP_MEMBER(pp_event_t, left_behind), PP_MEMBER(pp_event_t, role),
};

static const pp_test_layout_member_t k_log_line_members[] = {
    PP_MEMBER(pp_log_line_t, struct_size), PP_MEMBER(pp_log_line_t, level),
    PP_MEMBER(pp_log_line_t, thread_id),   PP_MEMBER(pp_log_line_t, text),
    PP_MEMBER(pp_log_line_t, source),      PP_MEMBER(pp_log_line_t, process),
    PP_MEMBER(pp_log_line_t, flags),       PP_MEMBER(pp_log_line_t, dropped),
};

static const pp_test_layout_member_t k_session_config_members[] = {
    PP_MEMBER(pp_session_config_t, struct_size),
    PP_MEMBER(pp_session_config_t, architecture),
    PP_MEMBER(pp_session_config_t, prefix_folder),
    PP_MEMBER(pp_session_config_t, runtime_folder),
    PP_MEMBER(pp_session_config_t, environment),
    PP_MEMBER(pp_session_config_t, shader_cache_folder),
    PP_MEMBER(pp_session_config_t, install_folder),
    PP_MEMBER(pp_session_config_t, blocked_programs),
    PP_MEMBER(pp_session_config_t, helper_programs),
    PP_MEMBER(pp_session_config_t, title_share),
    PP_MEMBER(pp_session_config_t, program_share),
    PP_MEMBER(pp_session_config_t, helper_share),
    PP_MEMBER(pp_session_config_t, reserved),
};

static const pp_test_layout_member_t k_process_config_members[] = {
    PP_MEMBER(pp_process_config_t, struct_size),    PP_MEMBER(pp_process_config_t, capture_output),
    PP_MEMBER(pp_process_config_t, program_folder), PP_MEMBER(pp_process_config_t, program),
    PP_MEMBER(pp_process_config_t, arguments),      PP_MEMBER(pp_process_config_t, working_folder),
    PP_MEMBER(pp_process_config_t, kind),           PP_MEMBER(pp_process_config_t, reserved),
};

static const pp_test_layout_member_t k_process_state_members[] = {
    PP_MEMBER(pp_process_state_t, struct_size),
    PP_MEMBER(pp_process_state_t, state),
    PP_MEMBER(pp_process_state_t, exit_code),
};

static const pp_test_layout_member_t k_memory_budget_members[] = {
    PP_MEMBER(pp_memory_budget_t, struct_size),
    PP_MEMBER(pp_memory_budget_t, game_mode_level_reached),
    PP_MEMBER(pp_memory_budget_t, limit_bytes),
    PP_MEMBER(pp_memory_budget_t, available_bytes),
    PP_MEMBER(pp_memory_budget_t, footprint_bytes),
};

static const pp_test_layout_member_t k_display_size_members[] = {
    PP_MEMBER(pp_display_size_t, struct_size), PP_MEMBER(pp_display_size_t, reserved),
    PP_MEMBER(pp_display_size_t, width),       PP_MEMBER(pp_display_size_t, height),
    PP_MEMBER(pp_display_size_t, scale),       PP_MEMBER(pp_display_size_t, refresh_rate),
};

static const pp_test_layout_member_t k_input_event_members[] = {
    PP_MEMBER(pp_input_event_t, struct_size),
    PP_MEMBER(pp_input_event_t, kind),
    PP_MEMBER(pp_input_event_t, time_ns),
    PP_MEMBER(pp_input_event_t, id),
    PP_MEMBER(pp_input_event_t, code),
    PP_MEMBER(pp_input_event_t, state),
    PP_MEMBER(pp_input_event_t, x),
    PP_MEMBER(pp_input_event_t, y),
    PP_MEMBER(pp_input_event_t, right_x),
    PP_MEMBER(pp_input_event_t, right_y),
    PP_MEMBER(pp_input_event_t, left_trigger),
    PP_MEMBER(pp_input_event_t, right_trigger),
    PP_MEMBER(pp_input_event_t, reserved),
};

static const pp_test_layout_member_t k_layout_member_members[] = {
    PP_MEMBER(pp_test_layout_member_t, struct_size),
    PP_MEMBER(pp_test_layout_member_t, name),
    PP_MEMBER(pp_test_layout_member_t, offset),
    PP_MEMBER(pp_test_layout_member_t, size),
};

static const pp_test_layout_member_t k_layout_struct_members[] = {
    PP_MEMBER(pp_test_layout_struct_t, struct_size),
    PP_MEMBER(pp_test_layout_struct_t, name),
    PP_MEMBER(pp_test_layout_struct_t, size),
    PP_MEMBER(pp_test_layout_struct_t, member_count),
    PP_MEMBER(pp_test_layout_struct_t, members),
};

static const pp_test_layout_member_t k_harness_config_members[] = {
    PP_MEMBER(pp_test_signal_harness_config_t, struct_size),
    PP_MEMBER(pp_test_signal_harness_config_t, marked_threads),
    PP_MEMBER(pp_test_signal_harness_config_t, unmarked_threads),
    PP_MEMBER(pp_test_signal_harness_config_t, pause_microseconds),
};

static const pp_test_layout_member_t k_signal_counters_members[] = {
    PP_MEMBER(pp_test_signal_counters_t, struct_size),
    PP_MEMBER(pp_test_signal_counters_t, running),
    PP_MEMBER(pp_test_signal_counters_t, guest_faults_raised_by_mark),
    PP_MEMBER(pp_test_signal_counters_t, guest_faults_handled_by_mark),
    PP_MEMBER(pp_test_signal_counters_t, guest_faults_raised_by_address),
    PP_MEMBER(pp_test_signal_counters_t, guest_faults_handled_by_address),
    PP_MEMBER(pp_test_signal_counters_t, unexpected_faults),
    PP_MEMBER(pp_test_signal_counters_t, runtime_faults),
};

static const pp_test_layout_member_t k_jit_status_members[] = {
    PP_MEMBER(pp_jit_status_t, struct_size),
    PP_MEMBER(pp_jit_status_t, state),
    PP_MEMBER(pp_jit_status_t, failure),
    PP_MEMBER(pp_jit_status_t, debugged_since_launch),
    PP_MEMBER(pp_jit_status_t, attached_now),
    PP_MEMBER(pp_jit_status_t, enabler_opened),
    PP_MEMBER(pp_jit_status_t, foreign_debugger),
    PP_MEMBER(pp_jit_status_t, requested_mib),
    PP_MEMBER(pp_jit_status_t, pool_mib),
    PP_MEMBER(pp_jit_status_t, regions_planned),
    PP_MEMBER(pp_jit_status_t, regions_mapped),
    PP_MEMBER(pp_jit_status_t, in_state_ms),
    PP_MEMBER(pp_jit_status_t, debugger_attached_ms),
    PP_MEMBER(pp_jit_status_t, requesting_ms),
    PP_MEMBER(pp_jit_status_t, waiting_detach_ms),
    PP_MEMBER(pp_jit_status_t, verifying_ms),
    PP_MEMBER(pp_jit_status_t, authorization_ms),
};

static const pp_test_layout_member_t k_memory_status_members[] = {
    PP_MEMBER(pp_memory_status_t, struct_size),
    PP_MEMBER(pp_memory_status_t, game_mode_level_reached),
    PP_MEMBER(pp_memory_status_t, pressure_level),
    PP_MEMBER(pp_memory_status_t, thermal_state),
    PP_MEMBER(pp_memory_status_t, sample_interval_ms),
    PP_MEMBER(pp_memory_status_t, sample_count),
    PP_MEMBER(pp_memory_status_t, limit_bytes),
    PP_MEMBER(pp_memory_status_t, available_bytes),
    PP_MEMBER(pp_memory_status_t, footprint_bytes),
    PP_MEMBER(pp_memory_status_t, peak_footprint_bytes),
    PP_MEMBER(pp_memory_status_t, highest_limit_bytes),
    PP_MEMBER(pp_memory_status_t, jit_pool_bytes),
    PP_MEMBER(pp_memory_status_t, physical_memory_bytes),
};

static const pp_test_layout_member_t k_memory_sample_members[] = {
    PP_MEMBER(pp_memory_sample_t, struct_size),
    PP_MEMBER(pp_memory_sample_t, pressure_level),
    PP_MEMBER(pp_memory_sample_t, thermal_state),
    PP_MEMBER(pp_memory_sample_t, game_mode_level_reached),
    PP_MEMBER(pp_memory_sample_t, elapsed_ms),
    PP_MEMBER(pp_memory_sample_t, limit_bytes),
    PP_MEMBER(pp_memory_sample_t, available_bytes),
    PP_MEMBER(pp_memory_sample_t, footprint_bytes),
};

static const pp_test_layout_member_t k_thread_time_members[] = {
    PP_MEMBER(pp_thread_time_t, struct_size), PP_MEMBER(pp_thread_time_t, group),
    PP_MEMBER(pp_thread_time_t, thread),      PP_MEMBER(pp_thread_time_t, cpu_ns),
    PP_MEMBER(pp_thread_time_t, name),
};

static const pp_test_layout_member_t k_tier_canary_members[] = {
    PP_MEMBER(pp_test_memory_tier_canary_t, struct_size),
    PP_MEMBER(pp_test_memory_tier_canary_t, commits),
    PP_MEMBER(pp_test_memory_tier_canary_t, bytes),
    PP_MEMBER(pp_test_memory_tier_canary_t, mismatched_pages),
    PP_MEMBER(pp_test_memory_tier_canary_t, footprint_before_bytes),
    PP_MEMBER(pp_test_memory_tier_canary_t, footprint_filled_bytes),
    PP_MEMBER(pp_test_memory_tier_canary_t, footprint_after_bytes),
    PP_MEMBER(pp_test_memory_tier_canary_t, allocated_bytes),
    PP_MEMBER(pp_test_memory_tier_canary_t, mapped_after_bytes),
};

static const pp_test_layout_member_t k_region_range_members[] = {
    PP_MEMBER(pp_test_region_range_t, struct_size),
    PP_MEMBER(pp_test_region_range_t, protection),
    PP_MEMBER(pp_test_region_range_t, max_protection),
    PP_MEMBER(pp_test_region_range_t, reserved),
    PP_MEMBER(pp_test_region_range_t, start),
    PP_MEMBER(pp_test_region_range_t, size),
};

static const pp_test_layout_member_t k_region_scan_members[] = {
    PP_MEMBER(pp_test_region_scan_t, struct_size),
    PP_MEMBER(pp_test_region_scan_t, kept),
    PP_MEMBER(pp_test_region_scan_t, regions),
    PP_MEMBER(pp_test_region_scan_t, findings),
    PP_MEMBER(pp_test_region_scan_t, max_both_regions),
    PP_MEMBER(pp_test_region_scan_t, max_both_bytes),
};

// Every struct that crosses the interface (C-0005 section 5). A struct added to a header is
// added here in the same change, and to the C# definitions of Paneport.Interop.
static const pp_test_layout_struct_t k_layout_table[] = {
    PP_STRUCT(pp_init_config_t, k_init_config_members),
    PP_STRUCT(pp_event_t, k_event_members),
    PP_STRUCT(pp_log_line_t, k_log_line_members),
    PP_STRUCT(pp_memory_budget_t, k_memory_budget_members),
    PP_STRUCT(pp_memory_status_t, k_memory_status_members),
    PP_STRUCT(pp_memory_sample_t, k_memory_sample_members),
    PP_STRUCT(pp_jit_status_t, k_jit_status_members),
    PP_STRUCT(pp_session_config_t, k_session_config_members),
    PP_STRUCT(pp_process_config_t, k_process_config_members),
    PP_STRUCT(pp_process_state_t, k_process_state_members),
    PP_STRUCT(pp_display_size_t, k_display_size_members),
    PP_STRUCT(pp_input_event_t, k_input_event_members),
    PP_STRUCT(pp_thread_time_t, k_thread_time_members),
    PP_STRUCT(pp_test_layout_member_t, k_layout_member_members),
    PP_STRUCT(pp_test_layout_struct_t, k_layout_struct_members),
    PP_STRUCT(pp_test_signal_harness_config_t, k_harness_config_members),
    PP_STRUCT(pp_test_signal_counters_t, k_signal_counters_members),
    PP_STRUCT(pp_test_memory_tier_canary_t, k_tier_canary_members),
    PP_STRUCT(pp_test_region_range_t, k_region_range_members),
    PP_STRUCT(pp_test_region_scan_t, k_region_scan_members),
};

PP_EXPORT pp_status_t pp_test_get_layout_table(const pp_test_layout_struct_t **table,
                                               uint32_t *count) {
    pp_error_clear();
    if (table == NULL || count == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_get_layout_table needs two outputs.");
    }
    *table = k_layout_table;
    *count = (uint32_t)(sizeof k_layout_table / sizeof k_layout_table[0]);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_write_crash_record(const char *message) {
    pp_error_clear();
    if (message == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_write_crash_record needs a message.");
    }

    const pp_crash_info_t info = {
        .signal = 0,
        .code = 0,
        .fault_address = 0U,
        .program_counter = 0U,
        .thread_role = pp_host_thread_role(),
        .is_test = 1U,
        .message = message,
    };
    const pp_status_t status = pp_crash_record_write(&info);
    switch (status) {
    case PP_OK:
        return PP_OK;
    case PP_E_NOT_INITIALIZED:
        return pp_error_set(status, "pp_init has not set a crash record folder.");
    case PP_E_BUSY:
        return pp_error_set(status, "Another crash record is being written.");
    default:
        return pp_error_set(status, "The crash record could not be written.");
    }
}

PP_EXPORT pp_status_t pp_test_set_memory_stub(uint64_t available_bytes, uint64_t footprint_bytes) {
    pp_error_clear();
    const pp_status_t status = pp_memory_set_stub(available_bytes, footprint_bytes);
    if (status != PP_OK) {
        return pp_error_set(status, "The memory stub exists only where the host cannot read the "
                                    "system, such as macOS.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_set_thermal_stub(uint32_t state) {
    pp_error_clear();
    if (state > PP_THERMAL_STATE_CRITICAL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_set_thermal_stub takes 0 to 3, not %u.",
                            (unsigned)state);
    }
    const pp_status_t status = pp_governor_platform_set_thermal_stub(state);
    if (status != PP_OK) {
        return pp_error_set(status, "The thermal stub exists only where the host cannot read the "
                                    "system, such as macOS.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_report_system_pressure(uint32_t level) {
    pp_error_clear();
    if (level > PP_MEMORY_PRESSURE_CRITICAL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_report_system_pressure takes 0 to 2, not %u.",
                            (unsigned)level);
    }
    const pp_status_t status = pp_governor_platform_report_pressure_stub(level);
    if (status != PP_OK) {
        return pp_error_set(status, "The pressure stub exists only where the system reports no "
                                    "pressure of its own, such as macOS.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_memory_tier_open(const char *directory,
                                               uint64_t free_space_reserve_bytes) {
    pp_error_clear();
    const pp_status_t status = pp_tier_open(directory, free_space_reserve_bytes);
    if (status == PP_E_ALREADY_INITIALIZED) {
        return pp_error_set(PP_E_BUSY, "The memory tier is open already.");
    }
    return status;
}

PP_EXPORT pp_status_t pp_test_memory_tier_close(void) {
    pp_error_clear();
    pp_tier_close();
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_memory_tier_read(uint64_t *mapped_bytes, uint32_t *commits,
                                               uint32_t *refused, uint32_t *punch_failures) {
    pp_error_clear();
    pp_tier_stats_t stats;
    pp_tier_read_stats(&stats);
    if (mapped_bytes != NULL) {
        *mapped_bytes = stats.mapped_bytes;
    }
    if (commits != NULL) {
        *commits = stats.commits;
    }
    if (refused != NULL) {
        *refused = stats.refused;
    }
    if (punch_failures != NULL) {
        *punch_failures = stats.punch_failures;
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_memory_tier_canary(const char *directory, uint64_t bytes,
                                                 pp_test_memory_tier_canary_t *result) {
    pp_error_clear();
    return pp_tier_canary(directory, bytes, result);
}

PP_EXPORT pp_status_t pp_test_jit_plant_status(uint32_t pattern) {
    pp_error_clear();
    if (pattern > 3U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_jit_plant_status takes 0 to 3, not %u.",
                            (unsigned)pattern);
    }
    if (pattern == 0U) {
        pp_jit_provider_plant_status(NULL);
        return PP_OK;
    }
    // The patterns of paneport/testing.h.
    pp_jit_status_t status;
    memset(&status, 0, sizeof status);
    status.struct_size = (uint32_t)sizeof status;
    const uint64_t milliseconds = (uint64_t)pattern * 1000U;
    if (pattern == 1U) {
        status.state = PP_JIT_STATE_FAILED;
        status.failure = PP_JIT_FAILURE_SYSTEM;
        status.debugged_since_launch = 1U;
        status.attached_now = 1U;
        status.requested_mib = 601U;
        status.pool_mib = 602U;
        status.regions_planned = 5U;
        status.regions_mapped = 7U;
    } else if (pattern == 2U) {
        status.state = PP_JIT_STATE_VERIFYING;
        status.failure = PP_JIT_FAILURE_MEMORY_LIMIT;
        status.debugged_since_launch = 1U;
        status.enabler_opened = 1U;
        status.requested_mib = 603U;
        status.pool_mib = 604U;
        status.regions_planned = 2U;
        status.regions_mapped = 3U;
    } else {
        // The flags of pattern 1 inverted.
        status.state = PP_JIT_STATE_WAITING_DETACH;
        status.failure = PP_JIT_FAILURE_DEBUGGER_LOST;
        status.enabler_opened = 1U;
        status.foreign_debugger = 1U;
        status.requested_mib = 605U;
        status.pool_mib = 606U;
        status.regions_planned = 4U;
        status.regions_mapped = 8U;
    }
    status.in_state_ms = milliseconds + 1U;
    status.debugger_attached_ms = milliseconds + 2U;
    status.requesting_ms = milliseconds + 3U;
    status.waiting_detach_ms = milliseconds + 4U;
    status.verifying_ms = milliseconds + 5U;
    status.authorization_ms = milliseconds + 6U;
    pp_jit_provider_plant_status(&status);
    return PP_OK;
}

static pp_status_t posted(pp_status_t status, const char *what) {
    switch (status) {
    case PP_OK:
        return PP_OK;
    case PP_E_BUSY:
        return pp_error_set(status, "The host %s queue is full.", what);
    default:
        return pp_error_set(status, "The host is not running, so it takes no %s.", what);
    }
}

PP_EXPORT pp_status_t pp_test_post_event(uint32_t kind, int64_t code) {
    pp_error_clear();
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = kind,
        .code = code,
        .handle = 0U,
        .address = 0U,
    };
    return posted(pp_event_thread_post_event(&event), "event");
}

PP_EXPORT pp_status_t pp_test_log(int32_t level, const char *text) {
    pp_error_clear();
    if (text == NULL || level < PP_LOG_DEBUG || level > PP_LOG_ERROR) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_log needs a text and a known level.");
    }
    return posted(pp_log(level, "%s", text), "log");
}

PP_EXPORT pp_status_t pp_test_log_with_source(int32_t level, uint32_t source, uint64_t process,
                                              const char *text) {
    pp_error_clear();
    if (text == NULL || level < PP_LOG_DEBUG || level > PP_LOG_ERROR ||
        source > PP_LOG_SOURCE_GUEST_ERRORS) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_log_with_source needs a text, a known "
                                                   "level and a known source.");
    }
    pp_log_entry_t entry;
    pp_log_text(&entry, level, source, process, text, strlen(text));
    return posted(pp_event_thread_post_log(&entry), "log");
}

PP_EXPORT pp_status_t pp_test_log_with_flags(int32_t level, uint32_t source, uint64_t process,
                                             uint32_t flags, uint64_t dropped, const char *text) {
    pp_error_clear();
    if (text == NULL || level < PP_LOG_DEBUG || level > PP_LOG_ERROR ||
        source > PP_LOG_SOURCE_GUEST_ERRORS ||
        (flags & ~((uint32_t)PP_LOG_FLAG_CONTINUATION | (uint32_t)PP_LOG_FLAG_DROPPED)) != 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_log_with_flags needs a text, a known "
                                                   "level, a known source and known flags.");
    }
    pp_log_entry_t entry;
    pp_log_text(&entry, level, source, process, text, strlen(text));
    entry.flags = flags;
    entry.dropped = dropped;
    return posted(pp_event_thread_post_log(&entry), "log");
}

PP_EXPORT pp_status_t pp_test_duplicate_text(const char *text, char **copy) {
    pp_error_clear();
    if (text == NULL || copy == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_duplicate_text needs a text and an "
                                                   "output.");
    }
    const size_t size = strlen(text) + 1U;
    char *duplicate = malloc(size);
    if (duplicate == NULL) {
        return pp_error_set(PP_E_OUT_OF_MEMORY, "The host could not allocate the copy.");
    }
    memcpy(duplicate, text, size);
    *copy = duplicate;
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_signals_check_installed(int32_t *replaced_signal) {
    pp_error_clear();
    return pp_signals_check_installed(replaced_signal);
}

PP_EXPORT pp_status_t pp_test_signals_check_ownership(int32_t *comparison) {
    pp_error_clear();
    return pp_signals_check_ownership(comparison);
}

PP_EXPORT pp_status_t pp_test_signals_startup_facts(uint32_t *facts) {
    pp_error_clear();
    if (facts == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_signals_startup_facts needs a place "
                                                   "for the facts.");
    }
    *facts = pp_signals_startup_facts();
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_jit_set_ready(uint8_t ready) {
    pp_error_clear();
    if (ready > 1U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_jit_set_ready needs 0 or 1.");
    }
    pp_jit_state_set_ready_for_tests(ready == 1U);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_jit_layout_probe(uint32_t probe, uint32_t *outcome, int64_t *detail) {
    pp_error_clear();
    return pp_jit_layout_probe(probe, outcome, detail);
}

PP_EXPORT pp_status_t pp_test_jit_self_test(uint32_t *outcome, int64_t *detail, uint32_t *regions) {
    pp_error_clear();
    return pp_jit_self_test(outcome, detail, regions);
}

PP_EXPORT pp_status_t pp_test_jit_set_layout_plan(uint32_t plan) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_test_jit_set_layout_plan");
    if (status != PP_OK) {
        return status;
    }
    if (plan > PP_TEST_JIT_PLAN_IMAGES2) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_jit_set_layout_plan takes a plan from 0 to 3.");
    }
    if (!pp_jit_provider_set_plan(plan)) {
        return pp_error_set(PP_E_JIT_STATE,
                            "The layout plan cannot change once the JIT pool was requested.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_jit_layout_suite(uint32_t probe, char *text, uint32_t text_size) {
    pp_error_clear();
    if (text == NULL || text_size < 64U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_jit_layout_suite needs a text of at least 64 bytes.");
    }
    return pp_jit_layout_suite(probe, text, (size_t)text_size);
}

PP_EXPORT pp_status_t pp_test_log_address_map(uint64_t limit, uint64_t *free_bytes,
                                              uint64_t *other_executable_pages) {
    pp_error_clear();
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "pp_test_log_address_map needs a running host: call pp_init first.");
    }
    pp_address_map_t map;
    if (!pp_address_map_walk(limit, true, &map)) {
        return pp_error_set(PP_E_SYSTEM, "The system refused the walk of the address map.");
    }
    if (free_bytes != NULL) {
        *free_bytes = map.free_below_limit;
    }
    if (other_executable_pages != NULL) {
        *other_executable_pages = map.exec_pages_other;
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_scan_regions(pp_test_region_scan_t *result,
                                           pp_test_region_range_t *ranges, uint32_t capacity) {
    pp_error_clear();
    if (result == NULL || result->struct_size < sizeof(pp_test_region_scan_t) ||
        (ranges == NULL && capacity != 0U)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_scan_regions needs its result with the full struct_size, and "
                            "an array when the capacity is above 0.");
    }
    if (!pp_region_scan_walk(result, ranges, capacity)) {
        return pp_error_set(PP_E_SYSTEM, "The system refused the walk of the regions.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_record_present(uint64_t time_ns) {
    pp_error_clear();
    pp_frames_record(time_ns);
    return PP_OK;
}

// The stand-in consumer of the input queue: a wake function that does nothing, so that the queue
// keeps events as it does for the fork's driver. The mutex belongs to the test builds: it makes
// install and removal one step, and keeps them and the readers apart.
static struct {
    pthread_mutex_t mutex;
    bool installed;
} s_test_input = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
};

static void ignore_input_wake(void *user_data) { (void)user_data; }

static pp_status_t check_input_export(const char *function) {
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED, "%s needs a running host: call pp_init first.",
                            function);
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_input_consume(uint8_t on) {
    pp_error_clear();
    pp_status_t status = check_input_export("pp_test_input_consume");
    if (status != PP_OK) {
        return status;
    }
    if (on > 1U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_test_input_consume needs 0 or 1, not %u.",
                            (unsigned)on);
    }
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY,
                            "pp_test_input_consume needs no Wine session: the session's driver is "
                            "the consumer then.");
    }
    (void)pthread_mutex_lock(&s_test_input.mutex);
    bool want = false;
    if (on != 0U) {
        want = true;
    }
    if (want != s_test_input.installed) {
        pp_input_wake_t wake = NULL;
        if (on != 0U) {
            wake = ignore_input_wake;
        }
        status = pp_input_set_wake(wake, NULL);
        if (status == PP_OK) {
            s_test_input.installed = want;
        } else {
            status = pp_error_set(status, "The input queue's wake function could not change.");
        }
    }
    (void)pthread_mutex_unlock(&s_test_input.mutex);
    return status;
}

PP_EXPORT pp_status_t pp_test_input_read(pp_input_event_t *events, uint32_t capacity,
                                         uint32_t *count, uint32_t *lost) {
    pp_error_clear();
    const pp_status_t status = check_input_export("pp_test_input_read");
    if (status != PP_OK) {
        return status;
    }
    if (count == NULL || lost == NULL || (events == NULL && capacity > 0U)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_input_read needs count and lost, and an array for a "
                            "capacity.");
    }
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY,
                            "pp_test_input_read needs no Wine session: the session's driver "
                            "drains the queue.");
    }
    (void)pthread_mutex_lock(&s_test_input.mutex);
    *count = pp_input_drain(events, capacity, lost);
    (void)pthread_mutex_unlock(&s_test_input.mutex);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_input_read_gamepad(uint32_t slot, uint32_t *packet,
                                                 pp_input_event_t *state) {
    pp_error_clear();
    const pp_status_t status = check_input_export("pp_test_input_read_gamepad");
    if (status != PP_OK) {
        return status;
    }
    if (slot >= (uint32_t)PP_INPUT_GAMEPAD_SLOTS || packet == NULL || state == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_input_read_gamepad needs a slot from 0 to 3, a packet and a "
                            "state.");
    }
    pp_gamepad_state_t pad;
    pp_input_read_gamepad(slot, &pad);
    memset(state, 0, sizeof *state);
    state->struct_size = (uint32_t)sizeof *state;
    state->kind = (uint32_t)PP_INPUT_GAMEPAD;
    state->id = slot;
    state->code = pad.buttons;
    state->state = pad.connected;
    state->x = pad.left_x;
    state->y = pad.left_y;
    state->right_x = pad.right_x;
    state->right_y = pad.right_y;
    state->left_trigger = pad.left_trigger;
    state->right_trigger = pad.right_trigger;
    *packet = pad.packet;
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_steam_take_token(uint8_t *buffer, uint32_t capacity, uint32_t *size) {
    pp_error_clear();
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "pp_test_steam_take_token needs a running host: call pp_init first.");
    }
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY,
                            "pp_test_steam_take_token needs no Wine session: the session's Dock "
                            "host takes the token.");
    }
    if (pp_steam_token_take((char *)buffer, capacity, size) != PP_WINE_OK) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_steam_take_token needs a size and a buffer that the token "
                            "fits.");
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_steam_token_is_zeroed(uint8_t *zeroed) {
    pp_error_clear();
    if (zeroed == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_steam_token_is_zeroed needs an output.");
    }
    *zeroed = pp_steam_token_storage_is_zero() ? 1U : 0U;
    return PP_OK;
}

PP_EXPORT pp_status_t pp_test_vulkan_probe(const char *library, const char *messages, uint32_t row,
                                           uint32_t flags, char *text, uint32_t text_size) {
    pp_error_clear();
    const int result =
        text_size < 64U ? PP_PROBE_INVALID
                        : pp_vulkan_probe(library, messages, row, flags, text, (size_t)text_size);
    if (result == PP_PROBE_BUSY) {
        return pp_error_set(PP_E_BUSY, "pp_test_vulkan_probe runs one row at a time.");
    }
    if (result != PP_PROBE_DONE) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_test_vulkan_probe needs a row, a text of at least 64 bytes and, "
                            "from K0 on, a library.");
    }
    return PP_OK;
}
