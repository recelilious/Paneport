// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// process_identity.exe: Windows processes that run in one session at the same time, neither of
// which started the other (S8.1.2). The harness starts the program twice (the member
// "second_process" of a case, tests/runtime/README.md). Each instance must have a PEB, TEBs, an
// environment, a current folder, loaded modules, open files, variables and a fault handler of its
// own, and must find the named objects of the other. The two meet through a named section and two
// named events, which the one that comes first makes. The arguments name the plan and the side:
//
//   together first, together second
//       Both sides take the same steps at the same time: each sets up its own state under the same
//       names as the other, waits until the other has done so too, and then finds its own state
//       unchanged. Case process_identity.
//   first-leaves first, first-leaves second, and the same with second-leaves
//       After the same steps one side ends, with its files open and its memory allocated. The
//       other side has a thread that allocates, frees and reads a file all the while. It sees the
//       end and the exit code, waits until the memory of the other is gone, and finds all that is
//       its own unchanged. Cases process_first_ends and process_second_ends.
//   relaunch N, relaunch visitor
//       The first program sets up its state and waits for N visitors, which come one after
//       another. Each visitor finds nothing of an earlier one, sets up a state of its own, waits
//       until the first program has checked its own, and ends as the leaving side does. Before
//       it answers a visitor, the first program waits until nothing is left of the earlier ones.
//       The harness starts a visitor as soon as the last one has ended, when the runtime may
//       still have that one's memory, and this plan is about what a new process finds and not
//       about how fast the runtime cleans up. Case process_launches, with N = 70.
//
// The first side exits with 3, the second side and each visitor with 5, so that the exit codes
// cannot be mixed up unseen; a failed check gives 1. The runtime's single-process mode keeps every
// process in one address space. The program finds that out, by reading the variable of the other
// side at its address, and prints it. Only there must the addresses of the two differ, and is there
// memory of the other whose end can be seen: Windows gives two processes the same addresses.
//
// Every wait is bounded, and a timeout is a failed check that names it. The names of the kernel
// objects are fixed, because each run of the harness has a session of its own.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <winternl.h>

// For the harness's call alone: the program does not link thread_places.c, which needs user32.
#include "thread_places.h"

#define PP_IDENTITY_FIRST_EXIT_CODE 3
#define PP_IDENTITY_SECOND_EXIT_CODE 5

// How long a side waits for the other, which may have a start of the program before it; how long
// the second thread waits for its release, which is the longest that a case may take; and the step
// of a poll.
#define PP_IDENTITY_WAIT_MS 60000U
#define PP_IDENTITY_THREAD_WAIT_MS 3600000U
#define PP_IDENTITY_POLL_MS 10U

// How long the first program waits until nothing is left of the visitors that have ended. The
// visitor that is there waits longer for its answer, so the first program can still say what is
// left.
#define PP_IDENTITY_CLEANUP_MS 30000U

#define PP_IDENTITY_MAX_VISITORS 200U
#define PP_IDENTITY_FILES 32U
#define PP_IDENTITY_TEXT_SIZE 32U
#define PP_IDENTITY_MEMORY_SIZE 1048576U
#define PP_IDENTITY_BUSY_SIZE 262144U

// The pages that fault lie apart by the allocation granularity, which is a multiple of every page
// size that a host of the runtime has.
#define PP_IDENTITY_FAULT_STRIDE 65536U
#define PP_IDENTITY_FAULTS 32U
#define PP_IDENTITY_FAULT_SIZE ((size_t)PP_IDENTITY_FAULTS * PP_IDENTITY_FAULT_STRIDE)

// The variable that both sides set, each to its own name.
#define PP_IDENTITY_VARIABLE "PANEPORT_IDENTITY"

// The file that each side keeps in its current folder, under one name.
#define PP_IDENTITY_FILE "own.txt"

// What s_value holds in a program that has just started.
#define PP_IDENTITY_FRESH_VALUE 0x5041ULL

// What a side is called, in its folder, its variable and its lines; the module that it loads,
// which neither the program nor its imports need; and its exit code.
struct side {
    const char *name;
    const char *variable;
    const char *folder;
    const char *module;
    int exit_code;
};

static const struct side k_first = {
    .name = "first",
    .variable = "PANEPORT_IDENTITY_FIRST",
    .folder = "identity-first",
    .module = "version.dll",
    .exit_code = PP_IDENTITY_FIRST_EXIT_CODE,
};

static const struct side k_second = {
    .name = "second",
    .variable = "PANEPORT_IDENTITY_SECOND",
    .folder = "identity-second",
    .module = "psapi.dll",
    .exit_code = PP_IDENTITY_SECOND_EXIT_CODE,
};

// The addresses that the two sides compare.
enum address {
    ADDRESS_PEB,
    ADDRESS_LOADER_DATA,
    ADDRESS_MAIN_TEB,
    ADDRESS_THREAD_TEB,
    ADDRESS_HEAP,
    ADDRESS_PROGRAM,
    ADDRESS_NTDLL,
    ADDRESS_VARIABLE,
    ADDRESS_COUNT,
};

// The steps at which the two sides wait for each other.
enum step {
    STEP_STARTED = 1,
    STEP_EVENT_MADE,
    STEP_SET_UP,
    STEP_CHECKED,
    STEP_FAULTED,
    // A side that is done, or gave up, holds the other up no longer.
    STEP_GONE,
};

// What a side tells the other of itself.
struct card {
    volatile LONG step;
    DWORD process_id;
    DWORD thread_ids[2];
    const void *addresses[ADDRESS_COUNT];
    ULONGLONG value;
    DWORD files[PP_IDENTITY_FILES];
    char start_folder[MAX_PATH];
};

// The section that both sides map.
struct table {
    struct card cards[2];
    // How many visitors have come, and to how many the first program has answered.
    volatile LONG visitors;
    volatile LONG answered;
};

// This side's view of the meeting. The events wake the first side and the second.
struct meeting {
    struct pp_test_run *run;
    const struct side *side;
    const struct side *other_side;
    struct table *table;
    struct card *card;
    struct card *other;
    // The name of the section goes with its last handle, though a view would keep its memory, so
    // the handle stays open to the end of the process.
    HANDLE section;
    HANDLE wake;
    HANDLE wake_other;
    bool one_address_space;
};

// What a side sets up, to find it unchanged later.
struct own_state {
    DWORD slot;
    HANDLE thread;
    HANDLE thread_ready;
    HANDLE thread_release;
    const void *thread_teb;
    HANDLE files[PP_IDENTITY_FILES];
    unsigned char *memory;
    unsigned char *block;
};

// A variable of the program, whose address the other side gets.
static volatile ULONGLONG s_value = PP_IDENTITY_FRESH_VALUE;

// The pages that fault, and how often the handler was asked about them.
static unsigned char *s_fault_pages;
static volatile LONG s_faults;

// The markers whose addresses the two threads keep in one thread slot.
static char s_main_marker;
static char s_thread_marker;

static void format_text(char *text, size_t size, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

static void format_text(char *text, size_t size, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(text, size, format, arguments);
    va_end(arguments);
    if (length < 0 || (size_t)length >= size) {
        text[0] = '\0';
    }
}

static void close_handle(HANDLE handle) {
    if (handle != NULL && handle != INVALID_HANDLE_VALUE) {
        (void)CloseHandle(handle);
    }
}

static LONG read_long(volatile LONG *value) { return InterlockedCompareExchange(value, 0, 0); }

static bool matches(const char *text, const char *expected) { return strcmp(text, expected) == 0; }

// ---- The meeting ----

static HANDLE open_event(const char *name) {
    char full[64];
    format_text(full, sizeof full, "Local\\paneport-identity-%s", name);
    return CreateEventA(NULL, FALSE, FALSE, full);
}

// Makes the section and the events, or opens them when the other side has made them.
static bool open_meeting(struct meeting *meeting, struct pp_test_run *run, bool first) {
    memset(meeting, 0, sizeof *meeting);
    meeting->run = run;
    meeting->side = first ? &k_first : &k_second;
    meeting->other_side = first ? &k_second : &k_first;
    meeting->section =
        CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                           (DWORD)sizeof(struct table), "Local\\paneport-identity-table");
    if (!pp_test_check(run, meeting->section != NULL, "the named section is made or opened")) {
        return false;
    }
    meeting->table =
        MapViewOfFile(meeting->section, FILE_MAP_ALL_ACCESS, 0U, 0U, sizeof(struct table));
    if (meeting->table == NULL) {
        (void)pp_test_check(run, false, "the named section is mapped");
        return false;
    }
    meeting->card = &meeting->table->cards[first ? 0 : 1];
    meeting->other = &meeting->table->cards[first ? 1 : 0];
    meeting->wake = open_event(meeting->side->name);
    meeting->wake_other = open_event(meeting->other_side->name);
    return pp_test_check(run, (meeting->wake != NULL && meeting->wake_other != NULL) != 0,
                         "the two named events are made or opened");
}

// Waits until the other side has raised a counter to a value, for wait_ms at most.
static bool wait_for_count(const struct meeting *meeting, volatile LONG *counter, LONG value,
                           DWORD wait_ms) {
    const ULONGLONG deadline = GetTickCount64() + wait_ms;
    while (read_long(counter) < value) {
        const ULONGLONG now = GetTickCount64();
        if (now >= deadline ||
            WaitForSingleObject(meeting->wake, (DWORD)(deadline - now)) != WAIT_OBJECT_0) {
            return false;
        }
    }
    return true;
}

// Raises a counter that the other side waits for.
static void raise_count(const struct meeting *meeting, volatile LONG *counter, LONG value) {
    (void)InterlockedExchange(counter, value);
    (void)SetEvent(meeting->wake_other);
}

// Tells the other side that this one has come to a step, and waits until the other has come to it
// as well. what names the failure.
static bool reach(const struct meeting *meeting, enum step step, const char *what) {
    raise_count(meeting, &meeting->card->step, (LONG)step);
    return pp_test_check(
        meeting->run,
        wait_for_count(meeting, &meeting->other->step, (LONG)step, PP_IDENTITY_WAIT_MS), what);
}

// ---- The identity ----

// The second thread, which has a TEB of its own and keeps a value in the slot that the main thread
// uses too. It ends with 0 when the slot still holds its value at the end.
static DWORD WINAPI second_thread(void *argument) {
    struct own_state *own = argument;
    own->thread_teb = NtCurrentTeb();
    const bool set = TlsSetValue(own->slot, &s_thread_marker) != FALSE;
    (void)SetEvent(own->thread_ready);
    if (!set ||
        WaitForSingleObject(own->thread_release, PP_IDENTITY_THREAD_WAIT_MS) != WAIT_OBJECT_0) {
        return 1U;
    }
    return TlsGetValue(own->slot) == &s_thread_marker ? 0U : 1U;
}

static bool start_second_thread(const struct meeting *meeting, struct own_state *own) {
    own->slot = TlsAlloc();
    own->thread_ready = CreateEventA(NULL, TRUE, FALSE, NULL);
    own->thread_release = CreateEventA(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(meeting->run,
                       (own->slot != TLS_OUT_OF_INDEXES &&
                        TlsSetValue(own->slot, &s_main_marker) != FALSE) != 0,
                       "a thread slot is made and set")) {
        return false;
    }
    DWORD thread_id = 0U;
    own->thread = CreateThread(NULL, 0U, second_thread, own, 0U, &thread_id);
    meeting->card->thread_ids[1] = thread_id;
    return pp_test_check(
        meeting->run,
        (own->thread != NULL &&
         WaitForSingleObject(own->thread_ready, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0) != 0,
        "the second thread starts");
}

// Lets the second thread end, and checks its verdict on its slot.
static bool end_second_thread(const struct meeting *meeting, struct own_state *own) {
    (void)SetEvent(own->thread_release);
    DWORD verdict = 1U;
    if (own->thread != NULL &&
        WaitForSingleObject(own->thread, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0) {
        (void)GetExitCodeThread(own->thread, &verdict);
    }
    return pp_test_check(meeting->run, verdict == 0U,
                         "the second thread ends with its own value in its slot");
}

// Fills in this side's card.
static bool introduce(const struct meeting *meeting, struct own_state *own) {
    struct card *card = meeting->card;
    if (!start_second_thread(meeting, own)) {
        return false;
    }
    const TEB *teb = NtCurrentTeb();
    const PEB *peb = teb->ProcessEnvironmentBlock;
    card->process_id = GetCurrentProcessId();
    card->thread_ids[0] = GetCurrentThreadId();
    card->addresses[ADDRESS_PEB] = peb;
    card->addresses[ADDRESS_LOADER_DATA] = peb->Ldr;
    card->addresses[ADDRESS_MAIN_TEB] = teb;
    card->addresses[ADDRESS_THREAD_TEB] = own->thread_teb;
    card->addresses[ADDRESS_HEAP] = GetProcessHeap();
    card->addresses[ADDRESS_PROGRAM] = GetModuleHandleA(NULL);
    card->addresses[ADDRESS_NTDLL] = GetModuleHandleA("ntdll.dll");
    card->addresses[ADDRESS_VARIABLE] = (const void *)&s_value;
    // The process id makes the value one that the other side does not have.
    s_value = ((ULONGLONG)card->process_id << 32U) | PP_IDENTITY_FRESH_VALUE;
    card->value = s_value;
    const DWORD length = GetCurrentDirectoryA(MAX_PATH, card->start_folder);
    return pp_test_check(meeting->run, (length > 0U && length < MAX_PATH) != 0,
                         "the current folder is read");
}

// Whether this process can read the variable of the other one at its address, and finds the other
// one's value there. Both must lie in one address space for that.
static bool sees_the_other(const struct meeting *meeting) {
    ULONGLONG value = 0U;
    SIZE_T count = 0U;
    if (ReadProcessMemory(GetCurrentProcess(), meeting->other->addresses[ADDRESS_VARIABLE], &value,
                          sizeof value, &count) == FALSE) {
        return false;
    }
    return (count == sizeof value && value == meeting->other->value) != 0;
}

static bool has_own_ids(const struct meeting *meeting) {
    const struct card *card = meeting->card;
    const struct card *other = meeting->other;
    if (card->process_id == 0U || card->process_id == other->process_id) {
        return false;
    }
    for (unsigned index = 0U; index < 4U; index++) {
        const DWORD thread_id = card->thread_ids[index / 2U];
        if (thread_id == 0U || thread_id == other->thread_ids[index % 2U]) {
            return false;
        }
    }
    return card->thread_ids[0] != card->thread_ids[1];
}

// Whether no address of this side is one of the other, or NULL. Every address of a card is that of
// another object, so all of them are compared with all.
static bool has_own_addresses(const struct meeting *meeting) {
    for (unsigned index = 0U; index < ADDRESS_COUNT; index++) {
        const void *address = meeting->card->addresses[index];
        if (address == NULL) {
            return false;
        }
        for (unsigned other = 0U; other < ADDRESS_COUNT; other++) {
            if (address == meeting->other->addresses[other]) {
                return false;
            }
        }
    }
    return true;
}

// Compares the cards of the two sides, once both are filled in.
static bool compare_cards(struct meeting *meeting) {
    struct pp_test_run *run = meeting->run;
    meeting->one_address_space = sees_the_other(meeting);
    const bool own_ids =
        pp_test_check(run, has_own_ids(meeting), "the process ids and the thread ids differ");
    if (!own_ids || !meeting->one_address_space) {
        return own_ids;
    }
    return pp_test_check(run, has_own_addresses(meeting),
                         "the PEB, the TEBs, the heap, the images and the variable have addresses "
                         "of their own");
}

static void print_cards(const struct meeting *meeting) {
    pp_test_line(meeting->run, "identity: the process ids and the thread ids differ");
    if (meeting->one_address_space) {
        pp_test_line(meeting->run, "identity: both processes run in one address space");
        pp_test_line(meeting->run, "identity: PEB, TEBs, heap, images and variables have "
                                   "addresses of their own");
    } else {
        pp_test_line(meeting->run, "identity: each process runs in an address space of its own");
    }
}

// ---- An event that one side makes and the other finds ----

static void event_name(char *name, size_t size, const struct side *side) {
    format_text(name, size, "Local\\paneport-identity-made-by-%s", side->name);
}

// Makes a named event, has the other side set it, and sets the other's. Both were made after the
// two processes had started.
static bool exchange_events(const struct meeting *meeting) {
    struct pp_test_run *run = meeting->run;
    char name[64];
    event_name(name, sizeof name, meeting->side);
    HANDLE made = CreateEventA(NULL, TRUE, FALSE, name);
    if (!pp_test_check(run, (made != NULL && GetLastError() != ERROR_ALREADY_EXISTS) != 0,
                       "a named event is made") ||
        !reach(meeting, STEP_EVENT_MADE, "the other process makes its event in time")) {
        close_handle(made);
        return false;
    }
    event_name(name, sizeof name, meeting->other_side);
    HANDLE found = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    bool passed = pp_test_check(run, (found != NULL && SetEvent(found) != FALSE) != 0,
                                "the event of the other process is found by its name and set");
    close_handle(found);
    if (passed) {
        passed = pp_test_check(run, WaitForSingleObject(made, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0,
                               "the other process sets the event in time");
    }
    close_handle(made);
    return passed;
}

// ---- The state of a side ----

// The text of a file of a side: the side's name and the file's number.
static void file_text(char *text, size_t size, const struct side *side, unsigned index) {
    format_text(text, size, "%s %u", side->name, index);
}

static bool write_text(HANDLE file, const char *text) {
    DWORD written = 0U;
    const DWORD length = (DWORD)strlen(text);
    if (WriteFile(file, text, length, &written, NULL) == FALSE) {
        return false;
    }
    return written == length;
}

// Whether the file holds exactly the text, read from its start.
static bool holds_text(HANDLE file, const char *text) {
    char found[PP_IDENTITY_TEXT_SIZE];
    DWORD count = 0U;
    if (SetFilePointer(file, 0, NULL, FILE_BEGIN) != 0U ||
        ReadFile(file, found, sizeof found, &count, NULL) == FALSE) {
        return false;
    }
    return (count == strlen(text) && memcmp(found, text, count) == 0) != 0;
}

// Opens the file of the current folder that both sides have under one name, and checks that it is
// this side's.
static bool finds_own_file(const struct side *side) {
    HANDLE file = CreateFileA(PP_IDENTITY_FILE, GENERIC_READ,
                              FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL,
                              OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    const bool own = holds_text(file, side->name);
    (void)CloseHandle(file);
    return own;
}

// Goes into a folder of its own and makes a file there, by a name without a folder.
static bool enter_folder(const struct meeting *meeting) {
    const struct side *side = meeting->side;
    // The folder of an earlier visitor may be there still.
    (void)CreateDirectoryA(side->folder, NULL);
    if (!pp_test_check(meeting->run, SetCurrentDirectoryA(side->folder) != FALSE,
                       "a folder is made and becomes the current one")) {
        return false;
    }
    HANDLE file = CreateFileA(PP_IDENTITY_FILE, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    const bool written = (file != INVALID_HANDLE_VALUE && write_text(file, side->name)) != 0;
    close_handle(file);
    return pp_test_check(meeting->run, written, "a file is made in the current folder");
}

// Opens files that Windows deletes when their last handle goes, as at the end of the process. The
// other side opens files too, and gets handles of the same values.
static bool open_files(const struct meeting *meeting, struct own_state *own) {
    bool opened = true;
    for (unsigned index = 0U; index < PP_IDENTITY_FILES; index++) {
        char name[PP_IDENTITY_TEXT_SIZE];
        char text[PP_IDENTITY_TEXT_SIZE];
        format_text(name, sizeof name, "file-%u.txt", index);
        file_text(text, sizeof text, meeting->side, index);
        HANDLE file = CreateFileA(name, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_DELETE, NULL,
                                  CREATE_NEW, FILE_FLAG_DELETE_ON_CLOSE, NULL);
        own->files[index] = file;
        meeting->card->files[index] = HandleToULong(file);
        if (file == INVALID_HANDLE_VALUE || !write_text(file, text)) {
            opened = false;
        }
    }
    return pp_test_check(meeting->run, opened, "32 new files are made and stay open");
}

// The byte of a side's pattern at an offset.
static unsigned char pattern_byte(const struct side *side, size_t offset) {
    return (unsigned char)(((offset * 31U) + (offset >> 8U) + (size_t)side->exit_code) & 0xFFU);
}

static void fill_pattern(const struct side *side, unsigned char *bytes, size_t size) {
    for (size_t offset = 0U; offset < size; offset++) {
        bytes[offset] = pattern_byte(side, offset);
    }
}

static bool has_pattern(const struct side *side, const unsigned char *bytes, size_t size) {
    for (size_t offset = 0U; offset < size; offset++) {
        if (bytes[offset] != pattern_byte(side, offset)) {
            return false;
        }
    }
    return true;
}

static bool allocate_memory(const struct meeting *meeting, struct own_state *own) {
    own->memory =
        VirtualAlloc(NULL, PP_IDENTITY_MEMORY_SIZE, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    own->block = HeapAlloc(GetProcessHeap(), 0U, PP_IDENTITY_MEMORY_SIZE);
    if (own->memory == NULL || own->block == NULL) {
        (void)pp_test_check(meeting->run, false, "memory is allocated");
        return false;
    }
    fill_pattern(meeting->side, own->memory, PP_IDENTITY_MEMORY_SIZE);
    fill_pattern(meeting->side, own->block, PP_IDENTITY_MEMORY_SIZE);
    return true;
}

// Sets up all the state that check_state looks at.
static bool set_up_state(const struct meeting *meeting, struct own_state *own) {
    const struct side *side = meeting->side;
    if (!enter_folder(meeting) || !open_files(meeting, own) || !allocate_memory(meeting, own)) {
        return false;
    }
    if (!pp_test_check(meeting->run,
                       (SetEnvironmentVariableA(PP_IDENTITY_VARIABLE, side->name) != FALSE &&
                        SetEnvironmentVariableA(side->variable, side->name) != FALSE) != 0,
                       "two environment variables are set")) {
        return false;
    }
    return pp_test_check(meeting->run, LoadLibraryA(side->module) != NULL, "a module is loaded");
}

static bool has_variable(const char *name, const char *value) {
    char found[PP_IDENTITY_TEXT_SIZE];
    const DWORD length = GetEnvironmentVariableA(name, found, sizeof found);
    return (length > 0U && length < sizeof found && matches(found, value)) != 0;
}

static bool lacks_variable(const char *name) {
    char found[PP_IDENTITY_TEXT_SIZE];
    return (GetEnvironmentVariableA(name, found, sizeof found) == 0U &&
            GetLastError() == ERROR_ENVVAR_NOT_FOUND) != 0;
}

static bool check_environment(const struct meeting *meeting) {
    const struct side *side = meeting->side;
    if (!pp_test_check(meeting->run, has_variable(PP_IDENTITY_VARIABLE, side->name),
                       "the variable that both processes set has this one's value") ||
        !pp_test_check(meeting->run, has_variable(side->variable, side->name),
                       "the variable that this process set is there")) {
        return false;
    }
    return pp_test_check(meeting->run, lacks_variable(meeting->other_side->variable),
                         "the variable that the other process set is not there");
}

static bool check_folder(const struct meeting *meeting) {
    char folder[MAX_PATH];
    char expected[MAX_PATH];
    const DWORD length = GetCurrentDirectoryA(MAX_PATH, folder);
    format_text(expected, sizeof expected, "%s\\%s", meeting->card->start_folder,
                meeting->side->folder);
    if (!pp_test_check(meeting->run,
                       (length > 0U && length < MAX_PATH && matches(folder, expected)) != 0,
                       "the current folder is the one that this process set")) {
        return false;
    }
    return pp_test_check(meeting->run, finds_own_file(meeting->side),
                         "a name without a folder names the file in this process's folder");
}

static bool check_modules(const struct meeting *meeting) {
    if (!pp_test_check(meeting->run, GetModuleHandleA(meeting->side->module) != NULL,
                       "the module that this process loaded is there")) {
        return false;
    }
    return pp_test_check(meeting->run, GetModuleHandleA(meeting->other_side->module) == NULL,
                         "the module that the other process loaded is not there");
}

static bool check_files(const struct meeting *meeting, const struct own_state *own) {
    bool own_text = true;
    for (unsigned index = 0U; index < PP_IDENTITY_FILES; index++) {
        char text[PP_IDENTITY_TEXT_SIZE];
        file_text(text, sizeof text, meeting->side, index);
        if (!holds_text(own->files[index], text)) {
            own_text = false;
        }
    }
    return pp_test_check(meeting->run, own_text, "each of the 32 open files holds its own text");
}

// Whether a handle value names a file here and another file in the other process, as it must when
// check_files is to show anything of the two sides' handles.
static bool shares_handle_values(const struct meeting *meeting) {
    for (unsigned index = 0U; index < PP_IDENTITY_FILES; index++) {
        for (unsigned other = 0U; other < PP_IDENTITY_FILES; other++) {
            if (meeting->card->files[index] == meeting->other->files[other]) {
                return true;
            }
        }
    }
    return false;
}

static bool check_memory(const struct meeting *meeting, const struct own_state *own) {
    if (!pp_test_check(
            meeting->run,
            (s_value == meeting->card->value && TlsGetValue(own->slot) == &s_main_marker) != 0,
            "a variable and a thread slot keep their values")) {
        return false;
    }
    return pp_test_check(meeting->run,
                         (has_pattern(meeting->side, own->memory, PP_IDENTITY_MEMORY_SIZE) &&
                          has_pattern(meeting->side, own->block, PP_IDENTITY_MEMORY_SIZE)) != 0,
                         "the allocated memory keeps its content");
}

// Checks all that set_up_state set, without a line.
static bool check_state(const struct meeting *meeting, const struct own_state *own) {
    return (check_environment(meeting) && check_folder(meeting) && check_modules(meeting) &&
            check_files(meeting, own) && check_memory(meeting, own)) != 0;
}

// The same with a line for each part that is as it must be.
static bool report_state(const struct meeting *meeting, const struct own_state *own) {
    const struct {
        bool passed;
        const char *line;
    } parts[] = {
        {check_environment(meeting), "identity: the environment is its own"},
        {check_folder(meeting), "identity: the current folder is its own"},
        {check_modules(meeting), "identity: the loaded modules are its own"},
        {check_files(meeting, own), "identity: the open files are its own"},
        {check_memory(meeting, own), "identity: the variables and the memory are its own"},
    };
    bool passed = true;
    for (size_t index = 0U; index < sizeof parts / sizeof parts[0]; index++) {
        if (parts[index].passed) {
            pp_test_line(meeting->run, "%s", parts[index].line);
        } else {
            passed = false;
        }
    }
    return passed;
}

// ---- Page faults ----

// Makes the page of a fault of take_faults usable. Every other exception is not this handler's.
static LONG WINAPI on_fault(EXCEPTION_POINTERS *exception) {
    const EXCEPTION_RECORD *record = exception->ExceptionRecord;
    if (record->ExceptionCode != EXCEPTION_ACCESS_VIOLATION || record->NumberParameters < 2U) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    const ULONG_PTR address = record->ExceptionInformation[1];
    const ULONG_PTR start = (ULONG_PTR)s_fault_pages;
    if (address < start || address - start >= PP_IDENTITY_FAULT_SIZE) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    const size_t page = (size_t)(address - start) / PP_IDENTITY_FAULT_STRIDE;
    DWORD before = 0U;
    if (VirtualProtect(s_fault_pages + (page * PP_IDENTITY_FAULT_STRIDE), PP_IDENTITY_FAULT_STRIDE,
                       PAGE_READWRITE, &before) == FALSE) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    (void)InterlockedIncrement(&s_faults);
    return EXCEPTION_CONTINUE_EXECUTION;
}

// Writes to memory without access, once for each page, and has the handler of this process make
// each page usable.
static bool take_faults(const struct meeting *meeting) {
    s_fault_pages =
        VirtualAlloc(NULL, PP_IDENTITY_FAULT_SIZE, MEM_RESERVE | MEM_COMMIT, PAGE_NOACCESS);
    void *handler = AddVectoredExceptionHandler(1U, on_fault);
    if (s_fault_pages == NULL || handler == NULL) {
        (void)pp_test_check(meeting->run, false,
                            "memory without access and a handler for its faults are made");
        return false;
    }
    (void)InterlockedExchange(&s_faults, 0);
    bool written = true;
    for (size_t page = 0U; page < PP_IDENTITY_FAULTS; page++) {
        volatile unsigned char *byte = s_fault_pages + (page * PP_IDENTITY_FAULT_STRIDE) + page;
        *byte = pattern_byte(meeting->side, page);
        if (*byte != pattern_byte(meeting->side, page)) {
            written = false;
        }
    }
    (void)RemoveVectoredExceptionHandler(handler);
    (void)VirtualFree(s_fault_pages, 0U, MEM_RELEASE);
    return pp_test_check(meeting->run,
                         (written && read_long(&s_faults) == (LONG)PP_IDENTITY_FAULTS) != 0,
                         "each page fault reaches the handler of this process once");
}

// ---- The end of the other process ----

// A thread that uses the runtime while the other process ends: it allocates, writes and frees
// memory, and opens a file by a name without a folder. started is set after its first round, and
// failure is the error of the last round that failed, or 0.
struct busy {
    const struct side *side;
    HANDLE started;
    volatile LONG stop;
    volatile LONG failure;
};

// One round of the thread's work.
static bool use_runtime(const struct side *side) {
    unsigned char *bytes =
        VirtualAlloc(NULL, PP_IDENTITY_BUSY_SIZE, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (bytes == NULL) {
        return false;
    }
    fill_pattern(side, bytes, PP_IDENTITY_BUSY_SIZE);
    const bool kept = has_pattern(side, bytes, PP_IDENTITY_BUSY_SIZE);
    return (VirtualFree(bytes, 0U, MEM_RELEASE) != FALSE && kept && finds_own_file(side)) != 0;
}

static DWORD WINAPI keep_busy(void *argument) {
    struct busy *busy = argument;
    while (read_long(&busy->stop) == 0) {
        if (!use_runtime(busy->side)) {
            // A wrong content leaves no error of its own.
            const DWORD error = GetLastError();
            (void)InterlockedExchange(&busy->failure,
                                      error != 0U ? (LONG)error : ERROR_INVALID_DATA);
        }
        (void)SetEvent(busy->started);
    }
    return 0U;
}

// Waits until the memory of the other process, which has ended, is gone. Programs see the end of a
// process before the runtime has given its memory back.
static bool wait_until_gone(const struct meeting *meeting) {
    const ULONGLONG deadline = GetTickCount64() + PP_IDENTITY_WAIT_MS;
    while (sees_the_other(meeting)) {
        if (GetTickCount64() >= deadline) {
            return false;
        }
        Sleep(PP_IDENTITY_POLL_MS);
    }
    return true;
}

// Removes the folder that the other process left, with the one file in it that has no open handle.
// Its open files went with the process.
static bool remove_other_folder(const struct meeting *meeting) {
    char file[MAX_PATH];
    char folder[MAX_PATH];
    format_text(folder, sizeof folder, "%s\\%s", meeting->card->start_folder,
                meeting->other_side->folder);
    format_text(file, sizeof file, "%s\\%s", folder, PP_IDENTITY_FILE);
    return (DeleteFileA(file) != FALSE && RemoveDirectoryA(folder) != FALSE) != 0;
}

// Waits for the end of the other process, and in one address space also until its memory is gone.
static bool see_the_end(const struct meeting *meeting, HANDLE process) {
    struct pp_test_run *run = meeting->run;
    DWORD code = 0U;
    if (!reach(meeting, STEP_FAULTED, "the other process comes to its end in time") ||
        !pp_test_check(run,
                       (WaitForSingleObject(process, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0 &&
                        GetExitCodeProcess(process, &code) != FALSE &&
                        code == (DWORD)meeting->other_side->exit_code) != 0,
                       "the other process ends in time with its exit code")) {
        return false;
    }
    pp_test_line(run, "identity: the other process ended with exit code %lu", code);
    if (!meeting->one_address_space) {
        return true;
    }
    if (!pp_test_check(run, wait_until_gone(meeting),
                       "the memory of the other process is gone in time")) {
        return false;
    }
    pp_test_line(run, "identity: the memory of the other process is gone");
    return true;
}

// Follows the end of the other process and finds all that is this side's own unchanged after it,
// while and after the runtime takes the memory, the files and the threads of the other away.
static bool outlive(const struct meeting *meeting, const struct own_state *own, HANDLE process) {
    struct pp_test_run *run = meeting->run;
    // The thread may outlast this function when it does not stop, so what it uses is not on the
    // stack.
    static struct busy s_busy;
    s_busy.side = meeting->side;
    s_busy.started = CreateEventA(NULL, TRUE, FALSE, NULL);
    HANDLE thread = CreateThread(NULL, 0U, keep_busy, &s_busy, 0U, NULL);
    if (!pp_test_check(
            run,
            (thread != NULL &&
             WaitForSingleObject(s_busy.started, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0) != 0,
            "a thread that keeps busy starts")) {
        return false;
    }
    const bool ended = see_the_end(meeting, process);
    (void)InterlockedExchange(&s_busy.stop, 1);
    const bool stopped = WaitForSingleObject(thread, PP_IDENTITY_WAIT_MS) == WAIT_OBJECT_0;
    close_handle(thread);
    const LONG failure = read_long(&s_busy.failure);
    if (failure != 0) {
        pp_test_line(run, "identity: a round of the busy thread failed with error %ld", failure);
    }
    if (!pp_test_check(run, (stopped && failure == 0) != 0,
                       "the busy thread stops, and none of its rounds failed") ||
        !ended) {
        return false;
    }
    if (!pp_test_check(run, remove_other_folder(meeting),
                       "the folder that the other process left can be removed") ||
        !check_state(meeting, own) || !take_faults(meeting) ||
        !pp_test_check(run, LoadLibraryA(meeting->other_side->module) != NULL,
                       "the module that the other process had can be loaded")) {
        return false;
    }
    pp_test_line(run, "identity: all of its own is still there");
    return true;
}

// ---- The plans ----

// The steps that both sides take, up to the page faults.
static bool take_steps(struct meeting *meeting, struct own_state *own) {
    struct pp_test_run *run = meeting->run;
    if (!introduce(meeting, own) ||
        !reach(meeting, STEP_STARTED, "the other process starts in time") ||
        !compare_cards(meeting)) {
        return false;
    }
    print_cards(meeting);
    if (!exchange_events(meeting)) {
        return false;
    }
    pp_test_line(run, "identity: each sets the event that the other made");
    if (!set_up_state(meeting, own) ||
        !reach(meeting, STEP_SET_UP, "the other process sets its state in time")) {
        return false;
    }
    if (!pp_test_check(run, shares_handle_values(meeting),
                       "a handle value names a file in each of the two processes") ||
        !report_state(meeting, own) ||
        !reach(meeting, STEP_CHECKED, "the other process checks its state in time") ||
        !take_faults(meeting)) {
        return false;
    }
    pp_test_line(run, "identity: the page faults reach its own handler");
    return true;
}

// Closes what this side has open and removes its folder.
static void clean_up(const struct meeting *meeting, const struct own_state *own) {
    for (unsigned index = 0U; index < PP_IDENTITY_FILES; index++) {
        close_handle(own->files[index]);
    }
    (void)pp_test_check(meeting->run,
                        (DeleteFileA(PP_IDENTITY_FILE) != FALSE &&
                         SetCurrentDirectoryA(meeting->card->start_folder) != FALSE &&
                         RemoveDirectoryA(meeting->side->folder) != FALSE) != 0,
                        "the files and the folder are removed");
}

// Two processes at the same time. leaving is the side that ends before the other, or NULL.
static void run_pair(struct pp_test_run *run, bool first, const struct side *leaving) {
    struct meeting meeting;
    struct own_state own;
    memset(&own, 0, sizeof own);
    if (!open_meeting(&meeting, run, first)) {
        return;
    }
    pp_test_line(run, "identity: the %s of two processes", meeting.side->name);
    const bool passed = take_steps(&meeting, &own);
    if (passed && leaving != NULL && leaving == meeting.other_side) {
        HANDLE process = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE,
                                     meeting.other->process_id);
        if (pp_test_check(run, process != NULL, "the other process is opened by its id")) {
            (void)outlive(&meeting, &own, process);
        }
        close_handle(process);
    } else if (passed) {
        (void)reach(&meeting, STEP_FAULTED, "the other process takes its page faults in time");
    }
    raise_count(&meeting, &meeting.card->step, (LONG)STEP_GONE);
    (void)end_second_thread(&meeting, &own);
    // The side that leaves keeps its files open and its memory allocated.
    if (passed && leaving != meeting.side) {
        clean_up(&meeting, &own);
    }
}

// Asks the runtime how many processes have ended without being gone: it still has their memory, or
// a thread of theirs. Returns false when the runtime does not have the harness's call.
static bool count_left(ULONG *left) {
    struct pp_harness_call call;
    memset(&call, 0, sizeof call);
    // NOLINTNEXTLINE(clang-analyzer-optin.core.EnumCastOutOfRange): only the fork knows the class.
    if (NtSetInformationProcess(GetCurrentProcess(), PP_HARNESS_CLASS, &call, sizeof call) < 0) {
        return false;
    }
    *left = call.processes;
    return true;
}

// Waits until nothing is left of the visitors that have ended, of which there are count. Where each
// process has an address space of its own, there is nothing to wait for.
static bool wait_for_cleanup(const struct meeting *meeting, unsigned count) {
    struct pp_test_run *run = meeting->run;
    const ULONGLONG deadline = GetTickCount64() + PP_IDENTITY_CLEANUP_MS;
    ULONG left = 0U;
    if (!meeting->one_address_space) {
        return true;
    }
    while (pp_test_check(run, count_left(&left), "this Wine has the call for the harness")) {
        if (left == 0U) {
            return true;
        }
        if (GetTickCount64() >= deadline) {
            pp_test_line(run, "identity: %lu of the %u processes that ended are still there", left,
                         count);
            return pp_test_check(run, false, "nothing is left of the earlier processes in time");
        }
        Sleep(PP_IDENTITY_POLL_MS);
    }
    return false;
}

// The first program of the relaunch plan, which checks its state while each visitor is there.
static void run_host(struct pp_test_run *run, unsigned visitors) {
    struct meeting meeting;
    struct own_state own;
    memset(&own, 0, sizeof own);
    if (!open_meeting(&meeting, run, true) || !introduce(&meeting, &own) ||
        !set_up_state(&meeting, &own)) {
        return;
    }
    raise_count(&meeting, &meeting.card->step, (LONG)STEP_SET_UP);
    pp_test_line(run, "identity: the first process, for %u others", visitors);
    unsigned count = 0U;
    while (count < visitors) {
        if (!pp_test_check(run,
                           wait_for_count(&meeting, &meeting.table->visitors, (LONG)count + 1,
                                          PP_IDENTITY_WAIT_MS),
                           "the next process comes in time") ||
            !compare_cards(&meeting) || !check_state(&meeting, &own) ||
            !wait_for_cleanup(&meeting, count)) {
            break;
        }
        count++;
        raise_count(&meeting, &meeting.table->answered, (LONG)count);
    }
    if (count == visitors) {
        print_cards(&meeting);
        pp_test_line(run, "identity: %u processes came, one after another", count);
        pp_test_line(run, "identity: all of its own is still there");
    }
    (void)end_second_thread(&meeting, &own);
    clean_up(&meeting, &own);
}

// Whether the program finds nothing that an earlier process set up: neither its variables nor its
// module, nor its current folder, nor the files that it left open.
static bool is_fresh(const struct meeting *meeting) {
    struct pp_test_run *run = meeting->run;
    char folder[MAX_PATH];
    char file[MAX_PATH];
    const DWORD length = GetCurrentDirectoryA(MAX_PATH, folder);
    format_text(file, sizeof file, "%s\\file-0.txt", meeting->side->folder);
    if (!pp_test_check(run, s_value == PP_IDENTITY_FRESH_VALUE, "a variable has its first value") ||
        !pp_test_check(run,
                       (lacks_variable(PP_IDENTITY_VARIABLE) &&
                        lacks_variable(meeting->side->variable) &&
                        lacks_variable(meeting->other_side->variable)) != 0,
                       "no environment variable of another process is there") ||
        !pp_test_check(run, GetModuleHandleA(meeting->side->module) == NULL,
                       "the module of an earlier process is not loaded") ||
        !pp_test_check(run,
                       (length > 0U && length < MAX_PATH &&
                        matches(folder, meeting->other->start_folder)) != 0,
                       "the current folder is the one that the first process started in")) {
        return false;
    }
    return pp_test_check(run, GetFileAttributesA(file) == INVALID_FILE_ATTRIBUTES,
                         "the files that an earlier process had open are gone");
}

// A visitor of the relaunch plan. It ends with its files open and its memory allocated.
static void run_visitor(struct pp_test_run *run) {
    struct meeting meeting;
    struct own_state own;
    memset(&own, 0, sizeof own);
    if (!open_meeting(&meeting, run, false) ||
        !pp_test_check(
            run,
            wait_for_count(&meeting, &meeting.other->step, (LONG)STEP_SET_UP, PP_IDENTITY_WAIT_MS),
            "the first process sets its state in time") ||
        !is_fresh(&meeting)) {
        return;
    }
    pp_test_line(run, "identity: nothing of an earlier process is there");
    // The cards are compared before the visitor counts itself: after the last answer the first
    // process ends, and its memory, which the comparison reads, goes with it.
    if (introduce(&meeting, &own) && set_up_state(&meeting, &own) && compare_cards(&meeting)) {
        const LONG number = read_long(&meeting.table->visitors) + 1;
        raise_count(&meeting, &meeting.table->visitors, number);
        if (pp_test_check(
                run,
                wait_for_count(&meeting, &meeting.table->answered, number, PP_IDENTITY_WAIT_MS),
                "the first process answers in time")) {
            print_cards(&meeting);
            (void)report_state(&meeting, &own);
        }
    }
    (void)end_second_thread(&meeting, &own);
}

// The number that text spells in decimal, from 1 to PP_IDENTITY_MAX_VISITORS, or 0.
static unsigned visitor_count(const char *text) {
    unsigned value = 0U;
    for (size_t index = 0U; text[index] != '\0'; index++) {
        if (text[index] < '0' || text[index] > '9' || value > PP_IDENTITY_MAX_VISITORS) {
            return 0U;
        }
        value = (value * 10U) + (unsigned)(text[index] - '0');
    }
    return value <= PP_IDENTITY_MAX_VISITORS ? value : 0U;
}

// Runs the plan and the side that the arguments name, and returns the exit code of the side.
static int run_plan(struct pp_test_run *run, const char *plan, const char *side) {
    if (matches(plan, "relaunch")) {
        if (matches(side, "visitor")) {
            run_visitor(run);
            return PP_IDENTITY_SECOND_EXIT_CODE;
        }
        const unsigned visitors = visitor_count(side);
        if (pp_test_check(run, visitors != 0U, "the number of visitors is from 1 to 200")) {
            run_host(run, visitors);
        }
        return PP_IDENTITY_FIRST_EXIT_CODE;
    }
    const struct side *leaving = NULL;
    if (matches(plan, "first-leaves")) {
        leaving = &k_first;
    } else if (matches(plan, "second-leaves")) {
        leaving = &k_second;
    } else {
        (void)pp_test_check(run, matches(plan, "together"), "the plan is known");
    }
    const bool first = matches(side, "first");
    if (pp_test_check(run, (first || matches(side, "second")) != 0, "the side is known") &&
        run->failures == 0U) {
        run_pair(run, first, leaving);
    }
    return first ? PP_IDENTITY_FIRST_EXIT_CODE : PP_IDENTITY_SECOND_EXIT_CODE;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"process_identity", 0U, false};
    int exit_code = PP_TEST_EXIT_FAILURE;
    if (pp_test_check(&run, argc == 3, "the arguments name a plan and a side")) {
        exit_code = run_plan(&run, argv[1], argv[2]);
    }
    return pp_test_finish(&run, exit_code);
}
