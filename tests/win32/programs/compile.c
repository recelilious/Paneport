// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// compile.exe: how long FEX takes to compile a large program (stage L6). The program holds 4096
// functions of ordinary size, no two alike, and calls each of them once in a first pass and once
// more in a second. FEX compiles a function when it is first called, so the first pass is the time
// of the compiler, and the second that of the code, unless FEX dropped what it had compiled,
// because its code buffer was full, and compiles it again. The times are printed and not judged.
//
//   --copies N    loads N copies of the program's own file, and each pass calls the functions of
//                 every copy. FEX knows code by its address, so this is a program N times as
//                 large.
//   --threads N   starts N threads at even distances in the first pass. Each calls one function
//                 and then waits until the end, as the idle threads of a game do, so that each
//                 keeps the code buffer of FEX that was the newest when it started. The program
//                 also measures how many addresses a thread takes, FEX's own for it among them.
//   --second-cache
//                 with --threads: FEX's second lookup cache must be on, which the addresses of a
//                 thread show. Without it that cache must be off, as FEX has it by default.
//   --kept FOLDER
//                 alone: the program runs again and again in one prefix, and FEX keeps its blocks
//                 in the folder (FEX_DISKCACHE=1, FEX_DISKCACHEPATH). The program notes the time
//                 of each run's first pass, prints those of the runs so far, and ends once FEX
//                 has written its blocks. A run after the first must find nearly all of them.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "block_cache_files.h"
#include "test_output.h"

#define PP_COMPILE_WORDS 256U
#define PP_COMPILE_LEVELS 64U
#define PP_COMPILE_LEVEL_LIMIT 1000000.0
#define PP_COMPILE_WAIT_MS 60000U
#define PP_COMPILE_THREADS_MAX 512UL
#define PP_COMPILE_COPIES_MAX 32UL
#define PP_COMPILE_KEPT_RUNS_MAX 8U

// The addresses that one thread may take. An idle one takes about 53 MiB: a stack of 1 MiB from
// Windows, and from FEX a stack of its own, a stack of return addresses, a lookup cache of 16 MiB
// and a heap of 32 MiB. The buffers in which it compiled add up to 27 MiB until another thread
// takes them over: on a Mac, 80 threads took 59 MiB each, and four of their own buffers 80 MiB. A
// heap that is reserved twice to align it adds 32 MiB, one that reserves as much as FEX's allocator
// does by itself 1 GiB, and FEX's second lookup cache, which is off by default, 256 MiB.
#define PP_COMPILE_THREAD_ADDRESSES ((uint64_t)88U * 1024U * 1024U)
#define PP_COMPILE_SECOND_CACHE ((uint64_t)256U * 1024U * 1024U)

struct compile_state {
    uint32_t words[PP_COMPILE_WORDS];
    double levels[PP_COMPILE_LEVELS]; // whole numbers, so that every sum is exact
    uint32_t calls;
};

typedef uint32_t (*compile_function)(struct compile_state *state, uint32_t value);

struct compile_thread {
    HANDLE handle;
    HANDLE ready;
    HANDLE end;
    compile_function function;
    uint32_t result;
};

struct compile_threads {
    struct compile_thread *threads;
    unsigned count;
    unsigned started;
    LONGLONG ticks; // the time that their starts took
    bool second_cache;
};

// The modules whose functions the passes call: the program itself, or its copies.
struct compile_modules {
    HMODULE modules[PP_COMPILE_COPIES_MAX];
    wchar_t files[PP_COMPILE_COPIES_MAX][MAX_PATH];
    unsigned count;
    unsigned copies; // how many of them are copies, whose files the program deletes
};

// What the arguments ask for.
struct compile_request {
    unsigned long copies;
    unsigned long threads;
    bool second_cache;
    const char *kept; // the folder in which FEX keeps its blocks, or NULL
};

// What a run with --kept tells the next one.
struct compile_notes {
    uint32_t runs;
    uint32_t first_pass[PP_COMPILE_KEPT_RUNS_MAX]; // in microseconds
};

static uint32_t rotate(uint32_t value, uint32_t distance) {
    return (value << ((distance % 31U) + 1U)) | (value >> (31U - (distance % 31U)));
}

// Not inlined, so that some of the functions call another one, as those of a program do.
static __attribute__((noinline)) uint32_t shared_step(struct compile_state *state, uint32_t value) {
    state->calls++;
    return rotate(value, state->calls) ^ state->words[value % PP_COMPILE_WORDS];
}

// Half the body of every function. The compiler puts it into each with a number of the function's
// own as a constant, so that the lengths of the loops, the branch of the switch and the constants
// differ.
static inline __attribute__((always_inline)) uint32_t part(struct compile_state *state,
                                                           uint32_t value, uint32_t number) {
    uint32_t *words = state->words;
    uint32_t sum = value ^ (number * 0x9E3779B1U);
    for (uint32_t step = 0; step < 3U + (number % 4U); step++) {
        sum = rotate(sum, number >> step) + words[(sum + (step * number)) % PP_COMPILE_WORDS];
        if ((sum & (1U << (number % 13U))) != 0U) {
            words[(sum >> 8U) % PP_COMPILE_WORDS] ^= sum + number;
        }
    }
    double *level = &state->levels[number % PP_COMPILE_LEVELS];
    *level += (double)(sum & 0xFFFFU);
    if (*level > PP_COMPILE_LEVEL_LIMIT) {
        *level -= PP_COMPILE_LEVEL_LIMIT;
        sum += number;
    }
    switch (number % 5U) {
    case 0U:
        sum = shared_step(state, sum + number);
        break;
    case 1U:
        sum = (sum / (number + 3U)) + ((sum % (number + 7U)) * 0x01000193U);
        break;
    case 2U:
        for (uint32_t index = number % 61U; index < PP_COMPILE_WORDS; index += 32U) {
            words[index] = rotate(words[index] + sum, index);
            sum ^= words[index];
        }
        break;
    case 3U:
        sum += (uint32_t)(((uint64_t)sum * (number | 1U)) >> 17U);
        sum ^= *level > (double)(number * 16U) ? words[number % PP_COMPILE_WORDS] : number;
        break;
    default:
        words[(number * 7U) % PP_COMPILE_WORDS] += sum;
        words[(number * 11U) % PP_COMPILE_WORDS] -= rotate(sum, number);
        sum = sum > number ? sum - number : shared_step(state, sum);
        break;
    }
    return sum;
}

// The functions, whose names end in their numbers in hexadecimal digits, and their table.
#define PP_FUNCTION(digits)                                                                        \
    static uint32_t function_##digits(struct compile_state *state, uint32_t value) {               \
        return part(state, part(state, value, 0x##digits##U), 0x##digits##U * 40503U % 65521U);    \
    }
#define PP_ENTRY(digits) function_##digits,

#define PP_EACH_16(make, digits)                                                                   \
    make(digits##0) make(digits##1) make(digits##2) make(digits##3) make(digits##4)                \
        make(digits##5) make(digits##6) make(digits##7) make(digits##8) make(digits##9)            \
            make(digits##A) make(digits##B) make(digits##C) make(digits##D) make(digits##E)        \
                make(digits##F)
#define PP_EACH_256(make, digits)                                                                  \
    PP_EACH_16(make, digits##0)                                                                    \
    PP_EACH_16(make, digits##1)                                                                    \
    PP_EACH_16(make, digits##2)                                                                    \
    PP_EACH_16(make, digits##3)                                                                    \
    PP_EACH_16(make, digits##4)                                                                    \
    PP_EACH_16(make, digits##5)                                                                    \
    PP_EACH_16(make, digits##6)                                                                    \
    PP_EACH_16(make, digits##7)                                                                    \
    PP_EACH_16(make, digits##8)                                                                    \
    PP_EACH_16(make, digits##9)                                                                    \
    PP_EACH_16(make, digits##A)                                                                    \
    PP_EACH_16(make, digits##B)                                                                    \
    PP_EACH_16(make, digits##C)                                                                    \
    PP_EACH_16(make, digits##D)                                                                    \
    PP_EACH_16(make, digits##E)                                                                    \
    PP_EACH_16(make, digits##F)

// A static analyzer reads 16 of them, which hold every branch of the switch: the rest repeat the
// same body with other numbers.
#ifdef __clang_analyzer__
#define PP_EACH_FUNCTION(make) PP_EACH_16(make, 00)
#else
#define PP_EACH_FUNCTION(make)                                                                     \
    PP_EACH_256(make, 0)                                                                           \
    PP_EACH_256(make, 1)                                                                           \
    PP_EACH_256(make, 2)                                                                           \
    PP_EACH_256(make, 3)                                                                           \
    PP_EACH_256(make, 4)                                                                           \
    PP_EACH_256(make, 5)                                                                           \
    PP_EACH_256(make, 6)                                                                           \
    PP_EACH_256(make, 7)                                                                           \
    PP_EACH_256(make, 8)                                                                           \
    PP_EACH_256(make, 9)                                                                           \
    PP_EACH_256(make, A)                                                                           \
    PP_EACH_256(make, B)                                                                           \
    PP_EACH_256(make, C)                                                                           \
    PP_EACH_256(make, D)                                                                           \
    PP_EACH_256(make, E)                                                                           \
    PP_EACH_256(make, F)
#endif

PP_EACH_FUNCTION(PP_FUNCTION)

static const compile_function k_functions[] = {PP_EACH_FUNCTION(PP_ENTRY)};

#define PP_COMPILE_FUNCTIONS (sizeof k_functions / sizeof k_functions[0])

static LONGLONG ticks_now(void) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    return now.QuadPart;
}

static unsigned long long microseconds(LONGLONG ticks) {
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    return (unsigned long long)ticks * 1000000U / (unsigned long long)frequency.QuadPart;
}

static void reset(struct compile_state *state) {
    memset(state, 0, sizeof *state);
    for (uint32_t index = 0; index < PP_COMPILE_WORDS; index++) {
        state->words[index] = index * 0x01000193U;
    }
}

// The size of the program's code section, as its own headers name it, or 0.
static unsigned long code_section_size(void) {
    const uint8_t *base = (const uint8_t *)GetModuleHandleW(NULL);
    IMAGE_DOS_HEADER dos;
    IMAGE_NT_HEADERS headers;
    memcpy(&dos, base, sizeof dos);
    memcpy(&headers, base + dos.e_lfanew, sizeof headers);
    const uint8_t *section = base + dos.e_lfanew + offsetof(IMAGE_NT_HEADERS, OptionalHeader) +
                             headers.FileHeader.SizeOfOptionalHeader;
    for (unsigned index = 0; index < headers.FileHeader.NumberOfSections; index++) {
        IMAGE_SECTION_HEADER header;
        memcpy(&header, section + (index * sizeof header), sizeof header);
        if (memcmp(header.Name, ".text", sizeof ".text") == 0) {
            return header.Misc.VirtualSize;
        }
    }
    return 0UL;
}

// The bytes of the process's address space that private memory takes, reserved or committed.
static uint64_t private_addresses(void) {
    SYSTEM_INFO system;
    GetSystemInfo(&system);
    const uint8_t *address = system.lpMinimumApplicationAddress;
    const uint8_t *last = system.lpMaximumApplicationAddress;
    uint64_t taken = 0;
    MEMORY_BASIC_INFORMATION info;
    while (address < last && VirtualQuery(address, &info, sizeof info) != 0U) {
        if (info.State != MEM_FREE && info.Type == MEM_PRIVATE) {
            taken += info.RegionSize;
        }
        address = (const uint8_t *)info.BaseAddress + info.RegionSize;
    }
    return taken;
}

static DWORD WINAPI idle_thread(LPVOID parameter) {
    struct compile_thread *thread = parameter;
    struct compile_state state;
    reset(&state);
    thread->result = thread->function(&state, 1U);
    (void)SetEvent(thread->ready);
    return WaitForSingleObject(thread->end, INFINITE) == WAIT_OBJECT_0 ? 0U : 1U;
}

// Starts the next thread and waits until it has called its function, the one that the first pass
// called last.
static bool start_thread(struct compile_threads *threads, compile_function function) {
    const LONGLONG start = ticks_now();
    struct compile_thread *thread = &threads->threads[threads->started];
    thread->function = function;
    thread->handle = CreateThread(NULL, 0U, idle_thread, thread, 0U, NULL);
    if (thread->handle == NULL) {
        return false;
    }
    threads->started++;
    const bool ready = WaitForSingleObject(thread->ready, PP_COMPILE_WAIT_MS) == WAIT_OBJECT_0;
    threads->ticks += ticks_now() - start;
    return ready;
}

// A function of the program as it lies in a module, which is the program or a copy of it: at the
// same distance from the module's base. The functions reach nothing but their arguments, their own
// constants and shared_step, so a copy needs no imports. Wine does not relocate a copy, because it
// is a program and not a library. The x86-64 build has no address in its code that would need it.
// The code of an i686 build has: its copies read the constants where the program was linked to
// lie, which holds as long as the program itself lies there.
static compile_function function_in(HMODULE module, size_t index) {
    const uintptr_t distance = (uintptr_t)k_functions[index] - (uintptr_t)GetModuleHandleW(NULL);
    const uint8_t *code = (const uint8_t *)module + distance;
    compile_function function = NULL;
    // ISO C has no conversion from an object pointer to a function pointer, so the bytes are
    // copied.
    memcpy((void *)&function, (const void *)&code, sizeof function);
    return function;
}

// Calls every function of every module once and returns what their results give together. The
// threads, if any, start on the way.
static uint32_t pass(const struct compile_modules *modules, struct compile_threads *threads,
                     bool *started) {
    static struct compile_state state;
    const size_t functions = modules->count * PP_COMPILE_FUNCTIONS;
    const size_t distance = threads != NULL ? functions / threads->count : 0U;
    uint32_t result = 1U;
    reset(&state);
    for (size_t index = 0; index < functions; index++) {
        const compile_function function = function_in(
            modules->modules[index / PP_COMPILE_FUNCTIONS], index % PP_COMPILE_FUNCTIONS);
        result = rotate(result, 4U) ^ function(&state, result);
        if (distance != 0U && (index + 1U) % distance == 0U && threads->started < threads->count &&
            *started) {
            *started = start_thread(threads, function);
        }
    }
    return result;
}

// Loads the copies that are asked for, or takes the program itself when none is. A copy is a file
// of its own in the folder for temporary files, since a second load of one file gives the first
// module again. It is mapped like any module, but none of its code runs and it gets no imports.
static bool load_modules(struct compile_modules *modules, unsigned copies) {
    modules->count = 1U;
    modules->modules[0] = GetModuleHandleW(NULL);
    if (copies == 0U) {
        return true;
    }
    wchar_t program[MAX_PATH];
    wchar_t folder[MAX_PATH];
    const DWORD length = GetModuleFileNameW(NULL, program, MAX_PATH);
    const DWORD folder_length = GetTempPathW(MAX_PATH, folder);
    if (length == 0U || length >= MAX_PATH || folder_length == 0U || folder_length >= MAX_PATH) {
        return false;
    }
    for (unsigned index = 0; index < copies; index++) {
        wchar_t *file = modules->files[index];
        if (GetTempFileNameW(folder, L"ppc", 0U, file) == 0U) {
            return false;
        }
        modules->copies = index + 1U;
        if (CopyFileW(program, file, FALSE) == 0) {
            return false;
        }
        modules->modules[index] = LoadLibraryExW(file, NULL, DONT_RESOLVE_DLL_REFERENCES);
        if (modules->modules[index] == NULL) {
            return false;
        }
        modules->count = index + 1U;
    }
    return true;
}

// Unloads the copies and deletes their files.
static bool unload_modules(const struct compile_modules *modules) {
    bool deleted = true;
    for (unsigned index = 0; index < modules->copies; index++) {
        if (index < modules->count) {
            (void)FreeLibrary(modules->modules[index]);
        }
        if (DeleteFileW(modules->files[index]) == 0) {
            deleted = false;
        }
    }
    return deleted;
}

static bool prepare_threads(struct compile_threads *threads, unsigned count) {
    threads->threads = calloc(count, sizeof *threads->threads);
    if (threads->threads == NULL) {
        return false;
    }
    threads->count = count;
    HANDLE end = CreateEventW(NULL, TRUE, FALSE, NULL);
    bool made = end != NULL;
    for (unsigned index = 0; index < count; index++) {
        threads->threads[index].end = end;
        threads->threads[index].ready = CreateEventW(NULL, TRUE, FALSE, NULL);
        if (threads->threads[index].ready == NULL) {
            made = false;
        }
    }
    return made;
}

// Closes the events and frees the memory, after the threads have ended.
static void discard_threads(struct compile_threads *threads) {
    if (threads->threads == NULL) {
        return;
    }
    for (unsigned index = 0; index < threads->count; index++) {
        if (threads->threads[index].ready != NULL) {
            (void)CloseHandle(threads->threads[index].ready);
        }
    }
    if (threads->threads[0].end != NULL) {
        (void)CloseHandle(threads->threads[0].end);
    }
    free(threads->threads);
    threads->threads = NULL;
}

// Ends the threads and returns how many of them ended as they must.
static unsigned end_threads(struct compile_threads *threads) {
    unsigned ended = 0;
    (void)SetEvent(threads->threads[0].end);
    for (unsigned index = 0; index < threads->started; index++) {
        struct compile_thread *thread = &threads->threads[index];
        DWORD code = 1U;
        if (WaitForSingleObject(thread->handle, PP_COMPILE_WAIT_MS) == WAIT_OBJECT_0 &&
            GetExitCodeThread(thread->handle, &code) != FALSE && code == 0U) {
            ended++;
        }
        (void)CloseHandle(thread->handle);
    }
    return ended;
}

static void check_threads(struct pp_test_run *run, struct compile_threads *threads, bool started,
                          uint64_t addresses_before) {
    const uint64_t addresses = private_addresses();
    const uint64_t taken = addresses > addresses_before ? addresses - addresses_before : 0U;
    const uint64_t each = taken / threads->count;
    pp_test_line(run, "compile: start of the threads: %llu us", microseconds(threads->ticks));
    pp_test_line(run, "compile: addresses for each thread: %llu KiB",
                 (unsigned long long)(each / 1024U));
    if (threads->started != threads->count) {
        started = false;
    }
    (void)pp_test_check(run, started, "compile: every thread starts and calls its function");
    const uint64_t second_cache = threads->second_cache ? PP_COMPILE_SECOND_CACHE : 0U;
    (void)pp_test_check(run, each <= PP_COMPILE_THREAD_ADDRESSES + second_cache,
                        "compile: a thread takes at most 88 MiB of addresses besides the second "
                        "lookup cache");
    (void)pp_test_check(run, each >= second_cache, "compile: the second lookup cache is on");
    const unsigned ended = end_threads(threads);
    (void)pp_test_check(run, ended == threads->count, "compile: every thread ends");
    pp_test_line(run, "compile: %u threads started, waited and ended", ended);
}

// Runs both passes and returns the time of the first in microseconds.
static unsigned long long run_passes(struct pp_test_run *run, const struct compile_modules *modules,
                                     struct compile_threads *threads) {
    bool started = true;
    const uint64_t addresses = threads != NULL ? private_addresses() : 0U;
    const LONGLONG start = ticks_now();
    const uint32_t first = pass(modules, threads, &started);
    const LONGLONG middle = ticks_now();
    const uint32_t second = pass(modules, NULL, NULL);
    const LONGLONG end = ticks_now();
    const LONGLONG starts = threads != NULL ? threads->ticks : 0;
    pp_test_line(run, "compile: code: %llu bytes",
                 (unsigned long long)code_section_size() * modules->count);
    const unsigned long long first_pass = microseconds(middle - start - starts);
    pp_test_line(run, "compile: first pass: %llu us", first_pass);
    pp_test_line(run, "compile: second pass: %llu us", microseconds(end - middle));
    pp_test_line(run, "compile: %u functions give %08x",
                 modules->count * (unsigned)PP_COMPILE_FUNCTIONS, (unsigned)first);
    (void)pp_test_check(run, first == second, "compile: both passes give the same");
    if (threads != NULL) {
        check_threads(run, threads, started, addresses);
    }
    return first_pass;
}

// Runs the passes with FEX's cache of blocks, and compares the first pass with those of the runs
// before. The index of the cache has an entry for every block, so its growth tells whether FEX
// compiled the functions or found them.
static void run_kept(struct pp_test_run *run, const struct compile_modules *modules,
                     const char *folder) {
    struct compile_notes notes;
    struct pp_block_cache cache;
    if (!pp_test_check(run, pp_kept_notes_read(&notes, sizeof notes),
                       "compile: the notes of the run before") ||
        !pp_test_check(run, pp_block_cache_find(folder, &cache),
                       "compile: FEX has its files in the folder")) {
        return;
    }
    if (notes.runs >= PP_COMPILE_KEPT_RUNS_MAX) {
        (void)pp_test_check(run, false, "compile: at most eight runs in one prefix");
        return;
    }
    const uint64_t index_before = pp_block_cache_size(cache.index);
    notes.first_pass[notes.runs] = (uint32_t)run_passes(run, modules, NULL);
    notes.runs++;
    (void)pp_test_check(run, pp_block_cache_settle(&cache),
                        "compile: FEX writes its blocks within a minute");
    const uint64_t index = pp_block_cache_size(cache.index);
    const uint64_t grown = index - index_before;
    if (notes.runs == 1U) {
        (void)pp_test_check(run, grown / 64U >= PP_COMPILE_FUNCTIONS,
                            "compile: the first run fills the cache");
    } else {
        (void)pp_test_check(run, grown < index / 8U,
                            "compile: a later run finds its blocks in the cache");
    }
    char passes[PP_COMPILE_KEPT_RUNS_MAX * 12U] = "";
    size_t length = 0;
    for (uint32_t index_of_run = 0; index_of_run < notes.runs; index_of_run++) {
        length += (size_t)snprintf(passes + length, sizeof passes - length, " %u",
                                   (unsigned)notes.first_pass[index_of_run]);
    }
    pp_test_line(run, "compile: first pass of each run so far:%s us", passes);
    pp_test_line(run, "compile: size of the cache: %llu bytes",
                 (unsigned long long)(pp_block_cache_size(cache.data) + index));
    (void)pp_test_check(run, pp_kept_notes_write(&notes, sizeof notes),
                        "compile: the notes for the next run");
}

// A number from 1 to limit, or 0 for anything else.
static unsigned long number_argument(const char *text, unsigned long limit) {
    char *end = NULL;
    const unsigned long number = strtoul(text, &end, 10);
    return end != text && *end == '\0' && number <= limit ? number : 0UL;
}

// Reads the arguments, and returns whether they are understood.
static bool read_request(struct compile_request *request, int argc, char *const *argv) {
    for (int index = 1; index < argc; index += 2) {
        if (strcmp(argv[index], "--second-cache") == 0) {
            request->second_cache = true;
            index--; // it has no number
            continue;
        }
        const char *text = index + 1 < argc ? argv[index + 1] : "";
        if (strcmp(argv[index], "--kept") == 0 && text[0] != '\0') {
            request->kept = text;
            continue;
        }
        unsigned long *number = NULL;
        if (strcmp(argv[index], "--copies") == 0) {
            number = &request->copies;
            *number = number_argument(text, PP_COMPILE_COPIES_MAX);
        } else if (strcmp(argv[index], "--threads") == 0) {
            number = &request->threads;
            *number = number_argument(text, PP_COMPILE_THREADS_MAX);
        }
        if (number == NULL || *number == 0UL) {
            return false;
        }
    }
    bool understood = true;
    if (request->second_cache && request->threads == 0UL) {
        understood = false;
    }
    if (request->kept != NULL && (request->copies != 0UL || request->threads != 0UL)) {
        understood = false;
    }
    return understood;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"compile", 0U, false};
    pp_test_line(&run, "compile: an %s build", PP_TEST_ARCHITECTURE);
    struct compile_request request = {0UL, 0UL, false, NULL};
    if (!pp_test_check(&run, read_request(&request, argc, argv),
                       "compile: the arguments are --copies and --threads, each with a number, and "
                       "with --threads also --second-cache, or --kept with a folder")) {
        return pp_test_finish(&run, 0);
    }
    static struct compile_modules modules;
    struct compile_threads threads = {NULL, 0U, 0U, 0, request.second_cache};
    bool prepared = pp_test_check(&run, load_modules(&modules, (unsigned)request.copies),
                                  "compile: the copies of the program load");
    if (prepared && request.threads != 0UL) {
        prepared = pp_test_check(&run, prepare_threads(&threads, (unsigned)request.threads),
                                 "compile: the threads' events");
    }
    if (prepared && request.kept != NULL) {
        run_kept(&run, &modules, request.kept);
    } else if (prepared) {
        (void)run_passes(&run, &modules, request.threads != 0UL ? &threads : NULL);
    }
    discard_threads(&threads);
    (void)pp_test_check(&run, unload_modules(&modules), "compile: the copies can be deleted");
    return pp_test_finish(&run, 0);
}
