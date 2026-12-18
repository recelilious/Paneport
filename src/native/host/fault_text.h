// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The texts of the fault trail in test builds (signals/fault_trail.h, fault_report.h): the names of
// signals, routes and thread marks, the table of the regions that the host knows, and the formats
// of the log lines about them. Nothing here logs, allocates or touches the host's state, so a test
// can call every function with values of its own.
//
// A region is a range that the host knows by name: an image that the host loaded (its own and the
// Wine runtime's, of which the session start logs the load address) or one view of a JIT pool
// region, the executable view or the writable alias. A fault's program counter and address are
// looked up in the table, so that an address in a fault line, or in a line of Wine's own stderr, is
// placed.

#ifndef PANEPORT_HOST_FAULT_TEXT_H
#define PANEPORT_HOST_FAULT_TEXT_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "signals/fault_trail.h"

// The longest image name that a region keeps, with its NUL; a longer name is cut.
#define PP_FAULT_REGION_NAME_SIZE 40U

// The regions that a table holds: two images, and two views of each of the 48 regions that a test
// build's pool registry may hold, with room to spare. A region that finds the table full is
// counted in dropped.
#define PP_FAULT_REGION_CAPACITY 112U

// A text of this size holds any line that this header formats.
#define PP_FAULT_LINE_SIZE 512U

enum {
    PP_FAULT_REGION_IMAGE = 1,
    PP_FAULT_REGION_POOL_EXECUTE = 2,
    PP_FAULT_REGION_POOL_WRITE = 3,
};

typedef struct pp_fault_region_t {
    uint32_t kind;                        // A PP_FAULT_REGION_ value.
    uint32_t index;                       // The pool region's index; 0 for an image.
    bool images;                          // Whether the pool region is for images (layout D2).
    char name[PP_FAULT_REGION_NAME_SIZE]; // The image's file name, never its path.
    uint64_t base;
    uint64_t size;
} pp_fault_region_t;

typedef struct pp_fault_regions_t {
    uint32_t count;
    uint32_t dropped; // Regions that found the table full.
    pp_fault_region_t items[PP_FAULT_REGION_CAPACITY];
} pp_fault_regions_t;

// An image that the host loaded: its file's base name, the address where it is loaded and the
// bytes from there to the end of its last segment.
typedef struct pp_fault_image_t {
    const char *name;
    uint64_t base;
    uint64_t size;
} pp_fault_image_t;

// One region of the JIT pool as the host maps it. write_base is 0, or the same as execute_base,
// when the region is not mapped twice.
typedef struct pp_fault_pool_region_t {
    uint32_t index;
    bool images;
    uint64_t execute_base;
    uint64_t write_base;
    uint64_t size;
} pp_fault_pool_region_t;

// The counts of the log line about all the faults of a session.
typedef struct pp_fault_counts_t {
    uint64_t reached;  // Faults that reached the guest fault handler.
    uint64_t handled;  // Of them, those that the handler handled.
    uint64_t declined; // And those that it declined.
    uint32_t listed;   // How many of them the lines after this one describe.
} pp_fault_counts_t;

// The name of a signal that the dispatcher owns, such as "SIGSEGV", or "an unknown signal".
const char *pp_fault_signal_name(int32_t signal_number);

// The name of a PP_FAULT_ROUTE_ value, such as "thread mark", or "an unknown route".
const char *pp_fault_route_name(uint32_t route);

// The name of a PP_THREAD_MARK_ value, such as "guest", or "an unknown mark".
const char *pp_fault_mark_name(uint32_t mark);

// Adds a region to the table. Each returns false, and counts the region in dropped, when the
// table is full or the region is empty (a base or a size of 0). A pool region adds its executable
// view, and its writable alias when it has one.
bool pp_fault_regions_add_image(pp_fault_regions_t *regions, const pp_fault_image_t *image);
bool pp_fault_regions_add_pool(pp_fault_regions_t *regions, const pp_fault_pool_region_t *pool);

// Writes where an address lies into text of the given size, always NUL-terminated: "image
// ntdll.so +0x1234", "JIT pool region 7 (images) write view +0x10", or "no known region".
void pp_fault_describe_address(char *text, size_t size, const pp_fault_regions_t *regions,
                               uint64_t address);

// Writes the line that logs a pool region at the session's start:
// "JIT pool region 7: execute 0x0000000140000000, write 0x0000000150000000, size 0x4000000, for
// images." The write base is left out of a region that is not mapped twice, and "for images"
// out of one that holds none.
void pp_fault_format_pool_region(char *text, size_t size, const pp_fault_pool_region_t *pool);

// Writes the line about the counts: "Guest faults since the session started: 12 reached the
// guest handler (3 handled, 1 declined, 8 not finished); 8 listed below." and, for none, "Guest
// faults since the session started: none reached the guest handler." Faults that are not finished
// are those whose handler had not returned when the line was written.
void pp_fault_format_counts(char *text, size_t size, const pp_fault_counts_t *counts);

// Writes the line of one recorded fault, numbered from 1: "Guest fault 1: SIGSEGV (11), si_code 2,
// route thread mark, thread mark guest, pc 0x0000000102345678 (image ntdll.so +0x1234), address
// 0x00000001f0000010 (JIT pool region 7 (images) write view +0x10)."
void pp_fault_format_entry(char *text, size_t size, uint32_t number, const pp_fault_entry_t *entry,
                           const pp_fault_regions_t *regions);

#endif // PANEPORT_HOST_FAULT_TEXT_H
