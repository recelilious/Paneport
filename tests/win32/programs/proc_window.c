// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_window.exe, the program of the cases child_window and launcher_restored (S8.1.5,
// docs/design/pseudo-processes.md sections 7.5 and 8): the windows of an ended process go with it,
// and what was behind them comes back.
//
//   proc_window.exe covered [harness]
//   proc_window.exe minimized [harness]
//
// "covered": the parent shows a window of one color. Its children, one after another, each show one
// of another color in front of it, and end:
//
//   1. by ExitProcess, without closing the window;
//   2. by the parent's TerminateProcess, while they wait for messages;
//   3. by the parent's TerminateProcess, while they draw without a pause.
//
// After each end no window of the child may be left, and the parent must be asked for the keys
// again. "minimized" is a launcher that gets out of the way of its game: the parent minimizes its
// window before it starts each child, and the children end the same way, with one more in front
// that ends before it has a window. Nobody can press a button of the task bar on a phone, so Wine's
// driver for it brings the launcher's window back when the last window in front of it goes with its
// process.
//
// "harness" is for the cases: the windows then cover the monitor, and at the end the parent keeps
// its window until the harness made the file C:\paneport-tests\read, which says that it read the
// layer. The layer must then show the parent's color alone. Without "harness", for a run by hand,
// the windows are small, none takes the focus, and the parent brings its own window back, as the
// user would on Windows. The lines are the same but for the one that starts with "info: ".

#include <stdbool.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_window"

// The exit codes of a child that ended itself and of one that was terminated.
#define EXIT_CODE 23U
#define KILL_CODE 77U

// How often a child that draws without a pause has drawn before it is terminated, and the longest
// pause between the two, in microseconds.
#define DRAWS_BEFORE_END 20
#define DRAWING_DELAY_US 20000U

// The pause between two looks at a state that no message announces, how long the program waits for
// the harness at the end, in milliseconds, and after how many looks a window asks for the focus
// again.
#define STEP_MS 20U
#define HOLD_MS 60000U
#define FOCUS_RETRY_STEPS 10U

// The small windows of a run by hand: the parent's, and the children's beside it.
#define SMALL_WIDTH 160
#define SMALL_HEIGHT 120
#define SMALL_TOP 24
#define SMALL_PARENT_LEFT 24
#define SMALL_CHILD_LEFT 200

#define RANDOM_SEED 0x2545F491U

#define PARENT_COLOR RGB(40, 160, 90)
#define CHILD_COLOR RGB(200, 60, 40)

// What a child writes to its page.
struct report {
    // The child's window. A window handle has 32 significant bits in every process.
    volatile LONG window;
    // How often the child has drawn it.
    volatile LONG draws;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- windows ----

struct look {
    COLORREF color;
    int left;
    bool covers;
};

// Opens a window of the look's color and shows it. The user data is the counter of its draws, or
// NULL.
static HWND open_window(struct pp_calls *calls, WNDPROC procedure, const struct look *look,
                        volatile LONG *draws) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = procedure,
        .hInstance = GetModuleHandleW(NULL),
        .hbrBackground = CreateSolidBrush(look->color),
        .lpszClassName = L"PaneportProcWindow",
    };
    const int width = look->covers ? GetSystemMetrics(SM_CXSCREEN) : SMALL_WIDTH;
    const int height = look->covers ? GetSystemMetrics(SM_CYSCREEN) : SMALL_HEIGHT;
    const DWORD extended = look->covers ? 0U : WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
    pp_calls_begin(calls);
    HWND window = NULL;
    if (RegisterClassW(&window_class) != 0) {
        window =
            CreateWindowExW(extended, window_class.lpszClassName, L"Paneport window test", WS_POPUP,
                            look->covers ? 0 : look->left, look->covers ? 0 : SMALL_TOP, width,
                            height, NULL, NULL, window_class.hInstance, NULL);
    }
    const HRESULT result = window != NULL ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    if (!pp_calls_note(calls, "CreateWindowExW", result)) {
        return NULL;
    }
    (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)draws);
    (void)ShowWindow(window, look->covers ? SW_SHOW : SW_SHOWNOACTIVATE);
    (void)UpdateWindow(window);
    return window;
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message != WM_PAINT) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    // The background of the class is all that there is to draw.
    PAINTSTRUCT paint;
    (void)BeginPaint(window, &paint);
    (void)EndPaint(window, &paint);
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps the pointer as a number.
    volatile LONG *draws = (volatile LONG *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (draws != NULL) {
        (void)InterlockedIncrement(draws);
    }
    return 0;
}

// Handles the messages that wait.
static void pump_messages(struct pp_calls *calls) {
    for (;;) {
        MSG message;
        pp_calls_begin(calls);
        const BOOL found = PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE);
        (void)pp_calls_note(calls, "PeekMessageW", S_OK);
        if (found == FALSE) {
            return;
        }
        (void)DispatchMessageW(&message);
    }
}

// Waits for a message, for one step at most, and handles those that came.
static void pump_for_a_step(struct pp_calls *calls) {
    (void)MsgWaitForMultipleObjectsEx(0U, NULL, STEP_MS, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
    pump_messages(calls);
}

// Whether keys go to the window and it is on the screen.
static bool is_in_front(HWND window) {
    return (GetForegroundWindow() == window && GetFocus() == window && IsIconic(window) == FALSE) !=
           0;
}

// Takes the foreground for the window and waits until keys go to it.
static bool take_focus(struct pp_calls *calls, HWND window) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_SETUP_BOUND_MS);
    pump_messages(calls);
    for (unsigned step = 0U; !is_in_front(window); step++) {
        if (pp_ticks_now() >= end) {
            return false;
        }
        if (step % FOCUS_RETRY_STEPS == 0U) {
            (void)PP_CALL(calls, "SetForegroundWindow",
                          SetForegroundWindow(window) != FALSE ? S_OK : S_FALSE);
            (void)SetActiveWindow(window);
            (void)SetFocus(window);
        }
        pump_for_a_step(calls);
    }
    return true;
}

// ---- the children ----

// Opens the child's window in front of the parent's and tells the parent once it is drawn.
static bool show_child(const struct pp_child_self *self, struct pp_calls *calls) {
    struct report *report = self->page;
    const struct look look = {CHILD_COLOR, SMALL_CHILD_LEFT, strcmp(self->option, "harness") == 0};
    HWND window = open_window(calls, window_procedure, &look, &report->draws);
    if (window == NULL || (look.covers && !PP_CALL(calls, "the wait for the focus",
                                                   take_focus(calls, window) ? S_OK : E_FAIL))) {
        return false;
    }
    (void)InterlockedExchange(&report->window, (LONG)(LONG_PTR)window);
    while (report->draws == 0 && !pp_child_self_over(self)) {
        pump_for_a_step(calls);
    }
    return pp_child_self_ready(self);
}

// Ends itself with the window open.
static int child_exit(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    if (!show_child(self, &calls)) {
        return pp_child_self_fail(self, &calls);
    }
    ExitProcess(EXIT_CODE);
}

static int child_wait(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    if (!show_child(self, &calls)) {
        return pp_child_self_fail(self, &calls);
    }
    while (!pp_child_self_over(self)) {
        pump_for_a_step(&calls);
    }
    return PP_CHILD_EXIT_ORPHAN;
}

static int child_draw(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    const struct report *report = self->page;
    if (!show_child(self, &calls)) {
        return pp_child_self_fail(self, &calls);
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the page carries the handle as a number.
    HWND window = (HWND)(LONG_PTR)report->window;
    while (!pp_child_self_over(self)) {
        (void)InvalidateRect(window, NULL, TRUE);
        pump_messages(&calls);
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// Ends before it has a window, as a game does that misses a file.
static int child_no_window(const struct pp_child_self *self) {
    return pp_child_self_ready(self) ? (int)EXIT_CODE : PP_CHILD_EXIT_SETUP;
}

// ---- the parent ----

struct parent {
    struct pp_test_run *run;
    bool harness;
    bool minimizes;
    HWND window;
    struct pp_calls calls;
    // The children started so far, which numbers them, and the state of the pseudo-random sequence.
    unsigned children;
    unsigned random;
};

// Waits until the parent's window is back in front, which nobody asks for in the harness's form.
static bool comes_back(struct parent *parent) {
    if (!parent->harness) {
        if (parent->minimizes) {
            (void)ShowWindow(parent->window, SW_SHOWNOACTIVATE);
        }
        pump_messages(&parent->calls);
        return IsIconic(parent->window) == FALSE;
    }
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
    while (!is_in_front(parent->window) && pp_ticks_now() < end) {
        pump_for_a_step(&parent->calls);
    }
    return is_in_front(parent->window);
}

// Gets the parent's window out of the way, and starts a child.
static bool start_child(struct parent *parent, struct pp_child *child, const char *role) {
    if (parent->minimizes) {
        (void)ShowWindow(parent->window, SW_MINIMIZE);
        pump_messages(&parent->calls);
        if (!pp_test_check(parent->run, IsIconic(parent->window) != FALSE,
                           "the parent's window is minimized")) {
            return false;
        }
    }
    parent->children++;
    return (pp_child_start(parent->run, child, role, parent->children,
                           parent->harness ? "harness" : NULL) &&
            pp_child_wait_ready(parent->run, child)) != 0;
}

// Checks that the child's window is gone and the parent's is back.
static bool check_after_end(struct parent *parent, LONG handle) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the page carries the handle as a number.
    HWND window = (HWND)(LONG_PTR)handle;
    return (pp_test_check(parent->run, (window == NULL || IsWindow(window) == FALSE) != 0,
                          "the child's window is gone") &&
            pp_test_check(parent->run, comes_back(parent), "the parent's window comes back")) != 0;
}

// A child that ends itself.
static bool outlive(struct parent *parent, const char *role, const char *line) {
    struct pp_child child;
    LONG window = 0;
    bool good = start_child(parent, &child, role);
    if (good) {
        const struct report *report = child.page;
        window = report->window;
        good = pp_child_ends_with(parent->run, &child, EXIT_CODE);
    }
    pp_child_release(&child);
    good = (good && check_after_end(parent, window)) != 0;
    if (good) {
        pp_test_line(parent->run, "%s", line);
    }
    return good;
}

// A child that the parent ends once it has drawn that often.
static bool kill_child(struct parent *parent, const char *role, LONG draws, const char *line) {
    struct pp_child child;
    LONG window = 0;
    bool good = start_child(parent, &child, role);
    if (good) {
        const struct report *report = child.page;
        window = report->window;
        good = pp_test_check(parent->run, pp_wait_for_count(child.process, &report->draws, draws),
                             "the child draws");
        pp_wait_part_of(&parent->random, DRAWING_DELAY_US);
        good = (pp_child_kill(parent->run, &child, KILL_CODE) && good) != 0;
    }
    pp_child_release(&child);
    good = (good && check_after_end(parent, window)) != 0;
    if (good) {
        pp_test_line(parent->run, "%s", line);
    }
    return good;
}

// Keeps the window until the harness has read it out of the layer. The harness knows the start of
// the line and compares no such line.
static bool hold_window(struct parent *parent) {
    pp_test_line(parent->run, "info: the last frame stays until the harness read the layer");
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(HOLD_MS);
    bool read = false;
    while (!read && pp_ticks_now() < end) {
        pump_for_a_step(&parent->calls);
        read = GetFileAttributesA("C:\\paneport-tests\\read") != INVALID_FILE_ATTRIBUTES;
    }
    return pp_test_check(parent->run, read, "the harness read the layer");
}

static bool end_children(struct parent *parent) {
    if (parent->minimizes &&
        !outlive(parent, "no-window-child",
                 PROGRAM ": the window came back after a child that never had one")) {
        return false;
    }
    return (outlive(parent, "exit-child",
                    PROGRAM ": the window came back after a child that ended itself") &&
            kill_child(parent, "wait-child", 1,
                       PROGRAM ": the window came back after a child that was terminated") &&
            kill_child(parent, "draw-child", DRAWS_BEFORE_END,
                       PROGRAM ": the window came back after a child that was terminated while it "
                               "drew")) != 0;
}

static void run_parent(struct pp_test_run *run, bool minimizes, bool harness) {
    struct parent parent;
    memset(&parent, 0, sizeof parent);
    parent.run = run;
    parent.harness = harness;
    parent.minimizes = minimizes;
    parent.random = RANDOM_SEED;
    const struct look look = {PARENT_COLOR, SMALL_PARENT_LEFT, harness};
    parent.window = open_window(&parent.calls, window_procedure, &look, NULL);
    if (parent.window != NULL) {
        const bool shown = (!harness || take_focus(&parent.calls, parent.window)) != 0;
        (void)(pp_test_check(run, shown, "the parent's window gets the focus") &&
               end_children(&parent) && (!harness || hold_window(&parent)));
        (void)DestroyWindow(parent.window);
    }
    (void)pp_calls_check(run, &parent.calls);
}

// ---- main ----

struct child_role {
    const char *name;
    int (*run)(const struct pp_child_self *self);
};

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"exit-child", child_exit},
        {"wait-child", child_wait},
        {"draw-child", child_draw},
        {"no-window-child", child_no_window},
    };
    for (size_t index = 0U; index < sizeof k_child_roles / sizeof k_child_roles[0]; index++) {
        if (argc >= 2 && strcmp(argv[1], k_child_roles[index].name) == 0) {
            struct pp_child_self self;
            if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
                return PP_CHILD_EXIT_SETUP;
            }
            return k_child_roles[index].run(&self);
        }
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    const bool harness = (argc == 3 && strcmp(argv[2], "harness") == 0) != 0;
    const bool minimizes = (argc >= 2 && strcmp(argv[1], "minimized") == 0) != 0;
    const bool covered = (argc >= 2 && strcmp(argv[1], "covered") == 0) != 0;
    if (pp_test_check(&run, ((argc == 2 || harness) && (minimizes || covered)) != 0,
                      "the arguments are covered or minimized, and maybe harness")) {
        run_parent(&run, minimizes, harness);
    }
    return pp_test_finish(&run, 0);
}
