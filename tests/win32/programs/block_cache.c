// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// block_cache.exe: whether FEX's cache of translated blocks ever gives a program wrong code
// (stage L6). It calls 256 functions of its own, whose results together are a known sum. Then it
// runs code that changes under the same name: a copy of the program whose file is patched, with
// the size and the time stamp of the program, and code that it writes into memory over older
// code. Each of the two runs in two versions, and no two runs of the program use the same ones,
// so every version finds a cache that holds an older one under its key.
//
// Without an argument that is all, and it needs no cache.
//
//   block_cache.exe <folder> [<folder of compiled blocks>]
//
// says that the program runs again and again in one prefix with FEX_DISKCACHE=1 and
// FEX_DISKCACHEPATH=<folder>. Then it checks from the size of the index whether FEX kept the
// cache or began a new one, and at its end it damages the files for the next run, each run in
// another way (k_steps).
//
// The index does not show whether FEX used what it found: a block that it refuses and compiles
// again adds nothing to it. For that there is the second folder, which FEX_DUMPIR names too. FEX
// then writes a file into it for each block that it compiles, and none for one from the cache. The
// folder exists only while the 256 functions run, and the program counts the files.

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

// The index holds at least 100 bytes for each block, and each of the 256 functions is one or more.
#define PP_CACHE_INDEX_MIN ((uint64_t)25600)

// The files start with 16 bytes that name their format.
#define PP_CACHE_START 16U
// The distance between two damaged bytes: a prime number, so that they meet every member of the
// structures in the files.
#define PP_CACHE_DAMAGE_DISTANCE 61U

// With a kept cache FEX compiles fewer blocks than this while the 256 functions run: those of the
// calls around them that it does not store.
#define PP_CACHE_COMPILED_MAX 64U

#define PP_CHANGED_FILE "block-cache-changed.exe"
#define PP_GENERATED_SIZE 4096U

// What a run finds in the folder.
enum cache_found {
    PP_FOUND_NEW,     // nothing that FEX can use, so that it begins anew
    PP_FOUND_KEPT,    // the blocks of the run before
    PP_FOUND_DAMAGED, // files that FEX keeps, with blocks that it must not use
};

// What a run does to the files at its end.
enum cache_leave {
    PP_LEAVE_ALONE,
    PP_LEAVE_DATA_DAMAGED,
    PP_LEAVE_DATA_CUT,
    PP_LEAVE_DATA_EMPTY,
    PP_LEAVE_INDEX_DAMAGED,
    PP_LEAVE_INDEX_CUT,
    PP_LEAVE_STARTS_DAMAGED,
};

static const struct {
    const char *name;
    enum cache_found found;
    enum cache_leave leave;
} k_steps[] = {
    {"no cache yet", PP_FOUND_NEW, PP_LEAVE_ALONE},
    {"a kept cache", PP_FOUND_KEPT, PP_LEAVE_DATA_DAMAGED},
    {"damaged blocks", PP_FOUND_DAMAGED, PP_LEAVE_DATA_CUT},
    {"cut blocks", PP_FOUND_NEW, PP_LEAVE_INDEX_CUT},
    {"a cut index", PP_FOUND_NEW, PP_LEAVE_INDEX_DAMAGED},
    {"a damaged index", PP_FOUND_NEW, PP_LEAVE_STARTS_DAMAGED},
    {"damaged starts of both files", PP_FOUND_NEW, PP_LEAVE_DATA_EMPTY},
    {"no blocks for the index", PP_FOUND_NEW, PP_LEAVE_ALONE},
    {"a kept cache again", PP_FOUND_KEPT, PP_LEAVE_ALONE},
};

#define PP_CACHE_STEPS (sizeof k_steps / sizeof k_steps[0])

// What a run tells the next one.
struct cache_notes {
    uint32_t runs;
    uint32_t reserved;
    uint64_t index_size; // at the end of the first run
};

// One run with a cache.
struct cache_run {
    struct pp_block_cache files;
    struct cache_notes notes;
    uint64_t index_at_start;
    const char *compiled_folder; // NULL when nothing is counted
    unsigned compiled;           // blocks that FEX compiled while the functions ran
};

typedef uint32_t (*cache_function)(void);

static uint32_t rotate(uint32_t value, uint32_t distance) {
    return (value << ((distance % 31U) + 1U)) | (value >> (31U - (distance % 31U)));
}

// The body of every function. The compiler puts it into each with a number of the function's own
// as a constant, so that the branch of the switch, the length of the loop and the constants
// differ.
static inline __attribute__((always_inline)) uint32_t body(uint32_t value, uint32_t number) {
    uint32_t sum = value ^ (number * 0x9E3779B1U);
    for (uint32_t step = 0; step < 2U + (number % 7U); step++) {
        sum = rotate(sum, number >> step) + (step * (number | 1U));
    }
    switch (number % 4U) {
    case 0U:
        sum = (sum / (number + 3U)) + ((sum % (number + 7U)) * 0x01000193U);
        break;
    case 1U:
        sum += (uint32_t)(((uint64_t)sum * (number | 1U)) >> 17U);
        break;
    case 2U:
        // Whole numbers below 2^53, so that the product is exact.
        sum ^= (uint32_t)((double)(sum & 0xFFFFU) * (double)(number + 1U));
        break;
    default:
        sum = sum > number * 0x00FEDCBAU ? sum - number : ~sum;
        break;
    }
    return sum;
}

// The functions, whose names end in their numbers in hexadecimal digits, and their table.
#define PP_FUNCTION(digits)                                                                        \
    static uint32_t function_##digits(uint32_t value) { return body(value, 0x##digits##U); }
#define PP_ENTRY(digits) function_##digits,

#define PP_EACH_16(make, digits)                                                                   \
    make(digits##0) make(digits##1) make(digits##2) make(digits##3) make(digits##4)                \
        make(digits##5) make(digits##6) make(digits##7) make(digits##8) make(digits##9)            \
            make(digits##A) make(digits##B) make(digits##C) make(digits##D) make(digits##E)        \
                make(digits##F)
#define PP_EACH_FUNCTION(make)                                                                     \
    PP_EACH_16(make, 0)                                                                            \
    PP_EACH_16(make, 1)                                                                            \
    PP_EACH_16(make, 2)                                                                            \
    PP_EACH_16(make, 3)                                                                            \
    PP_EACH_16(make, 4)                                                                            \
    PP_EACH_16(make, 5)                                                                            \
    PP_EACH_16(make, 6)                                                                            \
    PP_EACH_16(make, 7)                                                                            \
    PP_EACH_16(make, 8)                                                                            \
    PP_EACH_16(make, 9)                                                                            \
    PP_EACH_16(make, A)                                                                            \
    PP_EACH_16(make, B)                                                                            \
    PP_EACH_16(make, C)                                                                            \
    PP_EACH_16(make, D)                                                                            \
    PP_EACH_16(make, E)                                                                            \
    PP_EACH_16(make, F)

PP_EACH_FUNCTION(PP_FUNCTION)

static uint32_t (*const k_functions[])(uint32_t) = {PP_EACH_FUNCTION(PP_ENTRY)};

#define PP_CACHE_FUNCTIONS (sizeof k_functions / sizeof k_functions[0])

// The code that changes: mov eax, <a number>; then add eax, <a number> or sub eax, <a number>;
// then ret. The version says which numbers and whether it adds, so that both an operand and an
// instruction differ between a version and the next. Version 0 is the program's own.
#define PP_CODE_SIZE 11U
#define PP_CODE_FIRST 0x10203040U
#define PP_CODE_SECOND 0x01010101U

uint32_t changed_code(void) __asm__("pp_changed_code");
__asm__(".text\n"
        ".globl pp_changed_code\n"
        "pp_changed_code:\n"
        "    movl $0x10203040, %eax\n"
        "    addl $0x01010101, %eax\n"
        "    ret\n");

static uint32_t first_number(uint32_t version) { return PP_CODE_FIRST + (version * 0x00010003U); }

static void write_version(uint8_t code[PP_CODE_SIZE], uint32_t version) {
    const uint32_t first = first_number(version);
    const uint32_t second = PP_CODE_SECOND;
    code[0] = 0xB8U;
    memcpy(code + 1U, &first, sizeof first);
    code[5] = version % 2U == 0U ? 0x05U : 0x2DU;
    memcpy(code + 6U, &second, sizeof second);
    code[10] = 0xC3U;
}

static uint32_t result_of_version(uint32_t version) {
    return version % 2U == 0U ? first_number(version) + PP_CODE_SECOND
                              : first_number(version) - PP_CODE_SECOND;
}

// ISO C has no conversion from an object pointer to a function pointer, so the bytes are copied.
static uint32_t call(const uint8_t *code) {
    cache_function function = NULL;
    memcpy((void *)&function, (const void *)&code, sizeof function);
    return function();
}

// Where the program's own version of the code lies from the base of the program.
static size_t code_distance(void) {
    const cache_function function = changed_code;
    uintptr_t address = 0;
    memcpy(&address, (const void *)&function, sizeof address);
    return address - (uintptr_t)GetModuleHandleW(NULL);
}

// Reads a whole file into memory that the caller frees, or returns NULL.
static uint8_t *read_file(const char *path, DWORD *size) {
    HANDLE file =
        CreateFileA(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                    NULL, OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return NULL;
    }
    uint8_t *bytes = NULL;
    *size = GetFileSize(file, NULL);
    if (*size != 0U && *size != INVALID_FILE_SIZE) {
        bytes = malloc(*size);
    }
    DWORD read = 0;
    if (bytes != NULL && (ReadFile(file, bytes, *size, &read, NULL) == FALSE || read != *size)) {
        free(bytes);
        bytes = NULL;
    }
    (void)CloseHandle(file);
    return bytes;
}

// Writes size bytes at the start of a file, which it makes or, when cut is false, keeps with what
// follows them. FEX has the files of the cache open meanwhile.
static bool write_file(const char *path, const uint8_t *bytes, DWORD size, bool cut) {
    HANDLE file =
        CreateFileA(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                    NULL, cut ? CREATE_ALWAYS : OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0;
    bool complete = true;
    if (size != 0U && (WriteFile(file, bytes, size, &written, NULL) == FALSE || written != size)) {
        complete = false;
    }
    if (CloseHandle(file) == FALSE) {
        complete = false;
    }
    return complete;
}

// Where a place of the loaded program lies in its file, or 0.
static size_t place_in_file(const uint8_t *file, size_t distance) {
    IMAGE_DOS_HEADER dos;
    IMAGE_NT_HEADERS headers;
    memcpy(&dos, file, sizeof dos);
    memcpy(&headers, file + dos.e_lfanew, sizeof headers);
    const uint8_t *section = file + dos.e_lfanew + offsetof(IMAGE_NT_HEADERS, OptionalHeader) +
                             headers.FileHeader.SizeOfOptionalHeader;
    for (unsigned index = 0; index < headers.FileHeader.NumberOfSections; index++) {
        IMAGE_SECTION_HEADER header;
        memcpy(&header, section + (index * sizeof header), sizeof header);
        if (distance >= header.VirtualAddress &&
            distance - header.VirtualAddress < header.SizeOfRawData) {
            return header.PointerToRawData + (distance - header.VirtualAddress);
        }
    }
    return 0U;
}

// Loads the copy of the program and calls its code. The copy is mapped like any module, but none
// of its other code runs and it gets no imports.
static bool call_copy(const char *path, uint32_t *result) {
    HMODULE module = LoadLibraryExA(path, NULL, DONT_RESOLVE_DLL_REFERENCES);
    if (module == NULL) {
        return false;
    }
    *result = call((const uint8_t *)module + code_distance());
    return FreeLibrary(module) != FALSE;
}

// The path of the changed copy, which is the same in every run of a prefix. The program's own
// folder may be read-only.
static bool changed_path(char path[PP_BLOCK_CACHE_PATH_MAX]) {
    const DWORD length = GetTempPathA(PP_BLOCK_CACHE_PATH_MAX, path);
    if (length == 0U || length + sizeof PP_CHANGED_FILE > PP_BLOCK_CACHE_PATH_MAX) {
        return false;
    }
    memcpy(path + length, PP_CHANGED_FILE, sizeof PP_CHANGED_FILE);
    return true;
}

// Writes a copy of the program with another version of the code under the one name, calls it and
// deletes it. FEX's cache knows a file by its name and by the time stamp and size in its headers,
// which are the same in every copy.
static bool run_changed_file(struct pp_test_run *run, uint8_t *program, DWORD size,
                             uint32_t version) {
    char path[PP_BLOCK_CACHE_PATH_MAX];
    const size_t place = place_in_file(program, code_distance());
    if (place == 0U || place + PP_CODE_SIZE > size) {
        return pp_test_check(run, false, "block_cache: the code is in the program's file");
    }
    write_version(program + place, version);
    uint32_t result = 0;
    if (!changed_path(path) || !write_file(path, program, size, true) ||
        !call_copy(path, &result)) {
        return pp_test_check(run, false, "block_cache: a copy of the program loads");
    }
    if (!pp_test_check(run, DeleteFileA(path) != FALSE,
                       "block_cache: the copy of the program can be deleted")) {
        return false;
    }
    return pp_test_check(run, result == result_of_version(version),
                         "block_cache: a changed program gives the result of its new code");
}

// Writes a version of the code over the one before and calls it. The 64 bytes in front of it stay
// the same, by which FEX's cache knows code that belongs to no file.
static bool run_generated(struct pp_test_run *run, uint8_t *memory, uint32_t version) {
    memset(memory, 0x90, 64U);
    write_version(memory + 64U, version);
    (void)FlushInstructionCache(GetCurrentProcess(), memory, 64U + PP_CODE_SIZE);
    return pp_test_check(run, call(memory) == result_of_version(version),
                         "block_cache: code written over older code gives its own result");
}

// Lets FEX write its blocks, when there is a cache, so that the next version finds the one before
// in the files.
static void settle(struct pp_test_run *run, const struct cache_run *cache) {
    if (cache != NULL) {
        (void)pp_test_check(run, pp_block_cache_settle(&cache->files),
                            "block_cache: FEX writes its blocks within a minute");
    }
}

// Takes the folder away from FEX under a new name, which stays, and counts the files in it.
static bool count_compiled(struct cache_run *cache) {
    char path[PP_BLOCK_CACHE_PATH_MAX];
    int length =
        snprintf(path, sizeof path, "%s-%u", cache->compiled_folder, (unsigned)cache->notes.runs);
    if (length < 0 || (size_t)length >= sizeof path ||
        MoveFileA(cache->compiled_folder, path) == FALSE) {
        return false;
    }
    char search[PP_BLOCK_CACHE_PATH_MAX];
    length = snprintf(search, sizeof search, "%s\\*", path);
    if (length < 0 || (size_t)length >= sizeof search) {
        return false;
    }
    WIN32_FIND_DATAA entry;
    HANDLE find = FindFirstFileA(search, &entry);
    if (find == INVALID_HANDLE_VALUE) {
        return false;
    }
    do {
        // The folder itself and the one above it are in the list too.
        if ((entry.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0U) {
            cache->compiled++;
        }
    } while (FindNextFileA(find, &entry) != FALSE);
    return FindClose(find) != FALSE;
}

static uint32_t call_functions(void) {
    uint32_t sum = 1U;
    for (size_t index = 0; index < PP_CACHE_FUNCTIONS; index++) {
        sum = rotate(sum, 4U) ^ k_functions[index](sum);
    }
    return sum;
}

static uint32_t call_and_count(struct pp_test_run *run, struct cache_run *cache) {
    if (cache == NULL || cache->compiled_folder == NULL) {
        return call_functions();
    }
    (void)pp_test_check(run, CreateDirectoryA(cache->compiled_folder, NULL) != FALSE,
                        "block_cache: a new folder for the blocks that FEX compiles");
    const uint32_t sum = call_functions();
    (void)pp_test_check(run, count_compiled(cache),
                        "block_cache: the blocks that FEX compiled are counted");
    return sum;
}

static void run_code(struct pp_test_run *run, struct cache_run *cache) {
    const uint32_t sum = call_and_count(run, cache);
    pp_test_line(run, "block_cache: %u functions give %08x", (unsigned)PP_CACHE_FUNCTIONS,
                 (unsigned)sum);

    // The first run uses the versions 1 and 2, the second 3 and 4, and so on.
    const uint32_t version = cache != NULL ? (cache->notes.runs * 2U) - 1U : 1U;
    char path[PP_BLOCK_CACHE_PATH_MAX];
    DWORD size = 0;
    const DWORD length = GetModuleFileNameA(NULL, path, sizeof path);
    uint8_t *program = length != 0U && length < sizeof path ? read_file(path, &size) : NULL;
    uint8_t *memory =
        VirtualAlloc(NULL, PP_GENERATED_SIZE, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
    if (program == NULL || memory == NULL) {
        (void)pp_test_check(run, false, "block_cache: the program's file and memory for code");
    } else {
        bool changed = run_changed_file(run, program, size, version);
        bool generated = run_generated(run, memory, version);
        settle(run, cache);
        if (!run_changed_file(run, program, size, version + 1U)) {
            changed = false;
        }
        if (!run_generated(run, memory, version + 1U)) {
            generated = false;
        }
        pp_test_line(run, "block_cache: a changed program: %s", pp_test_verdict(changed));
        pp_test_line(run, "block_cache: code written over older code: %s",
                     pp_test_verdict(generated));
    }
    free(program);
    if (memory != NULL) {
        (void)VirtualFree(memory, 0U, MEM_RELEASE);
    }
}

// Turns every 61st byte of a part of a file over, or cuts the file to that part.
static bool damage_file(const char *path, size_t first, size_t end) {
    DWORD size = 0;
    uint8_t *bytes = read_file(path, &size);
    if (bytes == NULL) {
        return false;
    }
    for (size_t index = first; index < end && index < size; index += PP_CACHE_DAMAGE_DISTANCE) {
        bytes[index] ^= 0xFFU;
    }
    const bool written = write_file(path, bytes, size, false);
    free(bytes);
    return written;
}

static bool cut_file(const char *path, unsigned part) {
    DWORD size = 0;
    uint8_t *bytes = read_file(path, &size);
    if (bytes == NULL) {
        return false;
    }
    // The parts of the index are all even, so an odd number of bytes cuts one of its entries.
    const bool written = write_file(path, bytes, part == 0U ? 0U : (size / part) | 1U, true);
    free(bytes);
    return written;
}

static bool leave_files(const struct pp_block_cache *files, enum cache_leave leave) {
    switch (leave) {
    case PP_LEAVE_DATA_DAMAGED:
        return damage_file(files->data, PP_CACHE_START, SIZE_MAX);
    case PP_LEAVE_DATA_CUT:
        return cut_file(files->data, 2U);
    case PP_LEAVE_DATA_EMPTY:
        return cut_file(files->data, 0U);
    case PP_LEAVE_INDEX_DAMAGED:
        return damage_file(files->index, PP_CACHE_START, SIZE_MAX);
    case PP_LEAVE_INDEX_CUT:
        return cut_file(files->index, 2U);
    case PP_LEAVE_STARTS_DAMAGED:
        if (!damage_file(files->data, 0U, 1U)) {
            return false;
        }
        return damage_file(files->index, 0U, 1U);
    default:
        return true;
    }
}

// Reads the notes and finds the files, which FEX made before the program started.
static bool begin_run(struct pp_test_run *run, const char *folder, struct cache_run *cache) {
    if (!pp_test_check(run, pp_kept_notes_read(&cache->notes, sizeof cache->notes),
                       "block_cache: the notes of the run before") ||
        !pp_test_check(run, pp_block_cache_find(folder, &cache->files),
                       "block_cache: FEX has its files in the folder")) {
        return false;
    }
    cache->notes.runs++;
    cache->index_at_start = pp_block_cache_size(cache->files.index);
    return true;
}

// Whether FEX did with the files what it must: the index holds an entry for every block.
static bool index_is_right(const struct cache_run *cache, enum cache_found found, uint64_t end) {
    const uint64_t full = cache->notes.index_size;
    if (full < PP_CACHE_INDEX_MIN) {
        return false;
    }
    if (found == PP_FOUND_DAMAGED) {
        return true;
    }
    if (found == PP_FOUND_NEW) {
        // How much the index holds before main depends on the program. The functions run after
        // that, and a new cache gets all their blocks, while a kept one hardly grows.
        if (end < cache->index_at_start || end - cache->index_at_start < PP_CACHE_INDEX_MIN) {
            return false;
        }
        return end >= full / 2U;
    }
    if (cache->index_at_start < full / 2U) {
        return false;
    }
    return end - cache->index_at_start < full / 4U;
}

// Whether FEX took the functions from a kept cache, and compiled them all when there was none or
// when their blocks were damaged.
static bool compiled_is_right(const struct cache_run *cache, enum cache_found found) {
    if (cache->compiled_folder == NULL) {
        return true;
    }
    if (found == PP_FOUND_KEPT) {
        return cache->compiled < PP_CACHE_COMPILED_MAX;
    }
    return cache->compiled >= PP_CACHE_FUNCTIONS;
}

static void end_run(struct pp_test_run *run, struct cache_run *cache) {
    settle(run, cache);
    const size_t step = cache->notes.runs - 1U;
    if (step >= PP_CACHE_STEPS) {
        (void)pp_test_check(run, false, "block_cache: at most nine runs in one prefix");
        return;
    }
    const uint64_t end = pp_block_cache_size(cache->files.index);
    if (step == 0U) {
        cache->notes.index_size = end;
    }
    char compiled[32] = "";
    if (cache->compiled_folder != NULL) {
        (void)snprintf(compiled, sizeof compiled, "; %u blocks compiled", cache->compiled);
    }
    pp_test_line(run, "block_cache: run %u, %s: the index had %llu bytes and has %llu%s",
                 (unsigned)cache->notes.runs, k_steps[step].name,
                 (unsigned long long)cache->index_at_start, (unsigned long long)end, compiled);
    (void)pp_test_check(run, index_is_right(cache, k_steps[step].found, end),
                        "block_cache: FEX keeps a sound cache and begins a new one otherwise");
    (void)pp_test_check(run, compiled_is_right(cache, k_steps[step].found),
                        "block_cache: FEX uses the blocks of a kept cache and compiles all others");
    (void)pp_test_check(run, leave_files(&cache->files, k_steps[step].leave),
                        "block_cache: the files for the next run");
    (void)pp_test_check(run, pp_kept_notes_write(&cache->notes, sizeof cache->notes),
                        "block_cache: the notes for the next run");
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"block_cache", 0U, false};
    pp_test_line(&run, "block_cache: an %s build", PP_TEST_ARCHITECTURE);
    if (!pp_test_check(&run, argc <= 3,
                       "block_cache: the arguments are the cache's folder and one for the blocks "
                       "that FEX compiles")) {
        return pp_test_finish(&run, 0);
    }
    static struct cache_run cache;
    cache.compiled_folder = argc == 3 ? argv[2] : NULL;
    if (argc == 1) {
        run_code(&run, NULL);
    } else if (begin_run(&run, argv[1], &cache)) {
        run_code(&run, &cache);
        end_run(&run, &cache);
    }
    return pp_test_finish(&run, 0);
}
