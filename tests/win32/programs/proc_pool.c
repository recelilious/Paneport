// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_pool.exe, the program of the cases pool_children and pool_images (S8.1.4,
// docs/design/pseudo-processes.md sections 9.3 and 9.4): a program that starts more children than
// the JIT code pool has room for. It sees one failure, and everything else goes on.
//
//   proc_pool.exe <least> <starts>
//
// The parent starts children, which get ready and wait, until one of them finds no room. Two things
// can run out, and the program takes either, since the harness's check of the pool's counters says
// which one it was:
//
//   - the room for generated code: the child does not start, and CreateProcess says that there is
//     not enough memory;
//   - the room for the native code of images: the child starts and cannot load its modules, so it
//     ends by itself, with the loader's status, before it is ready.
//
// At least <least> children must be ready by then, and each of them must still run after it. The
// parent then ends the oldest child and starts another one in its place, which must get ready, and
// does so until <starts> children were started in all. That number is fixed because how many find
// room can differ by one from run to run, and the case names how many processes there are. At the
// end every child gets the word to end, and must end with its own code.
//
// Windows itself refuses none of so few children, so this program passes only in pool mode.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_pool"

// More children than any pool of the cases has room for, and than any case starts.
#define MAX_CHILDREN 24U

// The exit code of the first child that got the word to end, to which each adds its number, and of
// one that was terminated.
#define EXIT_BASE 100U
#define KILL_CODE 77U

// The pause between two looks of a waiting child, in milliseconds.
#define STEP_MS 10U

// What a child ends with when its modules find no room: the status of the module that did not fit,
// of a module that needs it, or of one that could not start for want of memory.
#define STATUS_CODE_NO_MEMORY 0xC0000017UL
#define STATUS_CODE_DLL_NOT_FOUND 0xC0000135UL
#define STATUS_CODE_DLL_INIT_FAILED 0xC0000142UL

// What a child finds in its page.
struct child_page {
    volatile LONG go;
};

// The children that run, from the oldest to the newest, each with its number, and how many were
// started so far.
struct children {
    struct pp_child list[MAX_CHILDREN];
    unsigned numbers[MAX_CHILDREN];
    unsigned count;
    unsigned started;
};

// What became of a start.
enum start_result {
    START_READY,
    START_NO_ROOM,
    START_FAILED,
};

// Waits until the child is ready or has ended. A child that ended first found no room when its
// exit code says so; what else happened is a failed check.
static enum start_result wait_for_child(struct pp_test_run *run, const struct pp_child *child) {
    // The event is the first handle, so it wins when the child ends right after it was ready.
    const HANDLE handles[2] = {child->ready, child->process};
    const DWORD waited = WaitForMultipleObjects(2U, handles, FALSE, PP_CHILD_SETUP_BOUND_MS);
    if (waited == WAIT_OBJECT_0) {
        return START_READY;
    }
    if (!pp_test_check(run, waited == WAIT_OBJECT_0 + 1U, "a child gets ready or ends")) {
        return START_FAILED;
    }
    DWORD code = 0U;
    const bool read = GetExitCodeProcess(child->process, &code) != FALSE;
    const bool no_room =
        (read && (code == STATUS_CODE_NO_MEMORY || code == STATUS_CODE_DLL_NOT_FOUND ||
                  code == STATUS_CODE_DLL_INIT_FAILED)) != 0;
    if (!pp_test_check(run, no_room, "a child that ends before it is ready found no memory")) {
        pp_test_line(run, "%s: its exit code was 0x%08lx", run->program, code);
        return START_FAILED;
    }
    pp_test_line(run, "info: child %lu ended with 0x%08lx", GetProcessId(child->process), code);
    return START_NO_ROOM;
}

// Starts the next child. One that is ready joins the list.
static enum start_result start_next(struct pp_test_run *run, struct children *children) {
    struct pp_child child;
    const unsigned number = children->started;
    const DWORD error = pp_child_try_start(run, &child, "wait-child", number, NULL);
    if (error != ERROR_SUCCESS) {
        if (pp_test_check(run, error == ERROR_NOT_ENOUGH_MEMORY,
                          "a start that fails says that there is not enough memory")) {
            pp_test_line(run, "info: start %u was refused", number + 1U);
            return START_NO_ROOM;
        }
        pp_test_line(run, "%s: CreateProcessW failed with %lu", run->program, error);
        return START_FAILED;
    }
    children->started++;
    const enum start_result result = wait_for_child(run, &child);
    if (result != START_READY) {
        pp_child_release(&child);
        return result;
    }
    children->list[children->count] = child;
    children->numbers[children->count] = number;
    children->count++;
    return START_READY;
}

// Starts children until one finds no room, which must come before <starts> are there.
static bool fill_the_pool(struct pp_test_run *run, struct children *children, unsigned least,
                          unsigned starts) {
    enum start_result result = START_READY;
    while (result == START_READY && children->started < starts) {
        result = start_next(run, children);
    }
    if (result == START_FAILED ||
        !pp_test_check(run, result == START_NO_ROOM, "a child finds no room")) {
        return false;
    }
    pp_test_line(run, "info: %u children were ready before that", children->count);
    if (!pp_test_check(run, children->count >= least, "enough children found room")) {
        return false;
    }
    pp_test_line(run, "%s: the children got ready until one found no room", run->program);
    return true;
}

// Whether every child of the list still runs.
static bool all_run(struct pp_test_run *run, const struct children *children) {
    for (unsigned index = 0U; index < children->count; index++) {
        if (!pp_test_check(run, pp_child_runs(&children->list[index]), "a child runs on")) {
            return false;
        }
    }
    return true;
}

// Terminates the oldest child, takes it out of the list and starts another one, which must find the
// room that it leaves.
static bool replace_oldest(struct pp_test_run *run, struct children *children) {
    const bool ended = pp_child_kill(run, &children->list[0], KILL_CODE);
    pp_child_release(&children->list[0]);
    children->count--;
    memmove(&children->list[0], &children->list[1], children->count * sizeof children->list[0]);
    memmove(&children->numbers[0], &children->numbers[1],
            children->count * sizeof children->numbers[0]);
    const bool started = pp_test_check(run, start_next(run, children) == START_READY,
                                       "a child finds the room of one that ended");
    return (ended && started) != 0;
}

// Tells every child to end, and checks that each does with its own code.
static bool end_all(struct pp_test_run *run, const struct children *children) {
    for (unsigned index = 0U; index < children->count; index++) {
        struct child_page *page = children->list[index].page;
        InterlockedExchange(&page->go, 1);
    }
    bool all = true;
    for (unsigned index = 0U; index < children->count; index++) {
        if (!pp_child_ends_with(run, &children->list[index],
                                EXIT_BASE + children->numbers[index])) {
            all = false;
        }
    }
    return all;
}

static void run_parent(struct pp_test_run *run, unsigned least, unsigned starts) {
    // Static, because a list of so many children is much for a stack.
    static struct children children;
    bool good = fill_the_pool(run, &children, least, starts);
    if (good && all_run(run, &children)) {
        pp_test_line(run, "%s: the others went on", run->program);
    }
    // At least one child has to take the place of another, or the next line would say nothing.
    good = (good && pp_test_check(run, children.started < starts,
                                  "a start is left for a child that takes a place")) != 0;
    while (good && children.started < starts) {
        good = replace_oldest(run, &children);
    }
    if (good) {
        pp_test_line(run, "%s: children started in the places of those that ended", run->program);
    }
    if (good && end_all(run, &children)) {
        pp_test_line(run, "%s: every child ended with its own code", run->program);
    }
    for (unsigned index = 0U; index < children.count; index++) {
        pp_child_release(&children.list[index]);
    }
}

// Gets ready and waits for the parent's word.
static int child_wait(const struct pp_child_self *self, unsigned number) {
    const struct child_page *page = self->page;
    if (!pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (page->go == 0) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        Sleep(STEP_MS);
    }
    return (int)(EXIT_BASE + number);
}

// Reads a number from 1 to the most that the program takes. Returns 0 for anything else.
static unsigned read_number(const char *text, unsigned most) {
    unsigned number = 0U;
    for (const char *digit = text; *digit != '\0'; digit++) {
        if (*digit < '0' || *digit > '9' || number > most) {
            return 0U;
        }
        number = (number * 10U) + (unsigned)(*digit - '0');
    }
    return number <= most ? number : 0U;
}

int main(int argc, char **argv) {
    // pp_child_start's arguments: the role, the parent's process id and the child's number.
    if (argc >= 4 && strcmp(argv[1], "wait-child") == 0) {
        struct pp_child_self self;
        if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
            return PP_CHILD_EXIT_SETUP;
        }
        return child_wait(&self, read_number(argv[3], MAX_CHILDREN));
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    const unsigned least = argc == 3 ? read_number(argv[1], MAX_CHILDREN) : 0U;
    const unsigned starts = argc == 3 ? read_number(argv[2], MAX_CHILDREN) : 0U;
    if (pp_test_check(&run, (least > 0U && least < starts) != 0,
                      "the arguments are the least number of children that find room, and the "
                      "number of starts, which is higher and at most 24")) {
        run_parent(&run, least, starts);
    }
    return pp_test_finish(&run, 0);
}
