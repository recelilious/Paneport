// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_remote.exe, the program of the case remote_alloc (S8.1.5, docs/design/pseudo-processes.md
// section 8): a process works in the memory of another one, whose only thread is busy elsewhere.
//
//   proc_remote.exe work
//
// Wine does such work in a thread of the other process, which must take it up wherever it is and
// then go on as if nothing had happened. So there are three children, one after another, and each
// has one thread:
//
//   1. one that waits in a read of a pipe, into which the parent has written nothing yet;
//   2. one that sleeps;
//   3. one that counts without a pause.
//
// In each of them the parent allocates memory, writes a pattern there, makes it read-only, asks
// what it is and reads it back; maps a section that it has mapped itself; starts a thread at a
// function of the child, which reads the memory and writes to the section; unmaps, frees and asks
// again. One more piece of memory stays and goes with the child. After that the first child's read
// must return what the parent writes then, and the third must still count.
//
// The function's address comes from the child, because the program may lie at another address in
// each process.

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <windows.h>
#include <winternl.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_remote"

// The exit codes of the child whose read returned and of one that was terminated.
#define READ_CODE 21U
#define KILL_CODE 77U

// The size of the memory and of the section.
#define REMOTE_BYTES ((size_t)256U * 1024U)
#define PATTERN_BYTES (REMOTE_BYTES - 64U)

// How long a child gets to arrive at its wait after its word that it is about to, and how far a
// child that counts must come after the work, in milliseconds and counts.
#define SETTLE_MS 200U
#define COUNTS_AFTER_WORK 1000

// The count's step between two looks at the parent.
#define COUNTS_PER_LOOK 1000

#define PIPE_NAME_CAPACITY 96U
#define GO_BYTE 0x5AU

// What the parent leaves in the child's memory for the thread that it starts there. The two
// processes have pointers of one size.
struct remote_work {
    // The section, where the child has it.
    struct shared *view;
    unsigned char pattern[PATTERN_BYTES];
};

_Static_assert(sizeof(struct remote_work) <= REMOTE_BYTES, "the work fits the memory");

// What that thread writes to the section.
struct shared {
    volatile LONG process;
    volatile LONG checksum;
};

// What a child writes to its page.
struct report {
    // The address of the function, as a number.
    ULONGLONG entry;
    volatile LONG counts;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- both sides ----

static unsigned char pattern_byte(size_t offset) {
    return (unsigned char)(((offset * 37U) + 11U + (offset >> 8U)) & 0xFFU);
}

static LONG checksum_of(const unsigned char *bytes, size_t size) {
    unsigned sum = 1U;
    for (size_t index = 0U; index < size; index++) {
        sum = (sum * 31U) + bytes[index];
    }
    return (LONG)sum;
}

// The name of the pipe of the parent with this process id.
static void name_pipe(char *name, const char *parent) {
    (void)snprintf(name, PIPE_NAME_CAPACITY, "\\\\.\\pipe\\paneport-" PROGRAM "-%s", parent);
}

// ---- the children ----

// The thread that the parent starts in the child.
static DWORD WINAPI remote_entry(LPVOID parameter) {
    const struct remote_work *work = parameter;
    const LONG checksum = checksum_of(work->pattern, sizeof work->pattern);
    (void)InterlockedExchange(&work->view->process, (LONG)GetCurrentProcessId());
    (void)InterlockedExchange(&work->view->checksum, checksum);
    return (DWORD)checksum;
}

static bool report_ready(const struct pp_child_self *self) {
    struct report *report = self->page;
    report->entry = (ULONGLONG)(ULONG_PTR)remote_entry;
    return pp_child_self_ready(self);
}

static int child_read(const struct pp_child_self *self, const char *parent) {
    struct pp_calls calls = {0};
    char name[PIPE_NAME_CAPACITY];
    name_pipe(name, parent);
    pp_calls_begin(&calls);
    HANDLE pipe = CreateFileA(name, GENERIC_READ, 0U, NULL, OPEN_EXISTING, 0U, NULL);
    const HRESULT opened = pipe != INVALID_HANDLE_VALUE ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    if (!pp_calls_note(&calls, "CreateFileA", opened)) {
        return pp_child_self_fail(self, &calls);
    }
    if (!report_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    // The read ends without a byte when the parent has ended.
    unsigned char byte = 0U;
    DWORD done = 0U;
    const BOOL read = ReadFile(pipe, &byte, sizeof byte, &done, NULL);
    (void)CloseHandle(pipe);
    if (read == FALSE || done != sizeof byte) {
        return PP_CHILD_EXIT_ORPHAN;
    }
    return byte == GO_BYTE ? (int)READ_CODE : PP_CHILD_EXIT_SETUP;
}

static int child_sleep(const struct pp_child_self *self, const char *parent) {
    (void)parent;
    if (!report_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    Sleep(PP_CHILD_LIFE_MS);
    return PP_CHILD_EXIT_ORPHAN;
}

static int child_count(const struct pp_child_self *self, const char *parent) {
    (void)parent;
    struct report *report = self->page;
    if (!report_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (!pp_child_self_over(self)) {
        for (unsigned count = 0U; count < COUNTS_PER_LOOK; count++) {
            (void)InterlockedIncrement(&report->counts);
        }
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// ---- the work ----

typedef NTSTATUS(NTAPI *map_view_t)(HANDLE section, HANDLE process, PVOID *address,
                                    ULONG_PTR zero_bits, SIZE_T commit, PLARGE_INTEGER offset,
                                    PSIZE_T size, DWORD inherit, ULONG type, ULONG protect);
typedef NTSTATUS(NTAPI *unmap_view_t)(HANDLE process, PVOID address);

// The value of ntdll's SECTION_INHERIT for a view that a child of the process does not get.
#define VIEW_UNMAP 2U

struct parent {
    struct pp_test_run *run;
    struct pp_calls calls;
    map_view_t map_view;
    unmap_view_t unmap_view;
    HANDLE section;
    struct shared *view;
    // What the parent writes to a child, and what it reads back.
    struct remote_work work;
    struct remote_work back;
};

static HRESULT result_of(BOOL done) {
    return done != FALSE ? S_OK : HRESULT_FROM_WIN32(GetLastError());
}

static bool note_status(struct pp_calls *calls, const char *name, NTSTATUS status) {
    return pp_calls_note(calls, name, status >= 0 ? S_OK : (HRESULT)status);
}

static void *allocate_in(struct pp_calls *calls, HANDLE process) {
    pp_calls_begin(calls);
    void *memory =
        VirtualAllocEx(process, NULL, REMOTE_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    (void)pp_calls_note(calls, "VirtualAllocEx", result_of(memory != NULL ? TRUE : FALSE));
    return memory;
}

static struct shared *map_in(struct parent *parent, HANDLE process) {
    PVOID address = NULL;
    SIZE_T size = 0U;
    pp_calls_begin(&parent->calls);
    const NTSTATUS status = parent->map_view(parent->section, process, &address, 0U, 0U, NULL,
                                             &size, VIEW_UNMAP, 0U, PAGE_READWRITE);
    return note_status(&parent->calls, "NtMapViewOfSection", status) ? address : NULL;
}

// Writes the work, makes it read-only, and looks at it from outside.
static bool fill_memory(struct parent *parent, HANDLE process, void *memory) {
    struct pp_calls *calls = &parent->calls;
    SIZE_T done = 0U;
    if (!PP_CALL(calls, "WriteProcessMemory",
                 result_of(WriteProcessMemory(process, memory, &parent->work, sizeof parent->work,
                                              &done))) ||
        !pp_test_check(parent->run, done == sizeof parent->work, "all of the memory is written")) {
        return false;
    }
    DWORD old = 0U;
    if (!PP_CALL(calls, "VirtualProtectEx",
                 result_of(VirtualProtectEx(process, memory, REMOTE_BYTES, PAGE_READONLY, &old)))) {
        return false;
    }
    MEMORY_BASIC_INFORMATION info;
    memset(&info, 0, sizeof info);
    if (!PP_CALL(
            calls, "VirtualQueryEx",
            result_of(VirtualQueryEx(process, memory, &info, sizeof info) != 0U ? TRUE : FALSE))) {
        return false;
    }
    const bool known =
        (old == PAGE_READWRITE && info.State == MEM_COMMIT && info.Protect == PAGE_READONLY &&
         info.AllocationBase == memory && info.RegionSize == REMOTE_BYTES) != 0;
    memset(&parent->back, 0, sizeof parent->back);
    if (!PP_CALL(calls, "ReadProcessMemory",
                 result_of(ReadProcessMemory(process, memory, &parent->back, sizeof parent->back,
                                             &done)))) {
        return false;
    }
    const bool same = memcmp(&parent->back, &parent->work, sizeof parent->work) == 0;
    return (pp_test_check(parent->run, known, "the memory is what it was made") &&
            pp_test_check(parent->run, same, "the memory holds what was written")) != 0;
}

// Runs the child's function in a thread of the child, and checks what it did.
static bool run_thread(struct parent *parent, const struct pp_child *child, void *memory) {
    const struct report *report = child->page;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the page carries the address as a number.
    LPTHREAD_START_ROUTINE entry = (LPTHREAD_START_ROUTINE)(ULONG_PTR)report->entry;
    pp_calls_begin(&parent->calls);
    HANDLE thread = CreateRemoteThread(child->process, NULL, 0U, entry, memory, 0U, NULL);
    if (!pp_calls_note(&parent->calls, "CreateRemoteThread",
                       result_of(thread != NULL ? TRUE : FALSE))) {
        return false;
    }
    DWORD code = 0U;
    const bool ended =
        (WaitForSingleObject(thread, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0 &&
         GetExitCodeThread(thread, &code) != FALSE && GetProcessIdOfThread(thread) != 0U) != 0;
    const DWORD owner = GetProcessIdOfThread(thread);
    (void)CloseHandle(thread);
    const LONG checksum = checksum_of(parent->work.pattern, sizeof parent->work.pattern);
    const DWORD process = GetProcessId(child->process);
    const bool in_child = (owner == process && parent->view->process == (LONG)process) != 0;
    return (pp_test_check(parent->run, ended, "the thread in the child ends") &&
            pp_test_check(parent->run, in_child, "the thread ran in the child") &&
            pp_test_check(parent->run,
                          (code == (DWORD)checksum && parent->view->checksum == checksum) != 0,
                          "the thread read the memory and wrote to the section")) != 0;
}

// Unmaps the section and frees the memory, after which neither is there.
static bool give_back(struct parent *parent, HANDLE process, void *memory, struct shared *view) {
    struct pp_calls *calls = &parent->calls;
    pp_calls_begin(calls);
    if (!note_status(calls, "NtUnmapViewOfSection", parent->unmap_view(process, view)) ||
        !PP_CALL(calls, "VirtualFreeEx",
                 result_of(VirtualFreeEx(process, memory, 0U, MEM_RELEASE)))) {
        return false;
    }
    unsigned char byte = 0U;
    SIZE_T done = 0U;
    const bool gone = (ReadProcessMemory(process, memory, &byte, sizeof byte, &done) == FALSE &&
                       ReadProcessMemory(process, view, &byte, sizeof byte, &done) == FALSE) != 0;
    return pp_test_check(parent->run, gone, "the freed memory and the view are gone");
}

static bool work_in(struct parent *parent, const struct pp_child *child, const char *what) {
    HANDLE process = child->process;
    (void)InterlockedExchange(&parent->view->process, 0);
    (void)InterlockedExchange(&parent->view->checksum, 0);
    void *memory = allocate_in(&parent->calls, process);
    void *left = allocate_in(&parent->calls, process);
    struct shared *view = map_in(parent, process);
    if (memory == NULL || left == NULL || view == NULL) {
        return pp_test_check(parent->run, false, "the memory and the view are made");
    }
    parent->work.view = view;
    if (!fill_memory(parent, process, memory) || !run_thread(parent, child, memory) ||
        !give_back(parent, process, memory, view)) {
        return false;
    }
    pp_test_line(parent->run, PROGRAM ": the parent worked in a child that %s", what);
    return true;
}

// ---- the parent ----

// Starts a child, waits until its thread is where it should be, and works in it.
static bool start_and_work(struct parent *parent, struct pp_child *child, const char *role,
                           unsigned number, const char *what) {
    if (!pp_child_start(parent->run, child, role, number, NULL) ||
        !pp_child_wait_ready(parent->run, child)) {
        return false;
    }
    Sleep(SETTLE_MS);
    return work_in(parent, child, what);
}

static bool work_in_reader(struct parent *parent) {
    struct pp_test_run *run = parent->run;
    char number[16];
    char name[PIPE_NAME_CAPACITY];
    (void)snprintf(number, sizeof number, "%lu", GetCurrentProcessId());
    name_pipe(name, number);
    HANDLE pipe = CreateNamedPipeA(name, PIPE_ACCESS_OUTBOUND | FILE_FLAG_FIRST_PIPE_INSTANCE,
                                   PIPE_TYPE_BYTE, 1U, 0U, 0U, 0U, NULL);
    if (!pp_test_check(run, pipe != INVALID_HANDLE_VALUE, "the pipe is made")) {
        return false;
    }
    struct pp_child child;
    bool good = start_and_work(parent, &child, "read-child", 1U, "waits in a read");
    if (good) {
        const unsigned char byte = GO_BYTE;
        DWORD done = 0U;
        const bool written =
            (WriteFile(pipe, &byte, sizeof byte, &done, NULL) != FALSE && done == sizeof byte) != 0;
        good = (pp_test_check(run, written, "the parent writes to the pipe") &&
                pp_child_ends_with(run, &child, READ_CODE)) != 0;
    }
    (void)CloseHandle(pipe);
    pp_child_release(&child);
    if (good) {
        pp_test_line(run, PROGRAM ": the child's read returned what the parent wrote after that");
    }
    return good;
}

static bool work_in_sleeper(struct parent *parent) {
    struct pp_child child;
    const bool good = (start_and_work(parent, &child, "sleep-child", 2U, "sleeps") &&
                       pp_child_kill(parent->run, &child, KILL_CODE)) != 0;
    pp_child_release(&child);
    return good;
}

static bool work_in_counter(struct parent *parent) {
    struct pp_child child;
    bool good = start_and_work(parent, &child, "count-child", 3U, "computes");
    if (good) {
        const struct report *report = child.page;
        good = (pp_test_check(parent->run,
                              pp_wait_for_count(child.process, &report->counts,
                                                report->counts + COUNTS_AFTER_WORK),
                              "the child still counts") &&
                pp_child_kill(parent->run, &child, KILL_CODE)) != 0;
    }
    pp_child_release(&child);
    if (good) {
        pp_test_line(parent->run, PROGRAM ": the child went on after that");
    }
    return good;
}

static bool prepare(struct parent *parent) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    parent->map_view = (map_view_t)(void *)GetProcAddress(ntdll, "NtMapViewOfSection");
    parent->unmap_view = (unmap_view_t)(void *)GetProcAddress(ntdll, "NtUnmapViewOfSection");
    if (!pp_test_check(parent->run, (parent->map_view != NULL && parent->unmap_view != NULL) != 0,
                       "ntdll has the calls for views")) {
        return false;
    }
    parent->section = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                                         (DWORD)REMOTE_BYTES, NULL);
    if (parent->section != NULL) {
        parent->view = MapViewOfFile(parent->section, FILE_MAP_WRITE, 0U, 0U, 0U);
    }
    for (size_t offset = 0U; offset < sizeof parent->work.pattern; offset++) {
        parent->work.pattern[offset] = pattern_byte(offset);
    }
    return pp_test_check(parent->run, parent->view != NULL, "the section is made and mapped");
}

static void run_work(struct pp_test_run *run) {
    // What it writes and reads back is too large for the stack.
    struct parent *parent = calloc(1U, sizeof *parent);
    if (parent == NULL) {
        (void)pp_test_check(run, false, "there is memory");
        return;
    }
    parent->run = run;
    if (prepare(parent)) {
        (void)(work_in_reader(parent) && work_in_sleeper(parent) && work_in_counter(parent));
        (void)UnmapViewOfFile(parent->view);
    }
    if (parent->section != NULL) {
        (void)CloseHandle(parent->section);
    }
    (void)pp_calls_check(run, &parent->calls);
    free(parent);
}

// ---- main ----

struct child_role {
    const char *name;
    int (*run)(const struct pp_child_self *self, const char *parent);
};

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"read-child", child_read},
        {"sleep-child", child_sleep},
        {"count-child", child_count},
    };
    for (size_t index = 0U; index < sizeof k_child_roles / sizeof k_child_roles[0]; index++) {
        if (argc >= 2 && strcmp(argv[1], k_child_roles[index].name) == 0) {
            struct pp_child_self self;
            if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
                return PP_CHILD_EXIT_SETUP;
            }
            return k_child_roles[index].run(&self, argv[2]);
        }
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    if (pp_test_check(&run, (argc == 2 && strcmp(argv[1], "work") == 0) != 0,
                      "the argument is work")) {
        run_work(&run);
    }
    return pp_test_finish(&run, 0);
}
