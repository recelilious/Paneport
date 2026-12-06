// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit/jit_probe.h"

#include <stdatomic.h>
#include <stddef.h>
#include <string.h>

// The test routine of a probed page: movz w0, #value, then ret.
#define PP_JIT_MOVZ_W0 0x52800000U
#define PP_JIT_RET 0xD65F03C0U

// Writes two instruction words through the alias, each with a single store, so that the
// probe handler can skip one that faults.
static void store_routine(uint64_t write_address, uint32_t first, uint32_t second) {
    __asm__ volatile("str %w1, [%0]\n"
                     "str %w2, [%0, #4]\n"
                     :
                     : "r"(write_address), "r"(first), "r"(second)
                     : "memory");
}

// Makes the words written at write_address visible to instruction fetches at exec_address,
// with the sequence of the Arm architecture for modified code, by address and for one cache
// line: clean the data cache through the alias, which was written, and invalidate the
// instruction cache through the view, which is run.
static void flush_line(uint64_t write_address, uint64_t exec_address) {
    __asm__ volatile("dc cvau, %0\n"
                     "dsb ish\n"
                     "ic ivau, %1\n"
                     "dsb ish\n"
                     "isb\n"
                     :
                     : "r"(write_address), "r"(exec_address)
                     : "memory");
}

// Calls the routine at exec_address with argument in x0 and returns its x0. The routine is a
// leaf of ours that changes only x0, x1 and the flags, and the probe handler's recovery only x0
// and the program counter; the call changes x30.
static uint64_t run_routine(uint64_t exec_address, uint64_t argument) {
    uint64_t returned = 0U;
    __asm__ volatile("mov x0, %2\n"
                     "blr %1\n"
                     "mov %0, x0\n"
                     : "=&r"(returned)
                     : "r"(exec_address), "r"(argument)
                     : "x0", "x1", "x30", "cc", "memory");
    return returned;
}

static void set_phase(uint32_t phase) {
    atomic_store_explicit(&pp_jit_probe_window.phase, phase, memory_order_release);
}

// Stores the words through the alias in pairs, each pair under the window's write_start, which
// the probe handler checks for 8 bytes, and flushes each pair for instruction fetches.
static void store_and_flush(uint64_t write_address, uint64_t exec_address, const uint32_t *words,
                            uint32_t count) {
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    for (uint32_t index = 0U; index < count; index += 2U) {
        const uint64_t offset = (uint64_t)index * sizeof(uint32_t);
        atomic_store_explicit(&window->write_start, write_address + offset, memory_order_relaxed);
        set_phase(PP_JIT_PROBE_STORE);
        store_routine(write_address + offset, words[index], words[index + 1U]);
        set_phase(PP_JIT_PROBE_FLUSH);
        flush_line(write_address + offset, exec_address + offset);
    }
}

#ifdef PANEPORT_TEST_BUILD
// Loads a word from address into *value, with a single load that the probe handler can skip:
// the register that holds the sentinel is read and written, so a skipped load leaves the
// sentinel that the caller put in *value.
static void load_word(uint64_t address, uint32_t *value) {
    uint32_t loaded = *value;
    __asm__ volatile("ldr %w0, [%1]\n" : "+r"(loaded) : "r"(address) : "memory");
    *value = loaded;
}

static uint32_t fault_count(void) {
    return atomic_load_explicit(&pp_jit_probe_window.faults, memory_order_acquire);
}

bool pp_jit_probe_store_word(uint64_t address, uint32_t value) {
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    const uint32_t before = fault_count();
    atomic_store_explicit(&window->write_start, address, memory_order_relaxed);
    set_phase(PP_JIT_PROBE_STORE);
    __asm__ volatile("str %w1, [%0]\n" : : "r"(address), "r"(value) : "memory");
    set_phase(PP_JIT_PROBE_IDLE);
    return fault_count() == before;
}

bool pp_jit_probe_load_word(uint64_t address, uint32_t *value) {
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    const uint32_t before = fault_count();
    atomic_store_explicit(&window->write_start, address, memory_order_relaxed);
    set_phase(PP_JIT_PROBE_LOAD);
    load_word(address, value);
    set_phase(PP_JIT_PROBE_IDLE);
    return fault_count() == before;
}

static bool valid_routine(const uint32_t *words, uint32_t count) {
    if (words == NULL || count == 0U || count > PP_JIT_PROBE_MAX_WORDS) {
        return false;
    }
    return (count % 2U) == 0U;
}

bool pp_jit_probe_write_routine(uint64_t write_address, uint64_t exec_address,
                                const uint32_t *words, uint32_t count) {
    if (!valid_routine(words, count)) {
        return false;
    }
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    const uint32_t before = fault_count();
    atomic_store_explicit(&window->exec_start, exec_address, memory_order_relaxed);
    store_and_flush(write_address, exec_address, words, count);
    set_phase(PP_JIT_PROBE_IDLE);
    return fault_count() == before;
}

uint64_t pp_jit_probe_call(uint64_t exec_address, uint64_t argument) {
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    const uint32_t before = fault_count();
    atomic_store_explicit(&window->exec_start, exec_address, memory_order_relaxed);
    set_phase(PP_JIT_PROBE_RUN);
    const uint64_t returned = run_routine(exec_address, argument);
    set_phase(PP_JIT_PROBE_IDLE);
    if (fault_count() != before) {
        return PP_JIT_PROBE_FAULTED;
    }
    return returned;
}
#endif // PANEPORT_TEST_BUILD

uint64_t pp_jit_probe_routine(uint64_t write_address, uint64_t exec_address, const uint32_t *words,
                              uint32_t count, uint64_t argument) {
    if (words == NULL || count == 0U || count > PP_JIT_PROBE_MAX_WORDS || (count % 2U) != 0U) {
        return PP_JIT_PROBE_FAULTED;
    }
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    const uint32_t before = atomic_load_explicit(&window->faults, memory_order_acquire);
    atomic_store_explicit(&window->first_signal, 0, memory_order_relaxed);
    atomic_store_explicit(&window->write_start, write_address, memory_order_relaxed);
    atomic_store_explicit(&window->exec_start, exec_address, memory_order_relaxed);

    store_and_flush(write_address, exec_address, words, count);
    set_phase(PP_JIT_PROBE_RUN);
    const uint64_t returned = run_routine(exec_address, argument);

    // Nothing of the probe stays in the pool: zero words are permanently undefined
    // instructions, which is what an unused page of the pool holds anyway.
    const uint32_t zeros[PP_JIT_PROBE_MAX_WORDS] = {0U};
    store_and_flush(write_address, exec_address, zeros, count);
    set_phase(PP_JIT_PROBE_IDLE);

    if (atomic_load_explicit(&window->faults, memory_order_acquire) != before) {
        return PP_JIT_PROBE_FAULTED;
    }
    return returned;
}

uint64_t pp_jit_probe_page(uint64_t write_address, uint64_t exec_address, uint32_t value) {
    const uint32_t words[2] = {PP_JIT_MOVZ_W0 | ((value & 0xFFFFU) << 5U), PP_JIT_RET};
    return pp_jit_probe_routine(write_address, exec_address, words, 2U, 0U);
}

uint32_t pp_jit_probe_offsets(uint64_t region_size, uint64_t page_size, uint64_t *offsets,
                              uint32_t capacity) {
    if (page_size == 0U || region_size < page_size || capacity == 0U) {
        return 0U;
    }
    uint32_t count = 0U;
    for (uint64_t offset = 0U; offset < region_size && count < capacity;
         offset += PP_JIT_PROBE_INTERVAL) {
        offsets[count++] = offset;
    }
    const uint64_t last = region_size - page_size;
    if (count < capacity && offsets[count - 1U] != last) {
        offsets[count++] = last;
    }
    return count;
}

void pp_jit_probe_run(const pp_jit_pool_region_t *regions, uint32_t count,
                      pp_jit_probe_result_t *result) {
    memset(result, 0, sizeof *result);
    result->passed = true;
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    atomic_store_explicit(&window->page_size, pp_jit_page_size(), memory_order_relaxed);
    atomic_store_explicit(&window->faults, 0U, memory_order_relaxed);
    set_phase(PP_JIT_PROBE_IDLE);
    (void)pp_signals_set_probe_handler(pp_jit_probe_handle_fault, NULL);
    (void)pp_signals_set_probe_mode(1U);

    uint32_t serial = 0U;
    for (uint32_t index = 0U; index < count && result->passed; index++) {
        uint64_t offsets[PP_JIT_PROBE_MAX_PAGES];
        const uint32_t pages = pp_jit_probe_offsets(regions[index].size, pp_jit_page_size(),
                                                    offsets, PP_JIT_PROBE_MAX_PAGES);
        for (uint32_t page = 0U; page < pages; page++) {
            // A value of its own for each page, so a routine that ran from another page fails.
            const uint32_t value = PP_JIT_PROBE_FIRST_VALUE + (serial & 0x0FFFU);
            serial++;
            const uint64_t returned =
                pp_jit_probe_page(regions[index].write_address + offsets[page],
                                  regions[index].exec_address + offsets[page], value);
            result->pages++;
            if (returned != value) {
                result->passed = false;
                result->region = index;
                result->offset = offsets[page];
                result->returned = returned;
                result->signal = atomic_load_explicit(&window->first_signal, memory_order_relaxed);
                break;
            }
        }
    }

    (void)pp_signals_set_probe_mode(0U);
    (void)pp_signals_set_probe_handler(NULL, NULL);
    result->faults = atomic_load_explicit(&window->faults, memory_order_acquire);
}
