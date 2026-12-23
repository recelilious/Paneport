// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The result of one run of single mode, which the harness's child writes and the parent reads
// once the child has ended (docs/design/runtime-macos-harness.md section 5.1). It travels in a file
// of its own, in the case's log folder, because the child's exit status cannot carry it: in multi
// mode the loader's exit status is the program's exit code, but in single mode the child exits
// with 0 when the harness's side of the run worked, and a call of exit from inside Wine would
// otherwise pass for the program's end. The child writes the file under another name and renames
// it, so that the parent finds the whole file or none. It holds one item per line, the item's
// name, a space and its value:
//
//   exit_code <n>    the program's Windows exit code, from its process-exited event, in decimal
//   trap_count <n>   how many calls the fork and exec trap refused, in decimal
//   trap <text>      the report of one of them, for the first PP_RESULT_ITEMS
//   failure <text>   something that the child found wrong with the run, for the first
//                    PP_RESULT_ITEMS; failures_cut says that more were found
//   failures_cut 1
//   pool <text>      in pool mode, the counters of the JIT code pool that the runtime logged when
//                    the program ended, as names and decimal values in turn: pool_fex_bytes,
//                    pool_pe_bytes, exec_pages_outside_pool and the others of
//                    docs/design/runtime-ios.md section 4
//   icache <text>    in pool mode, the counters of the instruction cache flushes that the runtime
//                    logged in a line of its own, icache_flushes and icache_flush_bytes, as
//                    names and decimal values in turn
//   address <text>   in pool mode, what the child's walk of the address map found when the
//                    session had ended, and what the runtime logged of the session's window of
//                    addresses, as names and decimal values in turn: exec_pages_other,
//                    free_below_limit and the others of docs/design/runtime-ios.md section 6
//   threads <text>   in a display case, where the harness's layer was changed, gave out its
//                    drawables and laid out its sentinel (layer_host.h), as names and decimal
//                    values in turn: changes_main, changes_other, next_drawable_main,
//                    next_drawable_other, layouts_main and layouts_other
//
// A text holds no control character. trap_count is always there, once, and the trap lines come
// after it, no more of them than it counts: the parent names the refused calls by the count, so
// a file that breaks this is refused rather than read as one without them. Every function here
// runs on one thread.

#ifndef PP_HARNESS_RUN_RESULT_H
#define PP_HARNESS_RUN_RESULT_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// The file's name in the case's log folder.
#define PP_RESULT_FILE "run-result.txt"

// How many reports of the trap and how many failures the result keeps, and the size of each.
#define PP_RESULT_ITEMS 16U
#define PP_RESULT_TEXT_SIZE 512U

typedef struct pp_run_result_t {
    bool has_exit_code;
    uint32_t exit_code;
    uint32_t trap_count;
    char traps[PP_RESULT_ITEMS][PP_RESULT_TEXT_SIZE];
    size_t trap_lines;
    char failures[PP_RESULT_ITEMS][PP_RESULT_TEXT_SIZE];
    size_t failure_count;
    bool failures_cut;
    bool has_pool;
    char pool[PP_RESULT_TEXT_SIZE];
    bool has_icache;
    char icache[PP_RESULT_TEXT_SIZE];
    bool has_address;
    char address[PP_RESULT_TEXT_SIZE];
    bool has_threads;
    char threads[PP_RESULT_TEXT_SIZE];
} pp_run_result_t;

// Clears a result: no exit code, no trap and no failure.
void pp_run_result_init(pp_run_result_t *result);

// Adds a failure, formatted as printf does and cut to fit, with every control character shown as
// a dot. Past PP_RESULT_ITEMS failures it sets failures_cut instead.
void pp_run_result_add_failure(pp_run_result_t *result, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// Adds the report of a refused call, as pp_run_result_add_failure adds a failure; past
// PP_RESULT_ITEMS it adds nothing, since trap_count counts every call.
void pp_run_result_add_trap(pp_run_result_t *result, const char *report);

// Sets the counters of the JIT code pool, cut to fit, with every control character shown as a
// dot.
void pp_run_result_set_pool(pp_run_result_t *result, const char *counters);

// Sets the counters of the instruction cache flushes, cut to fit, with every control character
// shown as a dot.
void pp_run_result_set_icache(pp_run_result_t *result, const char *counters);

// Sets the numbers of the address map, cut to fit, with every control character shown as a dot.
void pp_run_result_set_address(pp_run_result_t *result, const char *numbers);

// Sets the counts of the threads of the layer, cut to fit, with every control character shown as a
// dot.
void pp_run_result_set_threads(pp_run_result_t *result, const char *numbers);

// Reads the counter called name from a text of names and decimal values in turn, each after one
// space, such as "regions 4 pool_fex_bytes 65536". Returns false when the text has no such name
// or its value is not a decimal number.
bool pp_pool_counter(const char *counters, const char *name, uint64_t *value);

// Writes the result to path, through path with ".new" added and a rename. Returns whether it did.
bool pp_run_result_write(const pp_run_result_t *result, const char *path);

// Reads the result at path. Returns false, with a message in error, when there is no such file,
// it is malformed or it has no trap_count line, and leaves the result cleared.
bool pp_run_result_read(const char *path, pp_run_result_t *result, char *error, size_t error_size);

// Compares the program's whole Windows exit code, which single mode has from the process-exited
// event, with the code that a case expects, from 0 to 255; multi mode has only the low 8 bits
// that the loader's exit status carries. Returns true when they are equal; otherwise writes why
// into reason, as "exited with 3, not 4", with a code above 255 also in hexadecimal, as an
// NTSTATUS reads: "exited with 3221225781, not 0 (Windows exit code 0xc0000135)".
bool pp_run_result_exit_code_matches(uint32_t exit_code, uint32_t expected, char *reason,
                                     size_t reason_size);

// Judges the trap's part of a run for a case with "trap_expected": true when the trap refused at
// least one call, every refused call has its report kept (trap_count is not above trap_lines),
// and every kept report starts with one of the expected strings. Otherwise it returns false and
// writes one reason into reason, which says which part failed and lists the kept reports, cut to
// fit: "the trap refused no call, and trap_expected wants at least one", "the trap refused 2 calls,
// not all as trap_expected says: <report>; <report>" or, when reports were left out, "the trap
// refused 9 calls and kept 8 reports, so trap_expected cannot judge every call: <report>; ...".
bool pp_run_result_trap_matches(const pp_run_result_t *result, char *const expected[],
                                size_t expected_count, char *reason, size_t reason_size);

#endif
