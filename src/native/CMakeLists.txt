# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# The native host (C-0004 sections 2 and 3). Build it through the presets of
# CMakePresets.json; docs/design/native-host.md section 10 lists them. The project builds for
# Apple platforms only: the framework for iOS, and test builds for macOS.

cmake_minimum_required(VERSION 3.28)

project(paneport_native VERSION 1.0.0 LANGUAGES C CXX OBJC)

if(NOT APPLE)
    message(FATAL_ERROR "The native host builds for Apple platforms only: iOS, and macOS for tests.")
endif()

set(PANEPORT_HOST_FORM "static" CACHE STRING
    "How the host is built: framework (iOS), shared (the macOS test library) or static (CTest).")
set_property(CACHE PANEPORT_HOST_FORM PROPERTY STRINGS framework shared static)
option(PANEPORT_TEST_BUILD "Build the test exports and the test rule for the main thread." OFF)
option(PANEPORT_TESTS "Build the CTest suite of tests/native." OFF)
option(PANEPORT_HARNESS "Build the runtime harness of tests/runtime for macOS." OFF)
set(PANEPORT_SANITIZERS "" CACHE STRING
    "The sanitizers for -fsanitize, such as address,undefined or thread; empty for none.")
set(PANEPORT_FRAMEWORK_IDENTIFIER "io.github.recelilious.paneport.host" CACHE STRING
    "The framework's bundle identifier, derived from the app's of decision D3.")

# C17 without compiler extensions, and C++20 for the header test only (C-0005 section 5,
# C-0010 section 3). Apple's SDK headers come through the sysroot as system headers, so the
# warnings below apply to our own code alone.
set(CMAKE_C_STANDARD 17)
set(CMAKE_C_STANDARD_REQUIRED ON)
set(CMAKE_C_EXTENSIONS OFF)
set(CMAKE_OBJC_STANDARD 17)
set(CMAKE_OBJC_STANDARD_REQUIRED ON)
set(CMAKE_OBJC_EXTENSIONS OFF)
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_C_VISIBILITY_PRESET hidden)
set(CMAKE_OBJC_VISIBILITY_PRESET hidden)
set(CMAKE_CXX_VISIBILITY_PRESET hidden)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(CMAKE_EXPORT_COMPILE_COMMANDS ON)

add_compile_options(-Wall -Wextra -Wpedantic -Werror -Wvla)

# Build paths are written relative to the source tree, so that no local path ends up in the
# binaries (C-0009 section 6).
get_filename_component(PANEPORT_REPOSITORY_ROOT "${CMAKE_CURRENT_SOURCE_DIR}/../.." ABSOLUTE)
add_compile_options("-ffile-prefix-map=${PANEPORT_REPOSITORY_ROOT}/=")

if(PANEPORT_SANITIZERS)
    add_compile_options("-fsanitize=${PANEPORT_SANITIZERS}" -fno-omit-frame-pointer
                        -fno-sanitize-recover=all)
    add_link_options("-fsanitize=${PANEPORT_SANITIZERS}")
endif()

set(PANEPORT_HOST_SOURCES
    host/address_space.c
    host/audio.c
    host/crash_record.c
    host/crash_record_writer.c
    host/device.c
    host/display.c
    host/error.c
    host/event_queue.c
    host/event_thread.c
    host/frame_pacer.c
    host/frames.c
    host/governor/governor.c
    host/governor/memory_sampler.c
    host/governor/physical_memory.c
    host/governor/pressure.c
    host/governor/thermal_limit.c
    host/tier/tier.c
    host/guest_output.c
    host/host.c
    host/input.c
    host/jit/jit_flags.c
    host/jit/jit_machine.c
    host/jit/jit_map.c
    host/jit/jit_probe.c
    host/jit/jit_probe_handler.c
    host/jit/jit_provider.c
    host/jit_state.c
    host/log.c
    host/memory_budget.c
    host/platform_darwin.c
    host/process_table.c
    host/redact.c
    host/session.c
    host/signals/signal_handler.c
    host/signals/signal_install.c
    host/signals/signal_registry.c
    host/signals/thread_control.c
    host/stderr_capture.c
    host/steam_token.c
    host/thread_qos.c
    host/thread_role.c
    host/thread_times.c
    host/thread_times_darwin.c
)
# The JIT provider's backend (docs/design/jit.md section 2): the debugger broker on iOS, and the
# simulated broker of the test builds and the harness on macOS.
if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
    list(APPEND PANEPORT_HOST_SOURCES host/jit/jit_backend_ios.c)
else()
    list(APPEND PANEPORT_HOST_SOURCES host/jit/jit_backend_macos.c)
endif()
# The governor's side of the system (docs/design/memory.md section 5): ProcessInfo and libdispatch
# on iOS, and what the tests set on macOS.
if(CMAKE_SYSTEM_NAME STREQUAL "iOS")
    list(APPEND PANEPORT_HOST_SOURCES host/governor/governor_platform_ios.m)
    set_source_files_properties(host/governor/governor_platform_ios.m
        PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
else()
    list(APPEND PANEPORT_HOST_SOURCES host/governor/governor_platform_stub.c)
endif()
# The host's uncaught-exception handler (C-0005 section 4): Foundation's on Apple platforms,
# compiled with ARC, and a part that does nothing on other systems, which this project refuses to
# configure for but whose C parts are checked without Apple's headers.
if(APPLE)
    list(APPEND PANEPORT_HOST_SOURCES host/uncaught_guard.m)
    set_source_files_properties(host/uncaught_guard.m PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
else()
    list(APPEND PANEPORT_HOST_SOURCES host/uncaught_guard_stub.c)
endif()
set(PANEPORT_HOST_TEST_SOURCES
    host/fault_report.c host/fault_text.c host/jit/jit_layout_probe.c
    host/jit/jit_layout_suite.c host/jit/jit_pool_report.c host/jit/jit_self_test.c
    host/region_scan.c host/signal_harness.c host/signal_harness_handler.c host/signal_interplay.c
    host/signals/signal_ownership.c host/signals/signal_ports.c host/test_exports.c
    host/tier/tier_canary.c)

# The Vulkan probe of the device test flavor (host/vulkan/vulkan_probe.h): its rows of Metal alone
# are in every test build. Its Vulkan rows need the headers and the shaders that the driver's build
# makes, and are left out without them, so that no other build needs anything of Mesa.
set(PANEPORT_VULKAN_INCLUDE "" CACHE PATH
    "The Vulkan headers and vulkan_probe_shaders.h; empty to look at build/kosmickrisp/include.")
if(PANEPORT_TEST_BUILD)
    set(PANEPORT_VULKAN_PROBE_SOURCES host/vulkan/vulkan_probe.c host/vulkan/vulkan_probe_metal.m)
    set_source_files_properties(host/vulkan/vulkan_probe_metal.m
        PROPERTIES COMPILE_OPTIONS "-fobjc-arc")
    set(vulkan_include "${PANEPORT_VULKAN_INCLUDE}")
    if(NOT vulkan_include)
        if(DEFINED ENV{PANEPORT_BUILD_DIR})
            set(vulkan_include "$ENV{PANEPORT_BUILD_DIR}/kosmickrisp/include")
        else()
            set(vulkan_include "${PANEPORT_REPOSITORY_ROOT}/build/kosmickrisp/include")
        endif()
    endif()
    # The iOS simulator has no build of the driver.
    if(NOT CMAKE_OSX_SYSROOT MATCHES "[Ss]imulator"
       AND EXISTS "${vulkan_include}/vulkan/vulkan_core.h"
       AND EXISTS "${vulkan_include}/vulkan_probe_shaders.h")
        set(vulkan_sources host/vulkan/vulkan_probe_memory.c host/vulkan/vulkan_probe_objects.c
            host/vulkan/vulkan_probe_render.c host/vulkan/vulkan_probe_vk.c)
        list(APPEND PANEPORT_VULKAN_PROBE_SOURCES ${vulkan_sources})
        # -isystem, so that the project's warnings apply to our own code alone.
        set_source_files_properties(${vulkan_sources}
            PROPERTIES COMPILE_OPTIONS "-isystem${vulkan_include}")
        set_property(SOURCE host/vulkan/vulkan_probe.c ${vulkan_sources}
            APPEND PROPERTY COMPILE_DEFINITIONS PANEPORT_VULKAN_PROBE=1)
    endif()
    list(APPEND PANEPORT_HOST_TEST_SOURCES ${PANEPORT_VULKAN_PROBE_SOURCES})
endif()

find_package(Threads REQUIRED)

# The Wine fork's entry header, include/wine/paneport.h: declarations only, under the fork's
# license, and the only header of Wine that the host includes (C-0005 section 3). It is copied
# alone into the build tree, so that no other header of Wine reaches the host's include path.
# Builds without a checkout of the fork take it from build/wine-header, where
# eng/fetch-wine-header.sh puts it at the commit that this repository records for the fork.
set(PANEPORT_WINE_ENTRY_HEADER "" CACHE FILEPATH
    "The Wine fork's include/wine/paneport.h; empty to look in external/ and build/wine-header.")
if(NOT PANEPORT_WINE_ENTRY_HEADER)
    foreach(candidate IN ITEMS
            "${PANEPORT_REPOSITORY_ROOT}/external/Paneport-wine/include/wine/paneport.h"
            "${PANEPORT_REPOSITORY_ROOT}/build/wine-header/include/wine/paneport.h")
        if(EXISTS "${candidate}")
            set(PANEPORT_WINE_ENTRY_HEADER "${candidate}")
            break()
        endif()
    endforeach()
endif()
if(NOT PANEPORT_WINE_ENTRY_HEADER OR NOT EXISTS "${PANEPORT_WINE_ENTRY_HEADER}")
    message(FATAL_ERROR "The Wine fork's entry header include/wine/paneport.h is missing: check "
        "out external/Paneport-wine, or run eng/fetch-wine-header.sh.")
endif()
configure_file("${PANEPORT_WINE_ENTRY_HEADER}" "${CMAKE_BINARY_DIR}/wine-entry/wine/paneport.h"
    COPYONLY)
set(PANEPORT_WINE_ENTRY_INCLUDE "${CMAKE_BINARY_DIR}/wine-entry")

# The host's code, compiled once for the library and for the tests. Test builds add the
# exports of paneport/testing.h.
if(PANEPORT_TEST_BUILD)
    add_library(paneport_host_objects OBJECT ${PANEPORT_HOST_SOURCES} ${PANEPORT_HOST_TEST_SOURCES})
else()
    add_library(paneport_host_objects OBJECT ${PANEPORT_HOST_SOURCES})
endif()
target_include_directories(paneport_host_objects
    PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/include"
    PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/host")
# The fork's headers are system headers, so that the project's warnings apply to our own code
# alone (C-0010 section 3).
target_include_directories(paneport_host_objects SYSTEM PRIVATE "${PANEPORT_WINE_ENTRY_INCLUDE}")
if(PANEPORT_TEST_BUILD)
    target_compile_definitions(paneport_host_objects PUBLIC PANEPORT_TEST_BUILD=1)
    # The device test flavor logs the fault trail (host/fault_report.h), and captures descriptor 2
    # (below) without the bound that ships. The trail itself (signals/fault_trail.h) is kept in
    # every test build, as PANEPORT_TEST_BUILD alone compiles it into the dispatcher.
    if(PANEPORT_HOST_FORM STREQUAL "framework")
        target_compile_definitions(paneport_host_objects PRIVATE PANEPORT_STDERR_UNBOUNDED=1
                                   PANEPORT_FAULT_TRAIL=1)
    endif()
endif()
# A session of the framework captures descriptor 2 (host/stderr_capture.h), in the app that ships
# too. The static form, which the CTest cases and the harness use, writes to descriptor 2 itself,
# and the shared form lives in the .NET test host, so only the framework gets the calls.
if(PANEPORT_HOST_FORM STREQUAL "framework")
    target_compile_definitions(paneport_host_objects PRIVATE PANEPORT_STDERR_CAPTURE=1)
endif()

if(PANEPORT_HOST_FORM STREQUAL "framework")
    # paneport_host.framework, which the app embeds and imports as
    # @rpath/paneport_host.framework/paneport_host (C-0009 section 4).
    add_library(paneport_host SHARED $<TARGET_OBJECTS:paneport_host_objects>)
    set_target_properties(paneport_host PROPERTIES
        FRAMEWORK TRUE
        MACOSX_FRAMEWORK_IDENTIFIER "${PANEPORT_FRAMEWORK_IDENTIFIER}"
        MACOSX_FRAMEWORK_BUNDLE_VERSION "${PROJECT_VERSION}"
        MACOSX_FRAMEWORK_SHORT_VERSION_STRING "${PROJECT_VERSION_MAJOR}.${PROJECT_VERSION_MINOR}"
        MACOSX_FRAMEWORK_INFO_PLIST "${CMAKE_CURRENT_SOURCE_DIR}/host/Info.plist.in"
        INSTALL_NAME_DIR "@rpath"
        BUILD_WITH_INSTALL_NAME_DIR TRUE
        LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}")
    target_link_libraries(paneport_host PRIVATE Threads::Threads "-framework Foundation")
elseif(PANEPORT_HOST_FORM STREQUAL "shared")
    # libpaneport_host.dylib, which tests/Paneport.Interop.Tests loads on macOS.
    add_library(paneport_host SHARED $<TARGET_OBJECTS:paneport_host_objects>)
    set_target_properties(paneport_host PROPERTIES
        INSTALL_NAME_DIR "@rpath"
        BUILD_WITH_INSTALL_NAME_DIR TRUE
        LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}")
    target_link_libraries(paneport_host PRIVATE Threads::Threads "-framework Foundation")
elseif(PANEPORT_HOST_FORM STREQUAL "static")
    add_library(paneport_host STATIC $<TARGET_OBJECTS:paneport_host_objects>)
    target_include_directories(paneport_host
        PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/include"
        INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/host")
    if(PANEPORT_TEST_BUILD)
        target_compile_definitions(paneport_host INTERFACE PANEPORT_TEST_BUILD=1)
    endif()
    target_link_libraries(paneport_host PUBLIC Threads::Threads "-framework Foundation")
else()
    message(FATAL_ERROR "PANEPORT_HOST_FORM must be framework, shared or static, not ${PANEPORT_HOST_FORM}.")
endif()

if(PANEPORT_TEST_BUILD)
    get_target_property(host_type paneport_host TYPE)
    if(host_type STREQUAL "STATIC_LIBRARY")
        target_link_libraries(paneport_host PUBLIC "-framework Metal")
    else()
        target_link_libraries(paneport_host PRIVATE "-framework Metal")
    endif()
endif()

if(PANEPORT_TESTS)
    if(NOT PANEPORT_HOST_FORM STREQUAL "static" OR NOT PANEPORT_TEST_BUILD)
        message(FATAL_ERROR "The tests need PANEPORT_HOST_FORM=static and PANEPORT_TEST_BUILD=ON.")
    endif()

    # The host as the shipped framework compiles it: without the test exports and without
    # PANEPORT_TEST_BUILD, so that a test runs the main-thread rule that ships.
    add_library(paneport_host_shipped STATIC ${PANEPORT_HOST_SOURCES})
    target_include_directories(paneport_host_shipped
        PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/include"
        PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/host")
    target_include_directories(paneport_host_shipped SYSTEM PRIVATE
        "${PANEPORT_WINE_ENTRY_INCLUDE}")
    target_compile_definitions(paneport_host_shipped PRIVATE PANEPORT_STDERR_CAPTURE=1)
    target_link_libraries(paneport_host_shipped PUBLIC Threads::Threads "-framework Foundation")

    # The host with the test exports and with the capture of descriptor 2 as it ships, bound and
    # all, which the static form leaves out (host/stderr_capture.h), for test_session_stderr, which
    # checks what the session's end leaves of descriptor 2 and of the captured lines.
    add_library(paneport_host_capturing STATIC ${PANEPORT_HOST_SOURCES}
                ${PANEPORT_HOST_TEST_SOURCES})
    target_include_directories(paneport_host_capturing
        PUBLIC "${CMAKE_CURRENT_SOURCE_DIR}/include"
        INTERFACE "${CMAKE_CURRENT_SOURCE_DIR}/host"
        PRIVATE "${CMAKE_CURRENT_SOURCE_DIR}/host")
    target_include_directories(paneport_host_capturing SYSTEM PRIVATE
        "${PANEPORT_WINE_ENTRY_INCLUDE}")
    target_compile_definitions(paneport_host_capturing PUBLIC PANEPORT_TEST_BUILD=1
                               PRIVATE PANEPORT_STDERR_CAPTURE=1)
    target_link_libraries(paneport_host_capturing PUBLIC Threads::Threads "-framework Foundation")
    target_link_libraries(paneport_host_capturing PUBLIC "-framework Metal")

    enable_testing()
    add_subdirectory("${PANEPORT_REPOSITORY_ROOT}/tests/native" "${CMAKE_BINARY_DIR}/tests")
endif()

# The runtime harness and, in the test presets, the CTest cases of its parts. It runs on macOS
# only, so the iOS presets leave it out.
if(PANEPORT_TESTS OR PANEPORT_HARNESS)
    add_subdirectory("${PANEPORT_REPOSITORY_ROOT}/tests/runtime" "${CMAKE_BINARY_DIR}/runtime")
endif()
