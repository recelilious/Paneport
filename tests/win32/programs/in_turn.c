// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// in_turn.exe: starts other test programs one after another, each as a process of its own with the
// standard handles of this one, so that one opening of the app on a phone runs all the graphics
// checks. It also shows whether a program that starts others works there
// (docs/design/pseudo-processes.md).
//
//   in_turn.exe graphics    the graphics programs that lie beside it, from harmless to risky,
//                           because a fault of the graphics layer can end the whole app
//   in_turn.exe graphics32  their 32-bit builds, x86_<name>.exe, in the same order. Every program
//                           of the list has one
//   in_turn.exe check       a test of in_turn.exe itself, without graphics: it runs itself as
//                           programs that end in the ways that it must tell apart
//   in_turn.exe other       checksum.exe twice, in the build of the other architecture, which the
//                           case puts beside it: a 64-bit program starts a 32-bit one, or the
//                           other way
//   in_turn.exe check-child end-0 | end-7 | wait | crash   one of the programs of check
//
// A program passes when it ends with exit code 0 within 300 seconds. One that runs longer is ended,
// and one that cannot be started is named with the error; both count as failed, and the next one
// runs. Before a program comes a line with its place, name and arguments, and after it one with how
// it ended. At the end come a table with a line for each program and the result line.
//
// None of the graphics programs needs the display with the arguments of the list: each draws into
// textures of its own or draws nothing, and the window that dxgi_calls.exe makes is never shown.
// Left out are the programs and arguments that draw to the display, such as d3d11_load.exe and
// swap_chains.exe, and d3d11_compute.exe refused, d3d11_edges.exe no-vertex-shader and
// d3d11_stages.exe gap-short, which are made to try what may end the program or hang the GPU. So is
// d3d11_calls.exe d3d12-first, which asks for Direct3D 12.
// Each program of the list ends with 0 when every check passes, and with --survive also when a gap
// step is left out or wrong. So a gap that is known fails no run, and the step's own line says what
// it came to (docs/design/graphics-dxmt.md section 7).

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

// How long a program may run, how long the one of check that never ends may run, and how long
// that one stays when nothing ends it, in milliseconds. It outlives its limit by far, so that a
// limit that is not kept is seen, and does not stay for ever.
#define LIMIT_MS 300000U
#define CHECK_LIMIT_MS 2000U
#define CHECK_STAY_MS 60000U

// The most programs of a list, and the bytes of a program's name with its arguments and of its
// verdict.
#define LIST_MAX 24U
#define NAME_MAX_BYTES 96U
#define VERDICT_BYTES 64U
#define PATH_CAPACITY 1024U
#define COMMAND_CAPACITY 2048U

// The largest exit code that is printed as a number in decimal.
#define SMALL_CODE_MAX 255U

// One program of a list: the name of its file beside in_turn.exe, or NULL for in_turn.exe itself,
// and its arguments. limit_ms is 0 for LIMIT_MS. expected is the verdict that check and other want,
// and NULL in the lists of the graphics programs, where every one must pass.
struct program {
    const char *file;
    const char *arguments;
    DWORD limit_ms;
    const char *expected;
};

// From harmless to risky. The gap rows of Direct3D 10 and Direct2D have run to their end on a Mac.
// A step of d3d11_edges.exe may end the program, and the last two runs may also lose the work of
// the GPU.
static const struct program graphics[] = {
    {.file = "dxgi_calls.exe", .arguments = ""},
    {.file = "d3d11_calls.exe", .arguments = ""},
    {.file = "d3d11_draws.exe", .arguments = ""},
    {.file = "d3d11_draws.exe", .arguments = "bc"},
    {.file = "d3d11_scenes.exe", .arguments = ""},
    {.file = "d3d11_compute.exe", .arguments = ""},
    {.file = "direct2d.exe", .arguments = ""},
    {.file = "d3d10_draws.exe", .arguments = ""},
    {.file = "d3d10_stream.exe", .arguments = ""},
    {.file = "d3dx_textures.exe", .arguments = ""},
    {.file = "d3d10_draws.exe", .arguments = "--survive gaps"},
    {.file = "direct2d.exe", .arguments = "--survive gaps"},
    {.file = "d3d11_rules.exe", .arguments = ""},
    {.file = "d3d11_stages.exe", .arguments = ""},
    {.file = "d3d11_edges.exe", .arguments = ""},
    {.file = "d3d11_rules.exe", .arguments = "--survive vertices-stages"},
    {.file = "d3d11_rules.exe", .arguments = "--survive ask"},
    {.file = "d3d11_stages.exe", .arguments = "--survive gaps"},
};

static const struct program checks[] = {
    {.arguments = "check-child end-0", .expected = "pass"},
    {.arguments = "check-child end-7", .expected = "fail, exit code 7"},
    {
        .arguments = "check-child wait",
        .limit_ms = CHECK_LIMIT_MS,
        .expected = "fail, did not end within 2 s",
    },
    {.arguments = "check-child crash", .expected = "fail, exit code 0xC0000005"},
    {.file = "in_turn_absent.exe", .arguments = "", .expected = "fail, not started, error 2"},
};

static const struct program others[] = {
    {.file = "checksum.exe", .arguments = "", .expected = "pass"},
    {.file = "checksum.exe", .arguments = "7", .expected = "fail, exit code 7"},
};

#define COUNT_OF(list) (sizeof(list) / sizeof((list)[0]))

_Static_assert(COUNT_OF(graphics) <= LIST_MAX && COUNT_OF(checks) <= LIST_MAX,
               "a list is longer than the table of verdicts");

// A list to run: its programs, and what stands in front of each file name.
struct list {
    const struct program *programs;
    size_t count;
    const char *prefix;
};

// What one program of a list came to.
struct verdict {
    char name[NAME_MAX_BYTES];
    char text[VERDICT_BYTES];
};

// ---- one program ----

static void name_program(char *name, const struct list *list, const struct program *program) {
    (void)snprintf(name, NAME_MAX_BYTES, "%s%s%s%s", program->file != NULL ? list->prefix : "",
                   program->file != NULL ? program->file : "in_turn.exe",
                   program->arguments[0] != '\0' ? " " : "", program->arguments);
}

// Writes the path of the program: this program's own, or the file in its folder.
static bool make_path(wchar_t *path, const struct list *list, const struct program *program) {
    const DWORD length = GetModuleFileNameW(NULL, path, PATH_CAPACITY);
    if (length == 0U || length >= PATH_CAPACITY) {
        return false;
    }
    if (program->file == NULL) {
        return true;
    }
    wchar_t *slash = wcsrchr(path, L'\\');
    if (slash == NULL) {
        return false;
    }
    const size_t folder = (size_t)(slash - path) + 1U;
    const int written =
        swprintf(path + folder, PATH_CAPACITY - folder, L"%hs%hs", list->prefix, program->file);
    return written > 0;
}

// This program's standard handle, made one that a child inherits, or NULL when there is none.
static HANDLE inheritable(DWORD which) {
    HANDLE handle = GetStdHandle(which);
    if (handle == NULL || handle == INVALID_HANDLE_VALUE) {
        return NULL;
    }
    (void)SetHandleInformation(handle, HANDLE_FLAG_INHERIT, HANDLE_FLAG_INHERIT);
    return handle;
}

// Starts the program with this one's standard handles. Returns ERROR_SUCCESS with the child's
// process handle, or the error.
static DWORD start_program(const struct list *list, const struct program *program,
                           struct pp_child *child) {
    wchar_t path[PATH_CAPACITY];
    wchar_t command[COMMAND_CAPACITY];
    if (!make_path(path, list, program) ||
        swprintf(command, COMMAND_CAPACITY, L"\"%ls\" %hs", path, program->arguments) < 0) {
        return ERROR_BAD_LENGTH;
    }
    STARTUPINFOW startup = {.cb = sizeof startup, .dwFlags = STARTF_USESTDHANDLES};
    startup.hStdInput = inheritable(STD_INPUT_HANDLE);
    startup.hStdOutput = inheritable(STD_OUTPUT_HANDLE);
    startup.hStdError = inheritable(STD_ERROR_HANDLE);
    PROCESS_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (CreateProcessW(path, command, NULL, NULL, TRUE, 0U, NULL, NULL, &startup, &information) ==
        FALSE) {
        const DWORD error = GetLastError();
        return error != ERROR_SUCCESS ? error : ERROR_GEN_FAILURE;
    }
    (void)CloseHandle(information.hThread);
    child->process = information.hProcess;
    return ERROR_SUCCESS;
}

// Waits for the end of the started program within the limit, and says how it ended in a line and
// in the verdict. pp_child_release ends one that still runs then.
static void await_program(struct pp_test_run *run, const struct pp_child *child, const char *place,
                          DWORD limit_ms, struct verdict *verdict) {
    const DWORD waited = WaitForSingleObject(child->process, limit_ms);
    if (waited == WAIT_TIMEOUT) {
        pp_test_line(run, "in_turn: %s: %s did not end within %lu s, ending it", place,
                     verdict->name, limit_ms / 1000UL);
        (void)snprintf(verdict->text, VERDICT_BYTES, "fail, did not end within %lu s",
                       limit_ms / 1000UL);
        return;
    }
    DWORD code = 0U;
    if (waited != WAIT_OBJECT_0 || GetExitCodeProcess(child->process, &code) == FALSE) {
        const DWORD error = GetLastError();
        pp_test_line(run, "in_turn: %s: the wait for %s failed with %lu", place, verdict->name,
                     error);
        (void)snprintf(verdict->text, VERDICT_BYTES, "fail, the wait failed, error %lu", error);
        return;
    }
    char number[16];
    (void)snprintf(number, sizeof number, code <= SMALL_CODE_MAX ? "%lu" : "0x%08lX", code);
    pp_test_line(run, "in_turn: %s: exit code %s", place, number);
    if (code == 0U) {
        (void)snprintf(verdict->text, VERDICT_BYTES, "pass");
    } else {
        (void)snprintf(verdict->text, VERDICT_BYTES, "fail, exit code %s", number);
    }
}

// Runs the program at the index of the list, and checks that its verdict is the one wanted.
static void run_program(struct pp_test_run *run, const struct list *list, size_t index,
                        struct verdict *verdict) {
    const struct program *program = &list->programs[index];
    char place[32];
    (void)snprintf(place, sizeof place, "%u of %u", (unsigned)index + 1U, (unsigned)list->count);
    name_program(verdict->name, list, program);
    pp_test_line(run, "in_turn: %s: %s", place, verdict->name);

    const LONGLONG start = pp_ticks_now();
    struct pp_child child = {NULL, NULL, NULL, NULL};
    const DWORD error = start_program(list, program, &child);
    if (error == ERROR_SUCCESS) {
        await_program(run, &child, place, program->limit_ms != 0U ? program->limit_ms : LIMIT_MS,
                      verdict);
        pp_child_release(&child);
        const unsigned long long tenths = pp_ticks_to_us(pp_ticks_now() - start) / 100000ULL;
        pp_test_line(run, "info: in_turn: %s took %llu.%llu s", place, tenths / 10ULL,
                     tenths % 10ULL);
    } else {
        pp_test_line(run, "in_turn: %s: %s cannot be started, error %lu", place, verdict->name,
                     error);
        (void)snprintf(verdict->text, VERDICT_BYTES, "fail, not started, error %lu", error);
    }

    const char *wanted = program->expected != NULL ? program->expected : "pass";
    char what[NAME_MAX_BYTES + (2U * VERDICT_BYTES) + sizeof place + 16U];
    (void)snprintf(what, sizeof what, "%s: %s: %s, not %s", place, verdict->name, verdict->text,
                   wanted);
    (void)pp_test_check(run, strcmp(verdict->text, wanted) == 0, what);
}

// ---- a list ----

static void run_list(struct pp_test_run *run, const struct list *list) {
    struct verdict verdicts[LIST_MAX];
    unsigned passed = 0U;
    pp_test_line(run, "in_turn: %u programs, each in a process of its own", (unsigned)list->count);
    for (size_t index = 0U; index < list->count; index++) {
        run_program(run, list, index, &verdicts[index]);
        passed += strcmp(verdicts[index].text, "pass") == 0 ? 1U : 0U;
    }
    pp_test_line(run, "in_turn: the verdicts:");
    for (size_t index = 0U; index < list->count; index++) {
        pp_test_line(run, "in_turn: %2u %s: %s", (unsigned)index + 1U, verdicts[index].name,
                     verdicts[index].text);
    }
    pp_test_line(run, "in_turn: %u of %u programs passed", passed, (unsigned)list->count);
}

// ---- the programs of check ----

// Has the process end with the code of its exception, without the system's dialog and without
// Wine's report.
static LONG WINAPI end_with_exception_code(EXCEPTION_POINTERS *information) {
    (void)information;
    return EXCEPTION_EXECUTE_HANDLER;
}

static int read_address_zero(struct pp_test_run *run) {
    (void)SetErrorMode(SEM_NOGPFAULTERRORBOX | SEM_FAILCRITICALERRORS);
    (void)SetUnhandledExceptionFilter(end_with_exception_code);
    // The pointer itself is volatile, so that the compiler cannot know its value and has to emit
    // the read.
    const volatile int *volatile nowhere = NULL;
    // NOLINTNEXTLINE(clang-analyzer-core.NullDereference): the crash is what this child is for.
    const int value = *nowhere;
    pp_test_line(run, "in_turn: child: the read gave %d", value);
    return PP_TEST_EXIT_FAILURE;
}

static int check_child(struct pp_test_run *run, const char *way) {
    if (strcmp(way, "end-0") == 0) {
        pp_test_line(run, "in_turn: child: ends with 0");
        return 0;
    }
    if (strcmp(way, "end-7") == 0) {
        pp_test_line(run, "in_turn: child: ends with 7");
        return 7;
    }
    if (strcmp(way, "wait") == 0) {
        // No line: a child that a loaded machine starts late may be ended before it prints one.
        Sleep(CHECK_STAY_MS);
        return PP_CHILD_EXIT_ORPHAN;
    }
    if (strcmp(way, "crash") == 0) {
        pp_test_line(run, "in_turn: child: reads address 0");
        return read_address_zero(run);
    }
    return PP_CHILD_EXIT_SETUP;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"in_turn", 0U, false};
    const char *mode = argc >= 2 ? argv[1] : "";
    if (argc == 3 && strcmp(mode, "check-child") == 0) {
        return check_child(&run, argv[2]);
    }
    struct list list = {graphics, COUNT_OF(graphics), ""};
    if (argc == 2 && strcmp(mode, "graphics32") == 0) {
        list.prefix = "x86_";
    } else if (argc == 2 && strcmp(mode, "check") == 0) {
        list.programs = checks;
        list.count = COUNT_OF(checks);
    } else if (argc == 2 && strcmp(mode, "other") == 0) {
        list.programs = others;
        list.count = COUNT_OF(others);
    } else if (argc != 2 || strcmp(mode, "graphics") != 0) {
        (void)pp_test_check(&run, false,
                            "the only argument is graphics, graphics32, check or other");
        return pp_test_finish(&run, 0);
    }
    pp_test_line(&run, "in_turn: an %s build", PP_TEST_ARCHITECTURE);
    run_list(&run, &list);
    return pp_test_finish(&run, 0);
}
