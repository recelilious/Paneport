# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# The runtime harness (docs/design/runtime-macos-harness.md). src/native/CMakeLists.txt adds
# this folder when PANEPORT_HARNESS is on, as the macos-harness preset sets it, and when
# PANEPORT_TESTS is on, as the asan-ubsan and tsan presets set it, which run the CTest cases of
# the harness's own parts.

# Single mode links the native host's test build into the harness (section 5.1).
if(NOT PANEPORT_HOST_FORM STREQUAL "static" OR NOT PANEPORT_TEST_BUILD)
    message(FATAL_ERROR "The harness needs PANEPORT_HOST_FORM=static and PANEPORT_TEST_BUILD=ON.")
endif()

# The harness's parts that need no host: the case files, the expected outputs and their
# comparison, the child process, the prefixes of single mode, the second process of a case and the
# result of its runs.
add_library(paneport_harness_core STATIC
    harness/address_map.c
    harness/audio_capture.c
    harness/case_file.c
    harness/child.c
    harness/code_shares.c
    harness/crash_copy.c
    harness/dxmt_log.c
    harness/event_log.c
    harness/expected.c
    harness/input_script.c
    harness/port_names.c
    harness/prefix.c
    harness/run_result.c
    harness/second_process.c
    harness/shader_cache.c
    harness/volume.c
)
# The host's public headers serve the scripted input, whose events are pp_input_event_t.
target_include_directories(paneport_harness_core PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/harness"
    "${PANEPORT_REPOSITORY_ROOT}/src/native/include")
# The Wine fork's entry header, which src/native/CMakeLists.txt puts into this folder, serves the
# second process of a case. It is a system header, as it is for the host.
target_include_directories(paneport_harness_core SYSTEM PUBLIC "${PANEPORT_WINE_ENTRY_INCLUDE}")

# The layer host of the display cases (S5.1.6): a CAMetalLayer of the harness's own, its readback
# and the threads of its changes, and the waits of the child's main thread, which run the main run
# loop. A library of its own because nothing else of the harness needs these frameworks.
add_library(paneport_layer_host STATIC harness/layer_host.m harness/main_loop.m)
target_include_directories(paneport_layer_host PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/harness")
target_compile_options(paneport_layer_host PRIVATE -fobjc-arc)
target_link_libraries(paneport_layer_host PUBLIC "-framework CoreFoundation"
    "-framework CoreGraphics" "-framework Foundation" "-framework Metal" "-framework QuartzCore")

# The fork and exec trap of single mode (S4.3.9, section 5.2), a library of its own: dyld applies
# the interposing of an image that it loads at launch to every image that it binds, except that
# image itself. It is built without the sanitizers, whose runtimes interpose some of the same
# calls, posix_spawn among them; with two interposers of a call, dyld hands the call to one of
# them first, so the trap's test would not see it.
add_library(paneport_trap SHARED trap/trap.c trap/trap_darwin.c)
target_include_directories(paneport_trap PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/trap")
if(PANEPORT_SANITIZERS)
    target_compile_options(paneport_trap PRIVATE -fno-sanitize=all)
    target_link_options(paneport_trap PRIVATE -fno-sanitize=all)
endif()

# The harness, which in single mode is the process's main executable and runs Wine's code. It is
# linked with the SDK that builds it, as an app is, so macOS zeroes x18 on every return to user
# mode, as iOS does: the forks keep the TEB pointer in the thread's TSD, and a use of x18 that
# is left in a PE module or in generated code fails the cases (runtime-ios.md section 6). The
# test presets build it only to compile and analyze it.
add_executable(paneport_harness harness/main.c harness/single_child.c)
target_link_libraries(paneport_harness PRIVATE paneport_harness_core paneport_layer_host
    paneport_host paneport_trap)

if(PANEPORT_TESTS)
    # One test program per part, with one CTest case per check, as in tests/native, whose
    # assertion header the programs share. A program links the harness's parts, or the library
    # that LIBRARY names.
    function(paneport_harness_test name)
        cmake_parse_arguments(PARSE_ARGV 1 TEST "" "LIBRARY" "CASES")
        if(NOT TEST_LIBRARY)
            set(TEST_LIBRARY paneport_harness_core)
        endif()
        add_executable(${name} unit/${name}.c)
        target_link_libraries(${name} PRIVATE ${TEST_LIBRARY})
        target_include_directories(${name} PRIVATE "${PANEPORT_REPOSITORY_ROOT}/tests/native")
        foreach(test_case IN LISTS TEST_CASES)
            add_test(NAME ${name}.${test_case} COMMAND ${name} ${test_case})
            set_tests_properties(${name}.${test_case} PROPERTIES TIMEOUT 120)
        endforeach()
    endfunction()

    paneport_harness_test(test_audio_capture CASES
        pattern tone pauses streams_and_bad_data streams_of_children)
    paneport_harness_test(test_case_file CASES
        valid_case environment_and_runs environment_and_runs_refused environment_of_the_runs
        inherited_environment session_cases session_cases_refused arguments_are_optional
        displays images_and_shader_cache images_and_shader_cache_refused drawable_member
        ends_itself program_folder working_folder present_count
        frame_rate_cap frame_rate_cap_follows_dxmt_config memory_members memory_members_refused
        case_sensitive_volume audio_member input_member image_regions_member device_like
        architecture_member taken_member
        keep_prefix_member steam_token_member
        error_contains_member modes_member modes_refused
        dead_names_member dead_names_refused
        graphics_checks_member expected_later_member exit_code_status_member
        unhandled_exception_member
        children_member children_refused blocked_programs_member helper_programs_member
        launch_as_member launch_refused_member
        session_end_members session_end_members_refused dock_host
        companions_member companions_architecture_member companions_refused
        second_process_member second_process_refused
        missing_or_repeated_member unknown_member
        wrong_type_or_range file_names_only malformed error_names_the_line)
    paneport_harness_test(test_dxmt_log CASES
        names_and_entry folder_is_made_clean line_is_found line_is_missing log_is_missing
        scaler_is_named)
    paneport_harness_test(test_event_log CASES
        whole_run_passes run_without_children wrong_processes_refused wrong_session_end_refused
        left_behind_counted wrong_counts_refused range_of_children helpers_counted
        wrong_roles_refused dock_host_named refused_launch)
    paneport_harness_test(test_expected CASES
        literal_and_pattern_lines carriage_returns pattern_matches_whole_line
        literal_is_not_a_pattern first_difference_named missing_lines extra_lines
        control_characters_quoted bad_expected_files crossed_parentheses_refused unhandled_reported
        missing_function_reported_once unhandled_reported_again
        lock_check_reported info_lines_ignored errors_contain graphics_error_reported)
    paneport_harness_test(test_child CASES
        output_and_exit_code input_is_empty directory_is_used timeout_ends_the_group
        signal_reported output_cut_at_the_limit errors_keep_their_tail errors_cut_on_the_last_read
        leftover_does_not_hold missing_program)
    paneport_harness_test(test_code_shares CASES
        program_alone helpers_are_small child_of_title_is_medium dock_host_first_program_is_large
        dock_host_passes_over_a_failed_start dock_host_whose_program_never_started
        smaller_share_is_counted process_that_never_started left_behind_not_judged
        launches_are_large lines_of_a_full_pool missing_line_refused unreadable_lines_refused
        other_lines_ignored)
    paneport_harness_test(test_crash_copy CASES
        record_kept_with_run_number summary_decoded summary_without_first_fault summary_of_version_1
        summary_of_mismatched_version stale_record_cleared no_record_no_file
        odd_sized_record_kept)
    paneport_harness_test(test_input_script CASES
        script_is_well_formed pads_follow_the_program lines_match_expected_output
        text_is_well_formed loss_drops_the_releases loss_needs_a_full_queue
        smoke_is_well_formed smoke_follows_the_program smoke_matches_expected_output
        smoke_case_matches_script
        gaming_is_well_formed gaming_follows_the_program gaming_matches_expected_output
        direct_is_well_formed direct_follows_the_program joysticks_follow_the_program
        direct_matches_expected_output
        window_is_well_formed window_follows_the_picture window_cases_match_script
        screen_sizes_is_well_formed screen_sizes_follows_the_picture
        screen_sizes_cases_match_script
        drain_follows_the_program drain_matches_expected_output drain_case_matches_script
        drain_moves_stay_on_the_monitor
        log_waits_for_lines log_names_a_wrong_line log_times_out_and_cancels
        log_wait_hands_time_to_idle log_keeps_what_it_can
        log_takes_lines_that_came_with_the_end
        close_is_well_formed close_matches_expected_output close_cases_match_script
        gamecheck_is_well_formed gamecheck_presses_every_key gamecheck_matches_expected_output
        product_matches_expected_output gamecheck_cases_match_script
        latency_summary)
    target_compile_definitions(test_input_script PRIVATE
        "PP_REPOSITORY_ROOT=\"${PANEPORT_REPOSITORY_ROOT}\"")
    paneport_harness_test(test_files CASES cases_are_valid expected_outputs_are_valid
        uncached_cases_pair_with_cached)
    target_compile_definitions(test_files PRIVATE
        "PP_REPOSITORY_ROOT=\"${PANEPORT_REPOSITORY_ROOT}\"")
    paneport_harness_test(test_prefix CASES
        copy_keeps_the_tree copy_ignores_the_umask copy_needs_a_folder copy_needs_a_new_target
        copy_names_what_it_cannot_read remove_takes_everything
        remove_takes_links_and_missing_folders remove_names_what_it_cannot_read)
    paneport_harness_test(test_port_names CASES kept_rights_are_counted given_back_rights_are_not)
    paneport_harness_test(test_shader_cache CASES make_and_remove libraries_are_found changes_are_named)
    paneport_harness_test(test_volume CASES
        volume_is_made_and_removed volume_refused_when_not_case_sensitive tool_failure_is_named
        detach_keeps_the_image_when_it_fails detach_done_when_the_volume_is_gone
        detach_tries_again_while_mounted look_finds_no_volume_in_a_plain_folder detach_without_attach
        probe_tells_names_apart_by_case detach_note_keeps_the_first_words
        look_finds_a_volume_of_its_own failed_make_is_tried_again
        failed_attach_that_mounted_is_detached last_failed_attach_that_mounted_is_detached
        failed_attach_that_stays_mounted_keeps_the_image)
    paneport_harness_test(test_run_result CASES
        round_trip exit_codes texts_stay_on_their_lines failed_write_changes_nothing
        exit_code_compared_whole processor_time_summary missing_file_named
        malformed_files_refused)
    paneport_harness_test(test_second_process CASES
        launches_in_turn output_starts_empty wrong_exit_code_named wrong_output_named
        refused_launch_named failed_query_named end_of_the_wait_named slot_given_out_again
        output_file_needs_its_folder end_of_the_program_checked)

    # The parent role of single mode, main.c, end to end: the harness built with a fake of its
    # child role, which needs neither the host nor Wine and reports the exit code that its
    # case's argument names, also one above 255, which no Win32 test program can exit with, and a
    # lock left held, which no correct build of the Wine fork reports.
    # test_single_parent runs it by the path that PP_FAKE_CHILD_HARNESS names.
    add_executable(paneport_harness_fake_child harness/main.c unit/fake_single_child.c)
    target_link_libraries(paneport_harness_fake_child PRIVATE paneport_harness_core)
    paneport_harness_test(test_single_parent CASES
        whole_exit_code_judged lock_check_judged second_process_prepared
        other_name_and_refused_launch taken_base_starts_again
        other_faults_stay graphics_checks_judged later_runs_compared unhandled_exception_judged
        missing_function_judged later_output_missing_named)
    target_compile_definitions(test_single_parent PRIVATE
        "PP_FAKE_CHILD_HARNESS=\"$<TARGET_FILE:paneport_harness_fake_child>\"")
    add_dependencies(test_single_parent paneport_harness_fake_child)

    # S5.1.6: the layer host without Wine: images that the test knows are presented into the
    # layer and read back at the fixed points, the threads of the layer's changes are counted, and
    # the main thread's wait runs the main dispatch queue.
    add_executable(test_layer_host unit/test_layer_host.m)
    target_compile_options(test_layer_host PRIVATE -fobjc-arc)
    target_link_libraries(test_layer_host PRIVATE paneport_layer_host)
    target_include_directories(test_layer_host PRIVATE "${PANEPORT_REPOSITORY_ROOT}/tests/native")
    foreach(test_case IN ITEMS known_image last_image resized threads_are_counted
            main_loop_runs_the_main_queue)
        add_test(NAME test_layer_host.${test_case} COMMAND test_layer_host ${test_case})
        set_tests_properties(test_layer_host.${test_case} PROPERTIES TIMEOUT 120)
    endforeach()

    # S4.3.9: the trap, in a process that holds no sanitizer runtime, as the harness's does not.
    paneport_harness_test(test_trap LIBRARY paneport_trap CASES
        armed_spawn_is_refused disarmed_spawn_runs armed_exec_is_refused disarmed_exec_forwards
        armed_fork_is_refused armed_vfork_is_refused armed_shell_is_refused
        signals_refused_while_armed armed_group_signal_is_refused
        armed_thread_port_signal_is_refused)
    if(PANEPORT_SANITIZERS)
        target_compile_options(test_trap PRIVATE -fno-sanitize=all)
        target_link_options(test_trap PRIVATE -fno-sanitize=all)
    endif()
endif()
