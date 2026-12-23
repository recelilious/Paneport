// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// child_code.exe: a parent changes code that its child has already run, as a launcher does that
// patches the game it starts. An emulator keeps its translation of the code, so it must hear of
// each change that another process makes. The child runs the code again after each change and the
// parent reads what it returned. Every change is one that Windows documents: the parent writes
// and flushes the instruction cache. The first goes through a section that both have mapped, and
// the others through the calls for another process's memory.

#include <windows.h>

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "test_output.h"

// How long either process waits for the other, in milliseconds.
#define PP_CODE_WAIT 60000U

#define PP_CODE_NAME_SIZE 64U
#define PP_CODE_PATH_SIZE 512U
#define PP_CODE_PAGE_SIZE 4096U

// How often the child calls the code in a round, so that an emulator has it translated.
#define PP_CODE_CALLS 100U

// The child's exit codes when it cannot do its part.
enum { PP_CODE_NO_LINK = 2, PP_CODE_NO_MEMORY = 3, PP_CODE_NO_ANSWER = 4 };

// The rounds: the child's own code, and one for each change of the parent.
enum { PP_CODE_ROUNDS = 5 };

// The two places of code in the child: a view of a section that the parent has mapped too, and
// memory of its own.
enum { PP_CODE_VIEW, PP_CODE_PRIVATE, PP_CODE_PLACES };

// What the two processes share.
struct shared {
    uint64_t code[PP_CODE_PLACES];   // the addresses of the code in the child
    uint32_t values[PP_CODE_ROUNDS]; // what the code of each round returned
};

struct link {
    HANDLE section;
    HANDLE code_section;
    HANDLE ready; // the child finished a round
    HANDLE go;    // the parent changed the code
    struct shared *shared;
    void *view; // this process's view of the code's section
};

// mov eax, value; ret: the same bytes for both instruction sets.
struct code {
    unsigned char bytes[6];
};

static struct code code_returning(unsigned char value) {
    const struct code code = {{0xB8U, value, 0U, 0U, 0U, 0xC3U}};
    return code;
}

// The name of an object of the parent with this process id.
static void object_name(char name[PP_CODE_NAME_SIZE], unsigned long parent, const char *what) {
    (void)snprintf(name, PP_CODE_NAME_SIZE, "Local\\paneport-code-%lu-%s", parent, what);
}

// Makes the objects of the parent with this process id, or opens them in its child.
static bool open_link(struct link *link, unsigned long parent) {
    char name[PP_CODE_NAME_SIZE];
    object_name(name, parent, "section");
    link->section = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0U,
                                       (DWORD)sizeof(struct shared), name);
    object_name(name, parent, "code");
    link->code_section = CreateFileMappingA(INVALID_HANDLE_VALUE, NULL, PAGE_EXECUTE_READWRITE, 0U,
                                            PP_CODE_PAGE_SIZE, name);
    object_name(name, parent, "ready");
    link->ready = CreateEventA(NULL, FALSE, FALSE, name);
    object_name(name, parent, "go");
    link->go = CreateEventA(NULL, FALSE, FALSE, name);
    if (link->section == NULL || link->code_section == NULL || link->ready == NULL ||
        link->go == NULL) {
        return false;
    }
    link->shared = MapViewOfFile(link->section, FILE_MAP_ALL_ACCESS, 0U, 0U, 0U);
    link->view = MapViewOfFile(link->code_section, FILE_MAP_WRITE | FILE_MAP_EXECUTE, 0U, 0U, 0U);
    return (link->shared != NULL && link->view != NULL) != 0;
}

// Which code a round is about.
static unsigned int place_of(unsigned int round) {
    return round < 2U ? PP_CODE_VIEW : PP_CODE_PRIVATE;
}

// Calls the code at this address often, and returns what it returned last.
static unsigned int call_code(const void *address) {
    unsigned int (*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&address, sizeof function);
    unsigned int value = 0U;
    for (unsigned int call = 0U; call < PP_CODE_CALLS; call++) {
        value = function();
    }
    return value;
}

static int run_child(unsigned long parent) {
    struct link link;
    memset(&link, 0, sizeof link);
    if (!open_link(&link, parent)) {
        return PP_CODE_NO_LINK;
    }
    void *const places[PP_CODE_PLACES] = {
        link.view,
        VirtualAlloc(NULL, PP_CODE_PAGE_SIZE, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE),
    };
    // Windows needs no such call for the view, which is mapped with the right to run. Wine tells
    // the emulator of a view of data only through it.
    DWORD old = 0U;
    if (places[PP_CODE_PRIVATE] == NULL ||
        VirtualProtect(link.view, PP_CODE_PAGE_SIZE, PAGE_EXECUTE_READWRITE, &old) == FALSE) {
        return PP_CODE_NO_MEMORY;
    }
    for (unsigned int place = 0U; place < PP_CODE_PLACES; place++) {
        const struct code first = code_returning(1U);
        memcpy(places[place], first.bytes, sizeof first.bytes);
        (void)FlushInstructionCache(GetCurrentProcess(), places[place], sizeof first.bytes);
        link.shared->code[place] = (uint64_t)(uintptr_t)places[place];
    }
    for (unsigned int round = 0U; round < PP_CODE_ROUNDS; round++) {
        // Both run in every round, so that each has a translation when the parent changes it.
        for (unsigned int place = 0U; place < PP_CODE_PLACES; place++) {
            const unsigned int value = call_code(places[place]);
            if (place == place_of(round)) {
                link.shared->values[round] = value;
            }
        }
        (void)SetEvent(link.ready);
        if (round + 1U < PP_CODE_ROUNDS &&
            WaitForSingleObject(link.go, PP_CODE_WAIT) != WAIT_OBJECT_0) {
            return PP_CODE_NO_ANSWER;
        }
        // The emulator reads what other processes left for it when a system call begins, so the
        // wait that just ended was too early. Windows needs no such call.
        Sleep(1U);
    }
    return 0;
}

// A change of the code at an address in the child, so that it returns the value from then on.
struct change {
    HANDLE child;
    void *address;
    void *view; // the parent's own view of the code's section
    unsigned char value;
};

static bool flush_child(const struct change *change) {
    return FlushInstructionCache(change->child, change->address, sizeof(struct code)) != FALSE;
}

static bool protect_child(const struct change *change, DWORD protection) {
    DWORD old = 0U;
    return VirtualProtectEx(change->child, change->address, PP_CODE_PAGE_SIZE, protection, &old) !=
           FALSE;
}

static bool write_view(const struct change *change) {
    const struct code code = code_returning(change->value);
    memcpy(change->view, code.bytes, sizeof code.bytes);
    return flush_child(change);
}

static bool write_memory(const struct change *change) {
    const struct code code = code_returning(change->value);
    SIZE_T written = 0U;
    if (WriteProcessMemory(change->child, change->address, code.bytes, sizeof code.bytes,
                           &written) == FALSE) {
        return false;
    }
    return (written == sizeof code.bytes && flush_child(change)) != 0;
}

// Takes the right to run the page away, writes, and gives it back.
static bool write_protected(const struct change *change) {
    return (protect_child(change, PAGE_READWRITE) && write_memory(change) &&
            protect_child(change, PAGE_EXECUTE_READ)) != 0;
}

// Gives the page back and makes it again at its address.
static bool write_new_page(const struct change *change) {
    if (VirtualFreeEx(change->child, change->address, PP_CODE_PAGE_SIZE, MEM_DECOMMIT) == FALSE) {
        return false;
    }
    const void *made = VirtualAllocEx(change->child, change->address, PP_CODE_PAGE_SIZE, MEM_COMMIT,
                                      PAGE_EXECUTE_READWRITE);
    return (made == change->address && write_memory(change)) != 0;
}

// The parent's change before each round but the first, with the text of its line.
static const struct {
    const char *text;
    bool (*make)(const struct change *change);
} k_rounds[PP_CODE_ROUNDS] = {
    {"the child's own code", NULL},
    {"written in a shared view", write_view},
    {"written in the child's memory", write_memory},
    {"protected, written and protected again", write_protected},
    {"given back, made again and written", write_new_page},
};

// Makes the change before a round and tells the child.
static bool change_code(struct pp_test_run *run, const struct link *link, HANDLE child,
                        unsigned int round) {
    struct change change = {child, NULL, link->view, (unsigned char)(round + 1U)};
    const uintptr_t address = (uintptr_t)link->shared->code[place_of(round)];
    memcpy((void *)&change.address, &address, sizeof change.address);
    if (!k_rounds[round].make(&change)) {
        pp_test_line(run, "child_code: %s: error %lu", k_rounds[round].text, GetLastError());
        return pp_test_check(run, false, "the parent changes the code");
    }
    return pp_test_check(run, SetEvent(link->go) != FALSE, "the child is told");
}

static void run_rounds(struct pp_test_run *run, const struct link *link, HANDLE child) {
    for (unsigned int round = 0U; round < PP_CODE_ROUNDS; round++) {
        if (k_rounds[round].make != NULL && !change_code(run, link, child, round)) {
            return;
        }
        const HANDLE either[] = {link->ready, child};
        const DWORD ended = WaitForMultipleObjects(2U, either, FALSE, PP_CODE_WAIT);
        if (!pp_test_check(run, ended == WAIT_OBJECT_0, "the child finishes the round")) {
            return;
        }
        const bool is_new = link->shared->values[round] == round + 1U;
        pp_test_line(run, "child_code: %s: %s", k_rounds[round].text,
                     is_new ? "ran" : "an old translation ran");
        (void)pp_test_check(run, is_new, "the code returns the new value");
    }
}

static bool start_child(PROCESS_INFORMATION *child) {
    char path[PP_CODE_PATH_SIZE];
    const DWORD length = GetModuleFileNameA(NULL, path, (DWORD)sizeof path);
    if (length == 0U || length >= sizeof path) {
        return false;
    }
    char command[PP_CODE_PATH_SIZE + PP_CODE_NAME_SIZE];
    (void)snprintf(command, sizeof command, "\"%s\" child %lu", path, GetCurrentProcessId());
    STARTUPINFOA startup;
    memset(&startup, 0, sizeof startup);
    startup.cb = (DWORD)sizeof startup;
    return CreateProcessA(path, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, child) !=
           FALSE;
}

static void run_parent(struct pp_test_run *run) {
    struct link link;
    memset(&link, 0, sizeof link);
    if (!open_link(&link, GetCurrentProcessId())) {
        (void)pp_test_check(run, false, "the objects are made");
        return;
    }
    PROCESS_INFORMATION child;
    memset(&child, 0, sizeof child);
    if (!start_child(&child)) {
        (void)pp_test_check(run, false, "the child starts");
        return;
    }
    run_rounds(run, &link, child.hProcess);
    if (run->failures > 0U) {
        (void)TerminateProcess(child.hProcess, 1U);
    }
    DWORD code = 0U;
    const DWORD ended = WaitForSingleObject(child.hProcess, PP_CODE_WAIT);
    if (pp_test_check(run, ended == WAIT_OBJECT_0, "the child ends") &&
        GetExitCodeProcess(child.hProcess, &code) != FALSE) {
        pp_test_line(run, "child_code: the child exited with %lu", code);
    }
    (void)CloseHandle(child.hThread);
    (void)CloseHandle(child.hProcess);
}

int main(int argc, char **argv) {
    if (argc == 3 && strcmp(argv[1], "child") == 0) {
        return run_child(strtoul(argv[2], NULL, 10));
    }
    struct pp_test_run run = {"child_code", 0U, false};
    run_parent(&run);
    return pp_test_finish(&run, 0);
}
