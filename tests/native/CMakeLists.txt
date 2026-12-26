# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# The CTest suite of the native host (C-0011 section 1). src/native/CMakeLists.txt adds this
# folder when PANEPORT_TESTS is on, as the asan-ubsan and tsan presets set it.

# One test program per small stage. Each case runs in a process of its own, because pp_init
# runs once per process, and CTest names it <program>.<case>. A program links the test build
# of the host, or the host that LIBRARY names. A case that cannot run in one of the builds
# says so in the first line of its output, which starts with "Skipped: ", and CTest reports it
# as skipped rather than passed. SOURCES names more sources of a program, such as an Objective-C file.
function(paneport_native_test name)
    cmake_parse_arguments(PARSE_ARGV 1 TEST "" "LIBRARY" "CASES;SOURCES")
    if(NOT TEST_LIBRARY)
        set(TEST_LIBRARY paneport_host)
    endif()
    add_executable(${name} ${name}.c ${TEST_SOURCES})
    target_link_libraries(${name} PRIVATE ${TEST_LIBRARY})
    target_include_directories(${name} PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}"
        "${PANEPORT_REPOSITORY_ROOT}/src/native/host")
    foreach(test_case IN LISTS TEST_CASES)
        add_test(NAME ${name}.${test_case} COMMAND ${name} ${test_case})
        set_tests_properties(${name}.${test_case} PROPERTIES
            TIMEOUT 300
            SKIP_REGULAR_EXPRESSION "^Skipped: ")
    endforeach()
endfunction()

paneport_native_test(test_status CASES
    abi_version last_error_per_thread free_host_memory device_model)
paneport_native_test(test_event_queue CASES
    full_queue_refuses many_producers)
paneport_native_test(test_event_thread CASES
    lines_before_an_event_arrive_first event_after_a_line_does_not_wait
    event_during_a_flood_arrives_soon
    no_event_dropped_during_a_flood held_producer_keeps_the_order held_producer_holds_an_event_once
    events_reach_event_thread none_after_shutdown post_in_progress_is_delivered
    event_overflow_logged_once second_init_fails wrong_thread replaced_callback_finished)
paneport_native_test(test_log CASES
    lines_whole_and_ordered early_lines_arrive overlong_line_cut overflow_logged_once
    overflow_notice_waits_for_a_callback)
paneport_native_test(test_memory_budget CASES
    limit_is_sum game_mode_level smaller_struct_size invalid_arguments)
# The memory governor (M6.3, docs/design/memory.md section 8): the sampler with a fake clock and
# fake readings, the pressure levels over synthetic series, the formula of the physical memory
# size, and the events and exports with the stubs of the macOS builds.
paneport_native_test(test_memory_sampler CASES
    cadence_follows_the_headroom game_mode_at_the_level peak_is_the_largest
    readings_without_headroom timeline_merges_a_step timeline_keeps_the_newest)
paneport_native_test(test_memory_pressure CASES
    levels_with_hysteresis footprint_series system_level_counts own_warning_changes_nothing
    warning_comes_after_the_reading each_passing_is_warned_of
    late_warning_leaves_the_next_expected second_report_is_the_systems
    limit_drops_in_the_background system_reports_count system_report_lapses
    unknown_headroom_is_safe)
paneport_native_test(test_thermal_limit CASES
    states_have_their_caps invalid_caps_are_refused hotter_counts_at_once
    cooler_counts_after_a_minute
    hovering_keeps_the_limit relaxes_to_the_hottest_of_the_minute clock_may_start_at_zero)
paneport_native_test(test_physical_memory CASES
    follows_the_limit jitter_changes_nothing small_and_unknown_limits
    available_follows_the_footprint)
paneport_native_test(test_memory_tier CASES
    file_is_unlinked commits_read_back_and_free partial_unmap_splits_commits
    unmap_frees_blocks released_pages_fault_to_the_guest refusals commits_from_many_threads
    exports_open_read_and_close canary_reads_back canary_refusals)
paneport_native_test(test_governor CASES
    events_reach_the_event_thread thread_samples_by_itself thermal_and_system_events
    own_limit_raises_no_event reports_and_readings_in_any_order
    status_reports_the_readings timeline_follows_struct_size invalid_arguments
    no_events_after_shutdown no_size_without_headroom heat_limits_the_frame_rate
    limit_ends_with_the_governor)
# The present times behind the performance HUD (M6.5, docs/design/session-flow.md section 6).
paneport_native_test(test_frames CASES
    empty_ring cursor_reads_each_present_once old_presents_are_overwritten
    recorded_presents_take_the_clock invalid_arguments full_width_times_read_back
    lapped_writer_does_not_clobber writer_lapped_twice_does_not_clobber
    unpublished_present_is_skipped_once_lapped pending_present_waits_for_its_writer
    older_writer_publishes_before_the_newer concurrent_writes_and_reads
    cap_refuses_too_much pacer_keeps_the_beat pacer_starts_anew_after_a_pause
    pacer_follows_a_new_cap pacer_lines_up_several_threads cap_spaces_the_presents
    report_does_not_wait_for_the_cap thread_may_end_in_the_wait
    cap_is_shared_by_threads own_cap_goes_before_the_heat_cap)
# The input group (M6.1, docs/design/input.md section 3): validation, the queue with its producers,
# overflow and wake-ups, and the gamepad slots under concurrent writers.
paneport_native_test(test_input CASES
    invalid_arguments one_invalid_event_takes_none events_pass_through_intact
    producers_arrive_once_in_order overflow_is_counted_and_reported wake_goes_out_once_per_drain
    wake_leaves_no_event_unseen discarded_without_a_consumer
    set_wake_replaces_and_refuses_inside gamepad_packet_changes_only_on_change
    gamepad_reads_are_never_torn shutdown_leaves_a_clean_state
    motion_is_summed_in_a_filling_queue summed_motion_adds_up_under_contention
    test_exports_stand_in_for_the_driver
    bridge_events_arrive_through_the_same_members bridge_wake_goes_out_once_until_a_drain
    bridge_refuses_bad_arguments bridge_refuses_the_handler_inside_itself
    bridge_reads_gamepad_slots)
target_compile_definitions(test_input PRIVATE "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_input fake_wine_fork)
paneport_native_test(test_crash_record CASES
    encode_layout message_cut written_in_signal_handler test_record_flag)
# The redaction of paths in the text that an abort's crash record keeps (src/native/host/redact.h).
paneport_native_test(test_redact CASES
    no_separator_is_copied unix_path_loses_its_directories path_with_spaces_loses_all_of_it
    backslash_path_loses_its_directories url_loses_its_host_and_directories
    two_paths_lose_everything_between separator_at_the_end_leaves_the_head
    cut_keeps_whole_characters)

# The signal dispatcher (M2.2, docs/design/signals.md section 10). A case that ends by a signal
# runs that part in a child process of its own program, and checks how the child ended and the
# crash record it left.
paneport_native_test(test_signal_chain CASES
    every_signal_reaches_runtime_once plain_handler_gets_signal ignored_sent_signal_returns
    ignored_with_siginfo_returns first_page_fault_needs_no_record default_action_ends_with_record
    runtime_declined_fault_ends_with_record crash_path_illegal_keeps_record
    crash_path_managed_fault_keeps_record ignored_breakpoint_ends_with_record
    simulated_overflow_ends_with_record main_thread_overflow_ends_with_record
    main_thread_overflow_reaches_runtime busy_writer_keeps_first_record
    stuck_writer_wait_is_bounded abort_to_last_resort_ends_with_record
    abort_default_action_ends_with_record abort_without_chain_keeps_first_record
    abort_names_the_fatal_text abort_ignores_text_of_another_thread
    abort_keeps_the_end_of_a_long_text segv_default_action_keeps_message
    segv_last_resort_keeps_message)
paneport_native_test(test_signal_routing CASES
    routes_hold_while_writers_change pool_fault_goes_to_probe_only_in_probe_mode
    pool_counts_by_program_counter mark_ends_with_its_thread tables_refuse_when_full
    marked_thread_table_full)
paneport_native_test(test_signal_guest CASES
    handler_sees_only_guest_faults guest_faults_reach_the_trail declined_fault_ends_with_record
    fault_without_handler_ends_with_record declined_abort_ends_with_record
    removal_waits_for_handler marked_thread_overflow_ends_with_record
    guest_handler_fault_ends_with_record probe_handler_fault_ends_with_record)
paneport_native_test(test_thread_control CASES
    register_change_seen_after_resume ended_thread_fails destroyed_request_fails_as_ended
    suspending_itself_refused)
paneport_native_test(test_signal_installed CASES
    passes_after_init fails_naming_replaced_signal fails_before_init stacks_follow_marks
    release_takes_stack_away uninstall_takes_stack_away last_resort_installed_at_load
    last_resort_only_where_default racing_install_keeps_newer_action)
# The ownership check of test builds and the check of the managed callbacks' thread (S10.1.3,
# C-0005 section 4 as proposed for 1.5), and the dispatcher's rules on CoreCLR, which the second
# program gets by exporting a stand-in for coreclr_initialize.
paneport_native_test(test_signal_ownership CASES
    fails_before_init passes_after_init fails_when_a_fault_signal_is_replaced
    fails_when_sigusr1_is_replaced fails_when_sigusr1_gains_a_handler
    fails_when_only_the_flags_change fails_when_sigterm_changes fails_when_sigpipe_changes
    sigpipe_may_stay_default_on_mono sigint_and_sigquit_are_compared_on_ios_only
    facts_show_the_start fails_when_the_thread_port_changes fails_when_a_task_port_changes
    thread_port_found_by_init_is_kept ended_init_thread_leaves_nothing_to_compare
    port_death_during_a_read_counts_as_ended
    event_callback_off_the_event_thread_ends_the_app
    log_callback_off_the_event_thread_ends_the_app)
paneport_native_test(test_signal_runtime CASES
    detected_as_coreclr record_first_without_the_constructor_handler
    no_record_first_with_the_constructor_handler the_flag_decides_not_the_address
    sigpipe_must_be_ignored sigpipe_ignored_passes)
paneport_native_test(test_signal_harness CASES
    runs_sixty_seconds start_refused_before_init start_checks_its_conditions
    short_structs_follow_struct_size)

# The JIT provider (M3.1, docs/design/jit.md section 10). The provider's cases use the fake
# platform of jit_test_support.h or the macOS backend's simulated broker, and the regions of
# the macOS backend.
paneport_native_test(test_jit_machine CASES
    transitions_in_order broker_left_before_request foreign_debuggers pool_timeout
    detach_timeout debugger_lost probe_failure failed_is_terminal request_only_when_attached
    memory_limit_fails pool_sizes image_region_is_whole names)
paneport_native_test(test_jit_flags CASES
    decodes_both_flags system_reader_without_debugger broker_after_enabler
    debugger_before_enabler_is_foreign debugger_without_enabler_is_foreign
    refused_enabler_makes_debugger_foreign waits_for_cs_debugged foreground_reads_again
    calls_are_checked)
paneport_native_test(test_jit_mapping CASES
    alias_is_coherent no_view_is_writable_and_executable writable_executable_is_found
    commands_per_region written_pages_are_counted pool_of_a_title
    image_region_is_whole_for_a_remainder image_region_is_whole_under_a_limit
    two_image_regions_are_kept two_image_regions_are_whole two_image_regions_leave_a_code_region
    pool_limited_to_an_eighth below_the_minimum_fails region_refused_fails debugger_lost_fails
    view_may_keep_its_maximum image_region_pages_change_in_place)
paneport_native_test(test_address_map CASES
    writable_executable_pages_are_counted writable_maximum_of_a_pool_view_is_counted
    kept_view_pages_are_counted_apart other_runs_are_kept walk_finds_a_writable_executable_page
    logged_walk_waits_for_room exe_range_leaves_room_for_the_pool)
# The scan for writable and executable mappings (L5, S5.0.1): the decision about one region, the
# export against a clean process, a planted mapping and a capacity below the count.
paneport_native_test(test_region_scan CASES
    finding_by_current_protection the_count_goes_on_past_the_capacity
    clean_process_has_no_finding planted_mapping_is_reported
    small_capacity_counts_all arguments_are_checked)
paneport_native_test(test_jit_probe CASES
    probed_offsets healthy_pool_passes fault_on_first_page fault_on_last_page
    fault_on_interval_page fault_off_the_probed_pages routine_of_another_page_fails
    routine_of_another_region_fails handler_takes_only_its_window fault_on_the_alias
    provider_fails_on_a_planted_fault)
paneport_native_test(test_jit_self_test CASES
    routine_words refused_before_ready passes_in_every_region runs_twice
    view_without_access_is_named alias_that_is_read_only_is_named
    view_that_is_not_executable_is_named view_without_routine_faults
    routine_of_another_region_fails)
paneport_native_test(test_jit_layout_suite CASES
    product_plan_keeps_the_image_region small_plan_reaches_ready
    suite_plan_answers_every_probe
    session_refuses_a_diagnostic_launch images2_plan_is_not_diagnostic plan_is_checked_and_fixed
    probes_are_checked helpers_report_a_fault)
paneport_native_test(test_jit_provider CASES
    simulated_broker_reaches_ready event_on_every_change pool_timeout_fails detach_timeout_fails
    ready_refuses_another_request failed_refuses_everything enabler_taken_back_is_reported
    commands_after_shutdown nothing_kept_after_shutdown shutdown_between_commands
    shutdown_stops_the_supervisor)
# The records of a session's processes (S8.1.4), without a host.
paneport_native_test(test_process_table CASES
    handles_count_up records_are_taken_again_oldest_first full_table_refuses
    launched_program_keeps_its_record open_processes_come_in_order
    starting_ones_count_for_their_parent)
# The session and process groups (M4.3), against a fake of the Wine fork's Unix library that the
# host loads from a runtime folder, as it loads the fork, and the splitter of a program's output.
add_library(fake_wine_fork MODULE fake_wine_fork.c)
target_include_directories(fake_wine_fork PRIVATE
    "${CMAKE_CURRENT_SOURCE_DIR}"
    "${PANEPORT_REPOSITORY_ROOT}/src/native/include")
# The fork's entry header is a system header, as for the host (C-0010 section 3).
target_include_directories(fake_wine_fork SYSTEM PRIVATE "${PANEPORT_WINE_ENTRY_INCLUDE}")
target_link_libraries(fake_wine_fork PRIVATE Threads::Threads)
paneport_native_test(test_session CASES
    start_needs_host_and_jit fork_receives_the_bridge events_arrive_on_event_thread
    output_lines_arrive_before_the_exit second_session_refused replaced_handler_fails_session
    launch_check_fails_the_session launch_check_fails_a_quick_program
    started_hook_runs_before_check runtime_refusal_fails_session
    launch_needs_a_session terminate_sets_the_exit_code get_state_asks_the_fork
    stop_ends_a_running_process stop_during_a_launch stop_counts_an_unreported_end
    stop_wakes_a_reader_without_an_end failed_start_is_reported launch_refusal_is_reported
    working_folder_is_the_install_folder working_folder_takes_both_slashes
    working_folder_follows_a_link_inside working_folder_is_checked
    refusal_overrides_a_reported_exit refusal_overrides_a_reported_exit_captured
    shutdown_refused_while_a_launch_runs stop_waits_for_a_launch_in_the_runtime
    quick_program_still_started a_flood_of_lines_loses_none exit_waits_for_the_last_line
    four_threads_at_most stopping_session_gets_no_thread unfinished_start_fails_the_launch
    late_start_check_ends_the_process other_process_changes_nothing
    start_accepts_the_providers_ready_state
    session_fixes_the_memory_it_reports fork_reads_the_memory_it_reports
    fork_reports_presents_into_the_ring
    fork_receives_the_pools_regions fork_receives_no_region_without_a_pool
    shutdown_refused_while_a_session_runs shutdown_collects_a_session_that_ended
    load_failure_counts_as_run configuration_checks session_sets_the_template_user
    session_keeps_the_callers_other_variables session_keeps_the_callers_user
    session_sets_the_shader_cache session_turns_the_shader_cache_off
    session_takes_the_older_struct session_replaces_shader_variables
    session_drops_the_callers_shader_variables session_refuses_a_bad_shader_cache_folder
    install_layout_names_no_folder architecture_reaches_the_runtime
    framework_layout_names_the_folders runtime_folder_may_end_in_slashes
    threads_get_their_classes
    wrong_thread)
target_compile_definitions(test_session PRIVATE "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_session fake_wine_fork)
# A session whose programs start other programs (S8.1.4), against the same fake.
paneport_native_test(test_processes CASES
    child_has_a_handle_and_a_parent events_carry_the_role child_that_never_starts
    needless_reports_change_nothing
    state_of_a_child_asks_the_fork terminate_reaches_a_child terminate_meets_an_end
    terminate_asks_again terminate_gives_up full_table_refuses
    launched_program_stays_known
    launcher_waits_for_a_starting_child launcher_waits_for_a_failing_child
    launcher_ends_before_its_child first_child_after_the_launchers_end stop_ends_every_process
    stop_counts_unreported_ends own_end_waits_for_nothing left_behind_processes_are_counted
    no_process_once_the_stop_began
    begun_end_needs_no_stop begun_end_of_one_program begun_end_waits_for_no_report
    dock_host_gets_its_time stop_alone_waits_for_the_dock_host stop_after_a_begun_end_waits
    begin_stop_outside_a_running_session begin_stop_during_the_start begin_stop_during_a_launch
    many_threads_end_the_session
    policy_reaches_the_fork older_structs_have_no_policy members_count_one_by_one
    shares_are_checked policy_is_checked empty_lists_need_no_folder
    guest_calls_hold_off_interruptions child_start_is_not_checked many_threads_start_processes)
target_compile_definitions(test_processes PRIVATE
    "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_processes fake_wine_fork)
# The display group (M5.1, S5.1.5): the first two cases run against the fake fork above, which
# receives the bridge at the session's start, and the others call the bridge's two display
# functions directly.
paneport_native_test(test_display CASES
    changes_reach_the_fork_in_order handler_stays_after_the_session another_thread_is_refused
    refused_without_a_host invalid_arguments_change_nothing
    pixels_and_limits busy_and_no_display
    display_is_readable_inside_the_handler layer_stays_until_the_driver_has_loaded
    removing_the_handler_waits shutdown_detaches
    shutdown_without_a_layer_calls_nothing)
target_compile_definitions(test_display PRIVATE "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_display fake_wine_fork)
# The audio group (M6.2, S6.2.2): the first two cases run against the fake fork above, and the
# others call the bridge's two audio functions directly with a fake output.
paneport_native_test(test_audio CASES
    changes_reach_the_fork handler_stays_after_the_session output_stops_and_restarts
    refused_calls_change_nothing removing_the_handler_waits)
target_compile_definitions(test_audio PRIVATE "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_audio fake_wine_fork)
# The Steam token on its way to the Dock host (S8.2.4): taken once, and zeroed whenever the host is
# done with it. The session cases run against the fake fork.
paneport_native_test(test_steam_token CASES
    taken_once replace_and_clear_wipe bounds small_buffer_leaves_the_token shutdown_wipes
    test_export_takes set_and_take_race fork_takes_the_token stop_wipes own_end_wipes
    failed_start_wipes refused_start_wipes refused_start_leaves_a_begun_session_its_token
    token_set_again_after_a_refused_start
    running_session_clears_but_takes_none set_and_start_race nothing_tells_of_the_token)
target_compile_definitions(test_steam_token PRIVATE
    "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_steam_token fake_wine_fork)
# The host's hold on the uncaught-exception handler (L4, C-0005 section 4 as accepted for 1.6): a
# thread without a mark reaches the handler that the host found, once, whether or not it calls the
# host's back; a guest or translator thread never does, loses its mark and ends the app by abort()
# with the exception's name as the record's message; and pp_session_start sets the host's handler
# again after another replaced it. An exception that nothing catches ends the process, so each
# case runs the raising part in a child process, as the signal tests do; the Objective-C side is
# uncaught_guard_support.m, compiled with ARC. The session cases run against the fake fork.
paneport_native_test(test_uncaught_guard SOURCES uncaught_guard_support.m CASES
    unmarked_thread_reaches_the_found_handler no_found_handler_returns_at_once
    calling_back_handler_runs_once guest_thread_ends_the_app translator_thread_ends_the_app
    long_name_is_cut overlong_name_is_cut session_start_repairs_a_replaced_handler
    session_start_leaves_its_handler_alone current_mark_follows_the_mark
    init_sets_the_hosts_handler)
set_source_files_properties(uncaught_guard_support.m PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
target_compile_definitions(test_uncaught_guard PRIVATE
    "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_uncaught_guard fake_wine_fork)
paneport_native_test(test_guest_output CASES
    every_chunking_gives_the_same_lines piece_ends_at_a_character carriage_returns
    empty_lines_and_the_end a_flush_hands_out_the_beginning_of_a_line
    wake_ends_a_reader_whose_pipes_stay_open a_drain_takes_what_the_pipes_hold
    a_drain_at_the_end_is_reported_first
    woken_reader_takes_at_most_64_kib a_drain_takes_at_most_64_kib nul_bytes_become_replacements
    a_long_line_splits_into_marked_pieces long_line_pieces_reach_the_callback_marked
    a_burst_reports_the_dropped_lines normal_output_loses_nothing)
# The fault trail of test builds: the record of the first faults that reach the guest fault handler,
# the texts and the table of regions of its log lines, and the report of a process's end. The planted
# faults that the dispatcher records are a case of test_signal_guest.
paneport_native_test(test_fault_trail CASES
    first_eight_are_kept concurrent_faults_keep_eight_whole_entries
    names_of_signals_routes_and_marks regions_place_addresses the_table_counts_what_it_refuses
    pool_region_lines counts_lines entry_lines the_longest_entry_line_fits
    report_logs_counts_and_faults image_extent_holds_its_own_code)
# The capture of descriptor 2, without a bound and with one, run in a forked child so that the runner
# keeps its own stderr.
paneport_native_test(test_stderr_capture CASES
    lines_become_runtime_warnings a_second_start_changes_nothing
    a_flood_never_blocks_the_writer long_lines_and_nul_bytes the_stop_gives_descriptor_2_back
    a_stray_copy_is_not_read_after_the_stop a_closed_descriptor_2_is_closed_again
    stops_from_many_threads_end_the_capture_once a_bound_keeps_the_first_and_the_last_lines
    a_bound_leaves_nothing_out_below_it)

# The classes of service of the host's thread roles (M6.6, S6.6.4): the table, the class that a
# thread gets, and the one line that each role logs. The session test's last case checks the
# wiring against the fake fork. The last three cases show what a Mach policy does to a class, which
# the Wine fork relies on.
paneport_native_test(test_thread_qos CASES
    table_gives_each_role_its_class apply_gives_the_calling_thread_its_class
    apply_logs_each_role_once apply_says_a_refused_line_again
    an_importance_stands_for_its_class a_policy_takes_the_class_away a_thread_can_change_its_class)

# The processor times of the process's threads (paneport/threads.h): the group of each thread and
# the walk over planted threads, and the reading of the process's own with the ports that it gives
# back.
paneport_native_test(test_thread_times CASES
    names_and_priorities_pick_the_group planted_list_skips_an_ended_thread
    failed_listing_is_reported entries_follow_struct_size
    only_listed_names_of_marked_threads_cross invalid_arguments real_threads_are_read
    no_port_is_left)

# The main-thread rule of the shipped builds, on the host that src/native/CMakeLists.txt builds
# without the test exports and without PANEPORT_TEST_BUILD.
paneport_native_test(test_main_thread LIBRARY paneport_host_shipped CASES
    main_functions_need_the_main_thread first_init_on_another_thread_fails)

# Every public header, each alone in a C17 source and a C++20 source, and a C++20 source that
# calls the host, so the program fails to link when a header loses its extern "C" guards
# (C-0005 section 5).
file(GLOB PANEPORT_PUBLIC_HEADERS CONFIGURE_DEPENDS
    "${PANEPORT_REPOSITORY_ROOT}/src/native/include/paneport/*.h")
set(header_sources)
foreach(header IN LISTS PANEPORT_PUBLIC_HEADERS)
    get_filename_component(header_name "${header}" NAME_WE)
    foreach(extension IN ITEMS c cpp)
        set(source "${CMAKE_CURRENT_BINARY_DIR}/headers/${header_name}_alone.${extension}")
        file(CONFIGURE OUTPUT "${source}" CONTENT
"// Generated by tests/native/CMakeLists.txt: paneport/${header_name}.h alone.
#include \"paneport/${header_name}.h\"
int paneport_header_${header_name}_${extension}(void);
int paneport_header_${header_name}_${extension}(void) { return 0; }
")
        list(APPEND header_sources "${source}")
    endforeach()
endforeach()
add_executable(test_headers test_headers.c test_headers_linkage.cpp ${header_sources})
target_include_directories(test_headers PRIVATE "${PANEPORT_REPOSITORY_ROOT}/src/native/include")
target_link_libraries(test_headers PRIVATE paneport_host)
add_test(NAME test_headers.c17_and_cxx20 COMMAND test_headers)

# The crash record writer, the signal dispatcher's handler with the thread role it reads, the
# harness's guest fault handler and the JIT probe handler call only async-signal-safe functions
# (docs/design/native-host.md section 8, docs/design/signals.md section 10). The check reads
# a group's objects with nm: <name>.async_signal_safe_calls reads them as the test build
# compiles them, and <name>_shipped.async_signal_safe_calls, for the two groups that ship, as
# paneport_host_shipped compiles them, without PANEPORT_TEST_BUILD, so that code that only the
# shipped builds have, such as their main-thread test, is read too.
if(APPLE)
    set(strip_underscore ON)
else()
    set(strip_underscore OFF)
endif()
function(paneport_signal_safe_check name library group)
    add_test(NAME ${name}.async_signal_safe_calls
        COMMAND "${CMAKE_COMMAND}"
            "-DNM=${CMAKE_NM}"
            "-DOBJECTS=$<TARGET_OBJECTS:${library}>"
            "-DSTRIP_UNDERSCORE=${strip_underscore}"
            "-DSOURCES=${group}"
            -P "${CMAKE_CURRENT_SOURCE_DIR}/check_signal_safe_calls.cmake")
endfunction()
paneport_signal_safe_check(crash_record_writer paneport_host_objects "crash_record_writer.c")
paneport_signal_safe_check(crash_record_writer_shipped paneport_host_shipped
    "crash_record_writer.c")
paneport_signal_safe_check(signal_handler paneport_host_objects "signal_handler.c|thread_role.c")
paneport_signal_safe_check(signal_handler_shipped paneport_host_shipped
    "signal_handler.c|thread_role.c")
paneport_signal_safe_check(signal_harness_handler paneport_host_objects
    "signal_harness_handler.c")
paneport_signal_safe_check(jit_probe_handler paneport_host_objects "jit_probe_handler.c")
paneport_signal_safe_check(jit_probe_handler_shipped paneport_host_shipped "jit_probe_handler.c")

# The session's end of that capture: the host with the capture as it ships, against the fake of the
# Wine fork, in a forked child per case.
paneport_native_test(test_session_stderr LIBRARY paneport_host_capturing CASES
    the_stop_ends_the_capture a_session_that_ends_by_itself_ends_the_capture
    a_failed_start_ends_the_capture a_refused_start_tells_its_reason
    a_crashed_program_tells_its_reason)
target_compile_definitions(test_session_stderr PRIVATE
    "FAKE_FORK_PATH=\"$<TARGET_FILE:fake_wine_fork>\"")
add_dependencies(test_session_stderr fake_wine_fork)
# The scanner for writable and executable mappings (L5, S5.0.1) is for test builds only: the
# shipped build has neither its file, nor an object of it, nor its symbols, and the test build,
# as a control, has all three. The check fails when someone adds the file to the shipped sources.
function(paneport_not_compiled_check name library expect file symbols)
    add_test(NAME ${name}
        COMMAND "${CMAKE_COMMAND}"
            "-DNM=${CMAKE_NM}"
            "-DOBJECTS=$<TARGET_OBJECTS:${library}>"
            "-DTARGET_SOURCES=$<TARGET_PROPERTY:${library},SOURCES>"
            "-DSTRIP_UNDERSCORE=${strip_underscore}"
            "-DFILE=${file}"
            "-DSYMBOLS=${symbols}"
            "-DEXPECT=${expect}"
            -P "${CMAKE_CURRENT_SOURCE_DIR}/check_not_compiled.cmake")
endfunction()
paneport_not_compiled_check(region_scan_shipped.not_compiled paneport_host_shipped ABSENT
    region_scan.c "pp_region_scan_add|pp_region_scan_walk")
paneport_not_compiled_check(region_scan_test_build.compiled paneport_host_objects PRESENT
    region_scan.c "pp_region_scan_add|pp_region_scan_walk")
# The fault trail's report is for test builds too: the shipped framework has neither the files of its
# texts and report, nor their symbols.
paneport_not_compiled_check(fault_report_shipped.not_compiled paneport_host_shipped ABSENT
    fault_report.c "pp_fault_report_log|pp_fault_report_session_started")
paneport_not_compiled_check(fault_report_test_build.compiled paneport_host_objects PRESENT
    fault_report.c "pp_fault_report_log|pp_fault_report_session_started")
paneport_not_compiled_check(fault_text_shipped.not_compiled paneport_host_shipped ABSENT
    fault_text.c "pp_fault_format_entry|pp_fault_describe_address")
paneport_not_compiled_check(fault_text_test_build.compiled paneport_host_objects PRESENT
    fault_text.c "pp_fault_format_entry|pp_fault_describe_address")
# The capture of descriptor 2 ships.
paneport_not_compiled_check(stderr_capture_shipped.compiled paneport_host_shipped PRESENT
    stderr_capture.c "pp_stderr_capture_start|pp_stderr_capture_stop")
