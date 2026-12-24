// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "loader_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// How many bytes of the program's file and of its mapped image the report reads as headers. The
// DOS header and the NT headers of every program of ours lie within the first 1 KiB, and so does
// the first page of the image that the loader mapped.
#define PP_LOADER_HEADER_BYTES 1024U

#ifdef __x86_64__
#define PP_LOADER_MACHINE IMAGE_FILE_MACHINE_AMD64
#else
#define PP_LOADER_MACHINE IMAGE_FILE_MACHINE_I386
#endif

// What the report reads of one copy of the headers, whichever of the two formats it has: PE32 for
// i686 and PE32+ for x86-64.
struct image_facts {
    WORD machine;
    WORD characteristics;
    DWORD section_alignment;
    DWORD image_size;
    ULONGLONG image_base;
    IMAGE_DATA_DIRECTORY relocations;
};

// Whether count bytes start at offset in a buffer of size bytes.
static bool holds(size_t size, size_t offset, size_t count) {
    if (offset > size) {
        return false;
    }
    return count <= size - offset;
}

static void facts_of_pe32(const IMAGE_NT_HEADERS32 *headers, struct image_facts *facts) {
    const IMAGE_OPTIONAL_HEADER32 *optional = &headers->OptionalHeader;
    facts->machine = headers->FileHeader.Machine;
    facts->characteristics = headers->FileHeader.Characteristics;
    facts->section_alignment = optional->SectionAlignment;
    facts->image_size = optional->SizeOfImage;
    facts->image_base = optional->ImageBase;
    if (optional->NumberOfRvaAndSizes > IMAGE_DIRECTORY_ENTRY_BASERELOC) {
        facts->relocations = optional->DataDirectory[IMAGE_DIRECTORY_ENTRY_BASERELOC];
    }
}

static void facts_of_pe32_plus(const IMAGE_NT_HEADERS64 *headers, struct image_facts *facts) {
    const IMAGE_OPTIONAL_HEADER64 *optional = &headers->OptionalHeader;
    facts->machine = headers->FileHeader.Machine;
    facts->characteristics = headers->FileHeader.Characteristics;
    facts->section_alignment = optional->SectionAlignment;
    facts->image_size = optional->SizeOfImage;
    facts->image_base = optional->ImageBase;
    if (optional->NumberOfRvaAndSizes > IMAGE_DIRECTORY_ENTRY_BASERELOC) {
        facts->relocations = optional->DataDirectory[IMAGE_DIRECTORY_ENTRY_BASERELOC];
    }
}

// Reads the PE32+ headers at offset, when that is what lies there. The bytes are copied before
// they are read, because the NT headers need not lie where their structure is aligned.
static bool read_pe32_plus(const unsigned char *bytes, size_t size, size_t offset,
                           struct image_facts *facts) {
    IMAGE_NT_HEADERS64 headers;
    if (!holds(size, offset, sizeof headers)) {
        return false;
    }
    memcpy(&headers, bytes + offset, sizeof headers);
    if (headers.Signature != IMAGE_NT_SIGNATURE ||
        headers.OptionalHeader.Magic != IMAGE_NT_OPTIONAL_HDR64_MAGIC) {
        return false;
    }
    facts_of_pe32_plus(&headers, facts);
    return true;
}

// Reads the PE32 headers at offset, when that is what lies there.
static bool read_pe32(const unsigned char *bytes, size_t size, size_t offset,
                      struct image_facts *facts) {
    IMAGE_NT_HEADERS32 headers;
    if (!holds(size, offset, sizeof headers)) {
        return false;
    }
    memcpy(&headers, bytes + offset, sizeof headers);
    if (headers.Signature != IMAGE_NT_SIGNATURE ||
        headers.OptionalHeader.Magic != IMAGE_NT_OPTIONAL_HDR32_MAGIC) {
        return false;
    }
    facts_of_pe32(&headers, facts);
    return true;
}

// Reads the headers at the start of size bytes: the DOS header, which names the NT headers, and
// those of either format. Returns false when they are not valid.
static bool read_facts(const unsigned char *bytes, size_t size, struct image_facts *facts) {
    memset(facts, 0, sizeof *facts);
    IMAGE_DOS_HEADER dos;
    if (!holds(size, 0U, sizeof dos)) {
        return false;
    }
    memcpy(&dos, bytes, sizeof dos);
    if (dos.e_magic != IMAGE_DOS_SIGNATURE || dos.e_lfanew <= 0) {
        return false;
    }
    const size_t offset = (size_t)dos.e_lfanew;
    if (read_pe32_plus(bytes, size, offset, facts)) {
        return true;
    }
    return read_pe32(bytes, size, offset, facts);
}

// Reads the first size bytes of the running program's file into buffer, and returns how many it
// got; 0 when the file cannot be opened or read. The path stays here: no line holds a path.
static DWORD read_own_file(void *buffer, DWORD size) {
    WCHAR path[MAX_PATH];
    const DWORD length = GetModuleFileNameW(NULL, path, MAX_PATH);
    if (length == 0U || length >= MAX_PATH) {
        return 0U;
    }
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return 0U;
    }
    DWORD done = 0U;
    const BOOL read = ReadFile(file, buffer, size, &done, NULL);
    (void)CloseHandle(file);
    if (read == FALSE) {
        return 0U;
    }
    return done;
}

static const char *machine_name(WORD machine) {
    switch (machine) {
    case IMAGE_FILE_MACHINE_AMD64:
        return "x86-64";
    case IMAGE_FILE_MACHINE_I386:
        return "i686";
    default:
        return "unknown";
    }
}

static bool has_relocations(const struct image_facts *facts) {
    return facts->relocations.Size != 0U;
}

static const char *relocations_text(const struct image_facts *facts) {
    if (has_relocations(facts)) {
        return "present";
    }
    return "none";
}

#ifdef __i386__
static const char *yes_no(bool value) {
    if (value) {
        return "yes";
    }
    return "no";
}
#endif

// Reads the headers at the start of the program's file.
static bool read_file_headers(struct pp_test_run *run, struct image_facts *file) {
    unsigned char bytes[PP_LOADER_HEADER_BYTES];
    const DWORD count = read_own_file(bytes, sizeof bytes);
    if (!pp_test_check(run, count > 0U, "the program's file can be read")) {
        return false;
    }
    return pp_test_check(run, read_facts(bytes, count, file), "the file starts with valid headers");
}

// Reads the headers at the start of the image that the loader mapped.
static bool read_image_headers(struct pp_test_run *run, HMODULE module,
                               struct image_facts *memory) {
    // The check is repeated as a branch of its own, which the static analysis can follow.
    pp_test_check(run, module != NULL, "the program has a module handle");
    if (module == NULL) {
        return false;
    }
    const unsigned char *image = (const unsigned char *)module;
    return pp_test_check(run, read_facts(image, PP_LOADER_HEADER_BYTES, memory),
                         "the mapped image starts with valid headers");
}

// What lies where a moved image wanted to be. On a Mac the system itself has something there in 3
// to 4 of 100 starts, before anything of ours runs (docs/design/runtime-ios.md section 6.3). Wine
// knows nothing of it, so the range reads as free and yet gives no memory, and the loader did as
// it should. In the two other cases it did not.
static const char *what_is_at_the_base(const struct image_facts *file) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the header gives the base as a number.
    void *base = (void *)(uintptr_t)file->image_base;
    MEMORY_BASIC_INFORMATION there;
    if (VirtualQuery(base, &there, sizeof there) == 0U || there.State != MEM_FREE ||
        there.RegionSize < file->image_size) {
        return "something of this process is there";
    }
    void *range = VirtualAlloc(base, file->image_size, MEM_RESERVE, PAGE_NOACCESS);
    if (range == NULL) {
        return "the system has something there";
    }
    (void)VirtualFree(range, 0U, MEM_RELEASE);
    return "nothing is there";
}

static void print_facts(struct pp_test_run *run, const char *area, const struct image_facts *file,
                        ULONGLONG loaded_at) {
    pp_test_line(run, "%s: machine: %s (0x%04X)", area, machine_name(file->machine),
                 (unsigned)file->machine);
    pp_test_line(run, "%s: image base: 0x%llx", area, (unsigned long long)file->image_base);
    pp_test_line(run, "%s: relocation directory: %s", area, relocations_text(file));
    if (loaded_at == file->image_base) {
        pp_test_line(run, "%s: loaded at its preferred base: yes", area);
    } else {
        pp_test_line(run, "%s: loaded at its preferred base: no, at 0x%llx: %s", area,
                     (unsigned long long)loaded_at, what_is_at_the_base(file));
    }
}

// What the linker was asked for: a relocatable program has a relocation directory and its file
// header does not say that the relocations are stripped, and a fixed-base program is the reverse.
static void check_kind(struct pp_test_run *run, enum pp_loader_kind kind,
                       const struct image_facts *file) {
    const bool stripped = (file->characteristics & IMAGE_FILE_RELOCS_STRIPPED) != 0U;
    if (kind == PP_LOADER_FIXED_BASE) {
        pp_test_check(run, file->relocations.Size == 0U,
                      "a fixed-base program has no relocation directory");
        pp_test_check(run, stripped,
                      "the file header of a fixed-base program says that its relocations are "
                      "stripped");
    } else {
        pp_test_check(run, file->relocations.Size != 0U,
                      "a relocatable program has a relocation directory");
        pp_test_check(run, (file->characteristics & IMAGE_FILE_RELOCS_STRIPPED) == 0U,
                      "the file header of a relocatable program does not say that its relocations "
                      "are stripped");
    }
}

// The headers must agree with each other and with how the program was built. Prints the verdict.
static bool check_facts(struct pp_test_run *run, const char *area, enum pp_loader_kind kind,
                        const struct image_facts *file, const struct image_facts *memory,
                        ULONGLONG loaded_at) {
    const unsigned failures = run->failures;
    pp_test_check(run, file->machine == PP_LOADER_MACHINE,
                  "the machine type in the file is the one that the program was built for");
    pp_test_check(run, memory->machine == file->machine,
                  "the machine type of the image is the file's");
    pp_test_check(run, memory->section_alignment == file->section_alignment,
                  "the section alignment of the image is the file's");
    pp_test_check(run, memory->relocations.VirtualAddress == file->relocations.VirtualAddress,
                  "the relocation directory of the image starts where the file's does");
    pp_test_check(run, memory->relocations.Size == file->relocations.Size,
                  "the relocation directory of the image is as large as the file's");
    check_kind(run, kind, file);
    // A loader moves an image by applying its relocations, so one without them can only have
    // been mapped at its preferred base.
    if (!has_relocations(file)) {
        pp_test_check(run, loaded_at == file->image_base,
                      "a program without relocations is mapped at its preferred base");
    }
    const bool passed = run->failures == failures;
    pp_test_line(run, "%s: the headers of the file and of the image agree with the build: %s", area,
                 pp_test_verdict(passed));
    return passed;
}

// Pointers in the program's data, each to an object of its own. They are stored in the image as
// absolute addresses, so each holds the right address only when the image sits where the linker
// assumed, or when the loader applied the relocations that moved it. The array is volatile, so
// that the compiler cannot compare the addresses at build time.
#define PP_LOADER_OBJECTS 4U

static unsigned char g_objects[PP_LOADER_OBJECTS];
static unsigned char *volatile g_pointers[PP_LOADER_OBJECTS] = {
    &g_objects[0],
    &g_objects[1],
    &g_objects[2],
    &g_objects[3],
};

static bool check_pointers(struct pp_test_run *run, const char *area) {
    bool holds_addresses = true;
    for (size_t index = 0U; index < PP_LOADER_OBJECTS; index++) {
        if (g_pointers[index] != &g_objects[index]) {
            holds_addresses = false;
        }
    }
    pp_test_check(run, holds_addresses,
                  "each pointer in the image's data holds the address of its object");
    pp_test_line(run,
                 "%s: the pointers in the image's data hold the addresses of their objects: %s",
                 area, pp_test_verdict(holds_addresses));
    return holds_addresses;
}

#ifdef __i386__

// i686 programs are linked large address aware, so that they may use the memory above 2 GiB, as
// the 32-bit games that this runtime is for do. The size of the blocks that the check takes from
// the top of the address space, the page size that it protects, and the first address above 2 GiB.
#define PP_LOADER_HIGH_BYTES ((SIZE_T)1U << 20U)
#define PP_LOADER_HIGH_WORDS (PP_LOADER_HIGH_BYTES / sizeof(uint32_t))
#define PP_LOADER_PAGE 4096U
#define PP_LOADER_TWO_GIB ((uintptr_t)0x80000000U)

// Where the forms of access are tried: from this word of a block on, every this many words.
#define PP_LOADER_FORM_FIRST 1U
#define PP_LOADER_FORM_STEP 997U

// The word at an index of a block, different for each index, so that a word read from another
// place shows.
static uint32_t word_at(size_t index) { return ((uint32_t)index * 2654435761U) ^ 0x5a5a5a5aU; }

// One instruction for each form of address: a base register, a base and a displacement of each
// sign, and a base with a scaled index. An emulator that builds the address of an i686 program
// as a signed value, or as one of 64 bits, goes wrong when the base has its top bit set. Each reads
// the word that the form's address names.
// NOLINTBEGIN(portability-no-assembler): the test needs each instruction as written.
static uint32_t read_through_base(const uint32_t *address) {
    uint32_t value = 0U;
    __asm__ volatile("movl (%1), %0" : "=r"(value) : "r"(address) : "memory");
    return value;
}

static uint32_t read_with_positive_displacement(const uint32_t *address) {
    uint32_t value = 0U;
    __asm__ volatile("movl 4(%1), %0" : "=r"(value) : "r"(address) : "memory");
    return value;
}

static uint32_t read_with_negative_displacement(const uint32_t *address) {
    uint32_t value = 0U;
    __asm__ volatile("movl -4(%1), %0" : "=r"(value) : "r"(address) : "memory");
    return value;
}

static uint32_t read_with_scaled_index(const uint32_t *words, size_t index) {
    uint32_t value = 0U;
    __asm__ volatile("movl (%1,%2,4), %0" : "=r"(value) : "r"(words), "r"(index) : "memory");
    return value;
}
// NOLINTEND(portability-no-assembler)

static bool words_are_right(const uint32_t *words) {
    for (size_t index = 0U; index < PP_LOADER_HIGH_WORDS; index++) {
        if (words[index] != word_at(index)) {
            return false;
        }
    }
    return true;
}

static bool forms_are_right(const uint32_t *words) {
    for (size_t index = PP_LOADER_FORM_FIRST; index + 1U < PP_LOADER_HIGH_WORDS;
         index += PP_LOADER_FORM_STEP) {
        const uint32_t *at = words + index;
        if (read_through_base(at) != word_at(index) ||
            read_with_positive_displacement(at) != word_at(index + 1U) ||
            read_with_negative_displacement(at) != word_at(index - 1U) ||
            read_with_scaled_index(words, index) != word_at(index)) {
            return false;
        }
    }
    return true;
}

// Whether the system reports the page at the start of the block as committed, with the
// protection that the caller expects, and as the start of its allocation.
static bool block_is_reported(const uint32_t *words, DWORD protection) {
    MEMORY_BASIC_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (VirtualQuery(words, &information, sizeof information) != sizeof information) {
        return false;
    }
    if (information.BaseAddress != words || information.AllocationBase != words) {
        return false;
    }
    if (information.State != MEM_COMMIT || information.Protect != protection) {
        return false;
    }
    return information.RegionSize >= PP_LOADER_PAGE;
}

// Makes the first page of the block read-only and writable again, with a query in between.
static bool protection_changes(uint32_t *words) {
    DWORD before = 0U;
    if (VirtualProtect(words, PP_LOADER_PAGE, PAGE_READONLY, &before) == FALSE) {
        return false;
    }
    const bool reported = block_is_reported(words, PAGE_READONLY);
    DWORD after = 0U;
    const BOOL restored = VirtualProtect(words, PP_LOADER_PAGE, PAGE_READWRITE, &after);
    if (before != PAGE_READWRITE || restored == FALSE) {
        return false;
    }
    if (after != PAGE_READONLY) {
        return false;
    }
    return reported;
}

// Reads the start of the program's file into a block above 2 GiB, which hands ReadFile a buffer
// whose address has its top bit set, and compares it with the same read into this stack.
static bool file_is_read_above_2_gib(uint32_t *words) {
    unsigned char low[PP_LOADER_PAGE];
    const DWORD expected = read_own_file(low, sizeof low);
    const DWORD got = read_own_file(words, sizeof low);
    if (expected == 0U || got != expected) {
        return false;
    }
    return memcmp(low, words, expected) == 0;
}

// A block of committed memory from the top of the address space: VirtualAlloc with MEM_TOP_DOWN
// searches from the highest address down, so a program that may use addresses above 2 GiB gets
// one there.
static uint32_t *take_block_from_the_top(void) {
    return VirtualAlloc(NULL, PP_LOADER_HIGH_BYTES, MEM_RESERVE | MEM_COMMIT | MEM_TOP_DOWN,
                        PAGE_READWRITE);
}

// The checks on two blocks above 2 GiB, which the caller frees.
static void check_blocks(struct pp_test_run *run, uint32_t *first, uint32_t *second) {
    pp_test_check(run, (uintptr_t)first >= PP_LOADER_TWO_GIB,
                  "VirtualAlloc with MEM_TOP_DOWN gives the first block above 2 GiB");
    pp_test_check(run, (uintptr_t)second >= PP_LOADER_TWO_GIB,
                  "VirtualAlloc with MEM_TOP_DOWN gives the second block above 2 GiB");
    for (size_t index = 0U; index < PP_LOADER_HIGH_WORDS; index++) {
        first[index] = word_at(index);
    }
    pp_test_check(run, words_are_right(first),
                  "the words written to a block above 2 GiB read back");
    pp_test_check(run, forms_are_right(first),
                  "a base, a displacement of either sign and a scaled index reach the words of a "
                  "block above 2 GiB");
    pp_test_check(run, block_is_reported(first, PAGE_READWRITE),
                  "VirtualQuery reports the block above 2 GiB");
    pp_test_check(run, protection_changes(first),
                  "VirtualProtect changes the protection of the block above 2 GiB");
    memcpy(second, first, PP_LOADER_HIGH_BYTES);
    pp_test_check(run, words_are_right(second), "memcpy copies a block above 2 GiB to another");
    pp_test_check(run, file_is_read_above_2_gib(second),
                  "ReadFile fills a buffer above 2 GiB with what it reads");
}

// Uses the memory above 2 GiB in the ways that an emulator of i686 programs can get wrong, and
// prints the verdict.
static bool check_high_memory(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    SYSTEM_INFO info;
    memset(&info, 0, sizeof info);
    GetSystemInfo(&info);
    pp_test_check(run, (uintptr_t)info.lpMaximumApplicationAddress >= PP_LOADER_TWO_GIB,
                  "the highest address of the program lies above 2 GiB");
    uint32_t *first = take_block_from_the_top();
    uint32_t *second = take_block_from_the_top();
    pp_test_check(run, first != NULL, "VirtualAlloc gives a first block from the top");
    pp_test_check(run, second != NULL, "VirtualAlloc gives a second block from the top");
    if (first != NULL && second != NULL) {
        check_blocks(run, first, second);
    }
    if (first != NULL) {
        pp_test_check(run, VirtualFree(first, 0U, MEM_RELEASE) != FALSE,
                      "the first block above 2 GiB can be freed");
    }
    if (second != NULL) {
        pp_test_check(run, VirtualFree(second, 0U, MEM_RELEASE) != FALSE,
                      "the second block above 2 GiB can be freed");
    }
    const bool passed = run->failures == failures;
    pp_test_line(run,
                 "%s: two blocks of 1 MiB above 2 GiB, written, read in four forms of address, "
                 "queried, protected, copied and filled by ReadFile: %s",
                 area, pp_test_verdict(passed));
    return passed;
}

static bool check_large_address_aware(struct pp_test_run *run, const char *area,
                                      const struct image_facts *file) {
    const bool aware = (file->characteristics & IMAGE_FILE_LARGE_ADDRESS_AWARE) != 0U;
    pp_test_check(run, aware, "the program is linked large address aware");
    pp_test_line(run, "%s: large address aware: %s", area, yes_no(aware));
    return aware;
}

#endif

bool pp_loader_report(struct pp_test_run *run, const char *area, enum pp_loader_kind kind) {
    const unsigned failures = run->failures;
    const HMODULE module = GetModuleHandleW(NULL);
    struct image_facts file;
    struct image_facts memory;
    memset(&file, 0, sizeof file);
    memset(&memory, 0, sizeof memory);
    if (!read_file_headers(run, &file) || !read_image_headers(run, module, &memory)) {
        pp_test_line(run, "%s: reading the headers of the program: %s", area,
                     pp_test_verdict(false));
        return false;
    }
    const ULONGLONG loaded_at = (ULONGLONG)(uintptr_t)module;
    print_facts(run, area, &file, loaded_at);
#ifdef __i386__
    check_large_address_aware(run, area, &file);
#endif
    check_facts(run, area, kind, &file, &memory, loaded_at);
    check_pointers(run, area);
#ifdef __i386__
    check_high_memory(run, area);
#endif
    return run->failures == failures;
}
