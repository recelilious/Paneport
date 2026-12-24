// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "end_cases.h"

#include <stdlib.h>
#include <string.h>

// ---- work with Wine ----

#define BLOCK_COUNT 16U
#define BLOCK_BYTES 700U
#define MEMORY_BYTES 65536U
#define PICTURE_SIZE 8

// Frees the blocks of the process's heap one by one, and the others with their heap.
static bool use_heaps(void) {
    HANDLE heap = HeapCreate(0U, 0U, 0U);
    if (heap == NULL) {
        return false;
    }
    void *blocks[BLOCK_COUNT];
    bool good = true;
    for (size_t index = 0U; index < BLOCK_COUNT; index++) {
        blocks[index] =
            HeapAlloc((index & 1U) != 0U ? heap : GetProcessHeap(), 0U, (index + 1U) * BLOCK_BYTES);
        good = (good && blocks[index] != NULL) != 0;
    }
    for (size_t index = 0U; index < BLOCK_COUNT; index += 2U) {
        good = (HeapFree(GetProcessHeap(), 0U, blocks[index]) != FALSE && good) != 0;
    }
    return (HeapDestroy(heap) != FALSE && good) != 0;
}

static bool use_window(void) {
    const wchar_t text[] = L"paneport";
    HWND window = CreateWindowExW(0U, L"STATIC", L"", 0U, 0, 0, 8, 8, HWND_MESSAGE, NULL,
                                  GetModuleHandleW(NULL), NULL);
    if (window == NULL) {
        return false;
    }
    const bool good =
        (SetWindowTextW(window, text) != FALSE &&
         GetWindowTextLengthW(window) == (int)(sizeof text / sizeof text[0]) - 1) != 0;
    return (DestroyWindow(window) != FALSE && good) != 0;
}

static bool use_drawing(void) {
    HDC context = CreateCompatibleDC(NULL);
    if (context == NULL) {
        return false;
    }
    BITMAPINFO picture;
    memset(&picture, 0, sizeof picture);
    picture.bmiHeader.biSize = sizeof picture.bmiHeader;
    picture.bmiHeader.biWidth = PICTURE_SIZE;
    picture.bmiHeader.biHeight = PICTURE_SIZE;
    picture.bmiHeader.biPlanes = 1U;
    picture.bmiHeader.biBitCount = 32U;
    void *bits = NULL;
    HBITMAP bitmap = CreateDIBSection(context, &picture, DIB_RGB_COLORS, &bits, NULL, 0U);
    bool good = false;
    if (bitmap != NULL) {
        HGDIOBJ before = SelectObject(context, bitmap);
        good = (PatBlt(context, 0, 0, PICTURE_SIZE, PICTURE_SIZE, WHITENESS) != FALSE &&
                GetPixel(context, 1, 1) == RGB(255, 255, 255)) != 0;
        (void)SelectObject(context, before);
        good = (DeleteObject(bitmap) != FALSE && good) != 0;
    }
    return (DeleteDC(context) != FALSE && good) != 0;
}

static bool use_file(void) {
    wchar_t folder[MAX_PATH];
    wchar_t path[MAX_PATH];
    if (GetTempPathW(MAX_PATH, folder) == 0U || GetTempFileNameW(folder, L"pp", 0U, path) == 0U) {
        return false;
    }
    HANDLE file = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, 0U, NULL, OPEN_EXISTING,
                              FILE_FLAG_DELETE_ON_CLOSE, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    const char text[] = "paneport";
    char back[sizeof text] = "";
    DWORD written = 0U;
    DWORD read = 0U;
    const bool good = (WriteFile(file, text, sizeof text, &written, NULL) != FALSE &&
                       written == sizeof text && SetFilePointer(file, 0, NULL, FILE_BEGIN) == 0U &&
                       ReadFile(file, back, sizeof back, &read, NULL) != FALSE &&
                       read == sizeof text && memcmp(back, text, sizeof text) == 0) != 0;
    return (CloseHandle(file) != FALSE && good) != 0;
}

static bool use_memory(void) {
    unsigned char *memory =
        VirtualAlloc(NULL, MEMORY_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (memory == NULL) {
        return false;
    }
    memory[MEMORY_BYTES - 1U] = 1U;
    DWORD protection = 0U;
    const bool good = (VirtualProtect(memory, MEMORY_BYTES, PAGE_READONLY, &protection) != FALSE &&
                       protection == PAGE_READWRITE && memory[MEMORY_BYTES - 1U] == 1U) != 0;
    return (VirtualFree(memory, 0U, MEM_RELEASE) != FALSE && good) != 0;
}

enum pp_work pp_work_with_wine(volatile LONG *done) {
    static bool (*const k_parts[])(void) = {
        use_heaps, use_window, use_drawing, use_file, use_memory,
    };
    _Static_assert(sizeof k_parts / sizeof k_parts[0] == PP_WORK_ALL, "each part has its number");
    size_t count = 0U;
    while (count < PP_WORK_ALL && k_parts[count]()) {
        count++;
        if (done != NULL) {
            (void)InterlockedExchange(done, (LONG)count);
        }
    }
    return (enum pp_work)count;
}

static DWORD WINAPI work_thread(LPVOID parameter) {
    (void)parameter;
    return (DWORD)pp_work_with_wine(NULL);
}

bool pp_work_goes_on(struct pp_test_run *run) {
    HANDLE thread = CreateThread(NULL, 0U, work_thread, NULL, 0U, NULL);
    if (!pp_test_check(run, thread != NULL, "a thread starts")) {
        return false;
    }
    DWORD done = PP_WORK_NONE;
    const bool ended = (WaitForSingleObject(thread, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0 &&
                        GetExitCodeThread(thread, &done) != FALSE) != 0;
    (void)CloseHandle(thread);
    if (!pp_test_check(run, ended, "the process's work with Wine comes to an end")) {
        return false;
    }
    if (!pp_test_check(run, done == PP_WORK_ALL, "the process's work with Wine succeeds")) {
        pp_test_line(run, "%s: the last part that worked was %lu", run->program, done);
        return false;
    }
    return true;
}

// ---- what is left after an end ----

bool pp_end_counts(struct pp_test_run *run, struct pp_harness_call *counts) {
    // This thread is one of those that it counts.
    return (pp_test_check(run, pp_harness_count(counts, false),
                          "this Wine has the call for the harness") &&
            pp_test_check(run, counts->threads != 0U,
                          "the call counts the threads, as it does in single-process mode")) != 0;
}

bool pp_end_wait(struct pp_test_run *run, struct pp_harness_call *counts) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
    while (pp_end_counts(run, counts)) {
        if (counts->processes == 0U) {
            return true;
        }
        if (pp_ticks_now() >= end) {
            return pp_test_check(run, false, "nothing is left of a process that has ended");
        }
        Sleep(1U);
    }
    return false;
}

static bool check_count(struct pp_test_run *run, const char *what, ULONG count, ULONG expected) {
    if (pp_test_check(run, count == expected, what)) {
        return true;
    }
    pp_test_line(run, "%s: the count is %lu, not %lu", run->program, count, expected);
    return false;
}

bool pp_end_check(struct pp_test_run *run, const struct pp_harness_call *before,
                  const struct pp_end_change *change) {
    struct pp_harness_call now;
    if (!pp_end_wait(run, &now)) {
        return false;
    }
    const bool turned = check_count(run, "the callbacks under the lock are turned back",
                                    now.turned_back - before->turned_back, change->turned_back);
    const bool logged = check_count(run, "the log names the threads that have not left in time",
                                    now.late_ends - before->late_ends, change->late_ends);
    return (turned && logged) != 0;
}

bool pp_end_lock_is_free(struct pp_test_run *run) {
    struct pp_harness_call call = {.flags = PP_HARNESS_LOCK, .lock_ms = PP_CHILD_END_BOUND_MS};
    return pp_test_check(run, pp_harness_make(&call), "the harness's lock is free");
}

// ---- what a child reports ----

static DWORD g_shutdown_slot;

static void NTAPI on_shutdown(PVOID value) {
    struct pp_end_report *report = value;
    report->shutdown_ticks = pp_ticks_now();
    (void)InterlockedExchange(&report->shutdown_state, report->call.state);
    (void)pp_work_with_wine(&report->shutdown_work);
}

bool pp_shutdown_prepare(void) {
    g_shutdown_slot = FlsAlloc(on_shutdown);
    return g_shutdown_slot != FLS_OUT_OF_INDEXES;
}

void pp_shutdown_report(struct pp_end_report *report) {
    (void)FlsSetValue(g_shutdown_slot, report);
}

void pp_exit_process(struct pp_end_report *report, UINT code) {
    pp_shutdown_report(report);
    report->exit_ticks = pp_ticks_now();
    ExitProcess(code);
}

int pp_linger(const struct pp_child_self *self) {
    while (!pp_child_self_over(self)) {
        Sleep(PP_PLACE_SETTLE_MS);
    }
    return PP_CHILD_EXIT_ORPHAN;
}

bool pp_child_start_row(struct pp_test_run *run, struct pp_child *child, const char *role,
                        size_t row) {
    const char option[2] = {(char)('0' + row), '\0'};
    return pp_child_start(run, child, role, (unsigned)row + 1U, option);
}

size_t pp_child_row(const struct pp_child_self *self) {
    return (size_t)(unsigned char)(self->option[0] - '0');
}

// ---- roles ----

static int run_child(const struct pp_child_role *role, const char *program, int argc,
                     char *const *argv) {
    struct pp_child_self self;
    if (!pp_child_self_open(&self, program, argc, argv) || !pp_places_open()) {
        return PP_CHILD_EXIT_SETUP;
    }
    return role->run(&self);
}

static void run_parent(struct pp_test_run *run, const struct pp_parent_role *role, int argc,
                       char *const *argv) {
    unsigned long count = 0U;
    if (role->count_max != 0U) {
        char *end = NULL;
        count = argc == 3 ? strtoul(argv[2], &end, 10) : 0U;
        if (!pp_test_check(run, (count >= 1U && count <= role->count_max && *end == '\0') != 0,
                           "the argument after the role is a count in its range")) {
            return;
        }
    } else if (!pp_test_check(run, argc == 2, "the role takes no argument")) {
        return;
    }
    if (pp_test_check(run, pp_places_open(), "the program is set up")) {
        role->run(run, (unsigned)count);
    }
}

int pp_run_role(const struct pp_roles *roles, int argc, char *const *argv) {
    const char *name = argc >= 2 ? argv[1] : "";
    for (size_t index = 0U; index < roles->child_count; index++) {
        if (strcmp(name, roles->children[index].name) == 0) {
            return run_child(&roles->children[index], roles->program, argc, argv);
        }
    }
    struct pp_test_run run = {roles->program, 0U, false};
    for (size_t index = 0U; index < roles->parent_count; index++) {
        if (strcmp(name, roles->parents[index].name) == 0) {
            run_parent(&run, &roles->parents[index], argc, argv);
            return pp_test_finish(&run, 0);
        }
    }
    (void)pp_test_check(&run, false, "the first argument is a role");
    return pp_test_finish(&run, 0);
}
