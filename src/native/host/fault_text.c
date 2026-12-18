// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "fault_text.h"

#include <inttypes.h>
#include <signal.h>
#include <stdio.h>
#include <string.h>

#include "paneport/wine_bridge.h"

const char *pp_fault_signal_name(int32_t signal_number) {
    switch (signal_number) {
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

const char *pp_fault_route_name(uint32_t route) {
    switch (route) {
    case PP_FAULT_ROUTE_RUNTIME:
        return "runtime";
    case PP_FAULT_ROUTE_THREAD_MARK:
        return "thread mark";
    case PP_FAULT_ROUTE_JIT_POOL:
        return "JIT pool";
    case PP_FAULT_ROUTE_RESERVATION:
        return "reservation";
    case PP_FAULT_ROUTE_JIT_PROBE:
        return "JIT probe";
    default:
        return "an unknown route";
    }
}

const char *pp_fault_mark_name(uint32_t mark) {
    switch (mark) {
    case PP_THREAD_MARK_NONE:
        return "none";
    case PP_THREAD_MARK_GUEST:
        return "guest";
    case PP_THREAD_MARK_TRANSLATOR:
        return "translator";
    default:
        return "an unknown mark";
    }
}

static pp_fault_region_t *next_region(pp_fault_regions_t *regions, uint64_t base, uint64_t size) {
    if (base == 0U || size == 0U || regions->count >= PP_FAULT_REGION_CAPACITY) {
        regions->dropped++;
        return NULL;
    }
    pp_fault_region_t *region = &regions->items[regions->count++];
    (void)memset(region, 0, sizeof *region);
    region->base = base;
    region->size = size;
    return region;
}

bool pp_fault_regions_add_image(pp_fault_regions_t *regions, const pp_fault_image_t *image) {
    pp_fault_region_t *region = next_region(regions, image->base, image->size);
    if (region == NULL) {
        return false;
    }
    region->kind = PP_FAULT_REGION_IMAGE;
    if (image->name != NULL) {
        (void)snprintf(region->name, sizeof region->name, "%s", image->name);
    }
    return true;
}

bool pp_fault_regions_add_pool(pp_fault_regions_t *regions, const pp_fault_pool_region_t *pool) {
    pp_fault_region_t *execute = next_region(regions, pool->execute_base, pool->size);
    if (execute == NULL) {
        return false;
    }
    execute->kind = PP_FAULT_REGION_POOL_EXECUTE;
    execute->index = pool->index;
    execute->images = pool->images;
    if (pool->write_base == 0U || pool->write_base == pool->execute_base) {
        return true;
    }
    pp_fault_region_t *write = next_region(regions, pool->write_base, pool->size);
    if (write == NULL) {
        return false;
    }
    write->kind = PP_FAULT_REGION_POOL_WRITE;
    write->index = pool->index;
    write->images = pool->images;
    return true;
}

static bool region_holds(const pp_fault_region_t *region, uint64_t address) {
    if (address < region->base) {
        return false;
    }
    return address - region->base < region->size;
}

void pp_fault_describe_address(char *text, size_t size, const pp_fault_regions_t *regions,
                               uint64_t address) {
    for (uint32_t index = 0U; index < regions->count && index < PP_FAULT_REGION_CAPACITY; index++) {
        const pp_fault_region_t *region = &regions->items[index];
        if (!region_holds(region, address)) {
            continue;
        }
        const unsigned long long offset = (unsigned long long)(address - region->base);
        if (region->kind == PP_FAULT_REGION_IMAGE) {
            (void)snprintf(text, size, "image %s +0x%llx", region->name, offset);
        } else {
            const char *images = "";
            if (region->images) {
                images = " (images)";
            }
            const char *view = "execute";
            if (region->kind == PP_FAULT_REGION_POOL_WRITE) {
                view = "write";
            }
            (void)snprintf(text, size, "JIT pool region %u%s %s view +0x%llx", region->index,
                           images, view, offset);
        }
        return;
    }
    (void)snprintf(text, size, "no known region");
}

void pp_fault_format_pool_region(char *text, size_t size, const pp_fault_pool_region_t *pool) {
    char write[48] = "";
    if (pool->write_base != 0U && pool->write_base != pool->execute_base) {
        (void)snprintf(write, sizeof write, ", write 0x%016llx",
                       (unsigned long long)pool->write_base);
    }
    const char *images = "";
    if (pool->images) {
        images = ", for images";
    }
    (void)snprintf(text, size, "JIT pool region %u: execute 0x%016llx%s, size 0x%llx%s.",
                   pool->index, (unsigned long long)pool->execute_base, write,
                   (unsigned long long)pool->size, images);
}

void pp_fault_format_counts(char *text, size_t size, const pp_fault_counts_t *counts) {
    if (counts->reached == 0U) {
        (void)snprintf(text, size,
                       "Guest faults since the session started: none reached the guest handler.");
        return;
    }
    // A fault is counted as handled or declined once its handler returned, so the others have not
    // finished: the handler is still running, or never returned, as Wine's does for an aborted
    // thread.
    const uint64_t finished = counts->handled + counts->declined;
    const uint64_t unfinished = counts->reached > finished ? counts->reached - finished : 0U;
    (void)snprintf(text, size,
                   "Guest faults since the session started: %llu reached the guest handler (%llu "
                   "handled, %llu declined, %llu not finished); %u listed below.",
                   (unsigned long long)counts->reached, (unsigned long long)counts->handled,
                   (unsigned long long)counts->declined, (unsigned long long)unfinished,
                   counts->listed);
}

void pp_fault_format_entry(char *text, size_t size, uint32_t number, const pp_fault_entry_t *entry,
                           const pp_fault_regions_t *regions) {
    char counter[PP_FAULT_LINE_SIZE / 4U];
    char address[PP_FAULT_LINE_SIZE / 4U];
    pp_fault_describe_address(counter, sizeof counter, regions, entry->program_counter);
    pp_fault_describe_address(address, sizeof address, regions, entry->fault_address);
    (void)snprintf(text, size,
                   "Guest fault %u: %s (%d), si_code %d, route %s, thread mark %s, pc 0x%016llx "
                   "(%s), address 0x%016llx (%s).",
                   number, pp_fault_signal_name(entry->signal), (int)entry->signal,
                   (int)entry->code, pp_fault_route_name(entry->route),
                   pp_fault_mark_name(entry->thread_mark),
                   (unsigned long long)entry->program_counter, counter,
                   (unsigned long long)entry->fault_address, address);
}
