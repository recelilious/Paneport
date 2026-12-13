# SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
# SPDX-License-Identifier: MIT

# Checks which build compiled a file of the host that only test builds may have, such as the
# scanner for writable and executable mappings (src/native/host/region_scan.c), so that the
# framework that the app ships never gains it. tests/native/CMakeLists.txt runs it as a CTest
# test on the objects of the shipped build, which must not hold the file, and, as a control that
# the check can see it, on the test build's, which must:
#
#   cmake -DNM=<nm> -DOBJECTS=<objects of the host> -DTARGET_SOURCES=<its sources>
#         -DFILE=<the file's name> -DSYMBOLS=<names that the file defines, separated by |>
#         -DSTRIP_UNDERSCORE=<ON on Apple> -DEXPECT=<ABSENT or PRESENT>
#         -P check_not_compiled.cmake
#
# Three things are read: the library's source list, the objects that the build made, and the
# symbols that those objects define, so that the check fails however the file got in.

string(REPLACE "|" ";" symbols "${SYMBOLS}")
string(REPLACE "." "\\." file_pattern "${FILE}")

set(in_sources OFF)
foreach(source IN LISTS TARGET_SOURCES)
    if(source MATCHES "(^|/)${file_pattern}$")
        set(in_sources ON)
    endif()
endforeach()

set(object_found OFF)
set(defined "")
foreach(object IN LISTS OBJECTS)
    if(object MATCHES "/${file_pattern}\\.o(bj)?$")
        set(object_found ON)
    endif()
    execute_process(COMMAND "${NM}" -g -U "${object}"
        OUTPUT_VARIABLE output ERROR_VARIABLE errors RESULT_VARIABLE status)
    if(NOT status EQUAL 0)
        message(FATAL_ERROR "${NM} -g -U failed with ${status} on ${object}: ${errors}")
    endif()
    string(REPLACE "\n" ";" lines "${output}")
    foreach(line IN LISTS lines)
        string(STRIP "${line}" symbol)
        if(symbol MATCHES "^([0-9A-Fa-f]+ +)?[A-Za-z] +(.+)$")
            set(symbol "${CMAKE_MATCH_2}")
        endif()
        if(STRIP_UNDERSCORE AND symbol MATCHES "^_(.+)$")
            set(symbol "${CMAKE_MATCH_1}")
        endif()
        if(symbol IN_LIST symbols)
            list(APPEND defined "${symbol}")
        endif()
    endforeach()
endforeach()
list(REMOVE_DUPLICATES defined)

message(STATUS "${FILE}: in the sources ${in_sources}, an object ${object_found}, "
    "defined symbols: ${defined}")
if(EXPECT STREQUAL "ABSENT")
    if(in_sources OR object_found OR defined)
        message(FATAL_ERROR "${FILE} is compiled into a build that must not have it (in the "
            "sources: ${in_sources}, an object: ${object_found}, defined: ${defined}).")
    endif()
elseif(EXPECT STREQUAL "PRESENT")
    set(missing "")
    foreach(symbol IN LISTS symbols)
        if(NOT symbol IN_LIST defined)
            list(APPEND missing "${symbol}")
        endif()
    endforeach()
    if(NOT in_sources OR NOT object_found OR missing)
        message(FATAL_ERROR "${FILE} is not compiled into the build that the check reads, so the "
            "check proves nothing (in the sources: ${in_sources}, an object: ${object_found}, "
            "symbols not defined: ${missing}).")
    endif()
else()
    message(FATAL_ERROR "EXPECT must be ABSENT or PRESENT, not ${EXPECT}.")
endif()
