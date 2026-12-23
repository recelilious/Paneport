// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_input.exe, the program of the case kill_in_input_drain (S8.1.7, docs/design/
// pseudo-processes.md sections 10.1 and 11): it ends processes while a thread of theirs handles
// input, and checks after each end that input still reaches the parent.
//
//   proc_input.exe kill [harness]
//
// The children, one after another:
//
//   1. a child whose window procedure runs because of input, and is blocked there on a critical
//      section that another thread of the child holds, is terminated;
//   2. five children that take mouse moves out of their queue without a pause are terminated, each
//      at a pseudo-random moment.
//
// The two are different states of the thread. When the pointer moves, the thread that asks for a
// message first takes the event from the display driver, which Wine's driver does for all windows
// of the session under one lock, and then calls its window procedure to learn what is under the
// pointer (WM_NCHITTEST, WM_SETCURSOR), still inside the same call. The first child is ended in
// the second half and the other five anywhere, now and then in the first half.
//
// Every line of a passing run starts with "input: ", and the program asks for input with such a
// line and waits for it before it goes on. "harness" is for the case: the harness then sends the
// input through the host when it reads the line, the windows cover the monitor, and the process
// that asks for input takes the foreground. The lines that ask for input:
//
//   input: ready                        the key A, down and up
//   input: a child waits for input      one mouse move
//   input: child <n> takes input        mouse moves, until the next line comes
//   input: the parent waits for input   the next key: B, then C to G after the five children
//
// At the end the program waits for the file C:\paneport-tests\input-done, which the harness makes
// once it has read the last line.
//
// Without "harness", for a run by hand and for the case kill_in_input_drain_posted of multi mode,
// no window is shown and no input is made, so that the run disturbs nobody: the parent posts the
// keys to its own window and the moves to the children's, and sends the first child the message
// that a move causes. That tests this program, and not the way of the input.

#include <stdbool.h>
#include <string.h>
#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_input"

// The exit code of a child that was terminated.
#define KILL_CODE 77U

// How many children are ended while they take moves, how many moves each has taken by then, and
// the longest pause between the two, in microseconds.
#define DRAINING_CHILDREN 5U
#define MOVES_BEFORE_END 10
#define DRAINING_DELAY_US 20000U

// The pause between a child's word that it is about to block and its end, in which it does block,
// and between two looks at a flag that no message announces, in milliseconds.
#define SETTLE_MS 100U
#define STEP_MS 20U
// After this many steps without the focus a window asks for it again.
#define FOCUS_RETRY_STEPS 10U
// How long the program waits for the harness at the end, in milliseconds.
#define DONE_MS 60000U

// How often a child that takes moves asks for a message between two looks at its parent.
#define PEEKS_PER_LOOK 64U
// How many moves the parent posts between two pauses.
#define MOVES_PER_BURST 16U

// The size of the windows that are not shown.
#define HIDDEN_WIDTH 160
#define HIDDEN_HEIGHT 120

// The start of the pseudo-random sequence.
#define RANDOM_SEED 0x2545F491U

// The bits of a key message's parameter: one press, for a key that goes up also that it was down,
// and that bit alone.
#define KEY_DOWN_BITS 0x00000001U
#define KEY_UP_BITS 0xC0000001U
#define KEY_WAS_DOWN_BIT 0x40000000U

struct key {
    unsigned char code;
    unsigned char scan;
};

// The keys, one for each time that the parent waits for input.
static const struct key k_keys[] = {
    {'A', 0x1EU}, {'B', 0x30U}, {'C', 0x2EU}, {'D', 0x20U},
    {'E', 0x12U}, {'F', 0x21U}, {'G', 0x22U},
};

_Static_assert(sizeof k_keys / sizeof k_keys[0] == 2U + DRAINING_CHILDREN,
               "there is a key at the start and one after each child");

// What a child writes to its page.
struct report {
    // The child's window. A window handle has 32 significant bits in every process.
    volatile LONG window;
    // Whether the window procedure is about to block, and whether it came past the lock.
    volatile LONG blocked;
    volatile LONG passed;
    // The mouse moves that the child has taken out of its queue.
    volatile LONG moves;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- windows and messages ----

// Opens a window with this procedure, whose user data is the state. With covers it is shown over
// the whole monitor.
static HWND open_window(struct pp_calls *calls, WNDPROC procedure, void *state, bool covers) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = procedure,
        .hInstance = GetModuleHandleW(NULL),
        // A black window shows nothing that could be taken for an image of the test.
        .hbrBackground = (HBRUSH)GetStockObject(BLACK_BRUSH),
        .lpszClassName = L"PaneportProcInput",
    };
    const int width = covers ? GetSystemMetrics(SM_CXSCREEN) : HIDDEN_WIDTH;
    const int height = covers ? GetSystemMetrics(SM_CYSCREEN) : HIDDEN_HEIGHT;
    pp_calls_begin(calls);
    HWND window = NULL;
    if (RegisterClassW(&window_class) != 0) {
        window =
            CreateWindowExW(0U, window_class.lpszClassName, L"Paneport process end test", WS_POPUP,
                            0, 0, width, height, NULL, NULL, window_class.hInstance, NULL);
    }
    const HRESULT result = window != NULL ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    if (!pp_calls_note(calls, "CreateWindowExW", result)) {
        return NULL;
    }
    (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)state);
    if (covers) {
        (void)ShowWindow(window, SW_SHOW);
    }
    return window;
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

// Waits for a message, for one step at most.
static void wait_for_message(void) {
    (void)MsgWaitForMultipleObjectsEx(0U, NULL, STEP_MS, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
}

// Whether keys go to the window. The focus alone does not say so: a thread that has not handled its
// messages since another process took the foreground still has its old focus.
static bool has_focus(HWND window) {
    if (GetForegroundWindow() != window) {
        return false;
    }
    return GetFocus() == window;
}

// Takes the foreground for the window and waits until keys go to it.
static bool take_focus(struct pp_calls *calls, HWND window) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_SETUP_BOUND_MS);
    pump_messages(calls);
    for (unsigned step = 0U; !has_focus(window); step++) {
        if (pp_ticks_now() >= end) {
            return false;
        }
        if (step % FOCUS_RETRY_STEPS == 0U) {
            (void)PP_CALL(calls, "SetForegroundWindow",
                          SetForegroundWindow(window) != FALSE ? S_OK : S_FALSE);
            (void)SetActiveWindow(window);
            (void)SetFocus(window);
        }
        wait_for_message();
        pump_messages(calls);
    }
    return true;
}

// ---- the children ----

static bool is_harness(const struct pp_child_self *self) {
    return strcmp(self->option, "harness") == 0;
}

// Opens the child's window, takes the foreground for it in the harness's form, and hands it to the
// parent.
static bool open_child_window(const struct pp_child_self *self, struct pp_calls *calls,
                              WNDPROC procedure, void *state) {
    struct report *report = self->page;
    const bool harness = is_harness(self);
    HWND window = open_window(calls, procedure, state, harness);
    if (window == NULL || (harness && !PP_CALL(calls, "the wait for the focus",
                                               take_focus(calls, window) ? S_OK : E_FAIL))) {
        return false;
    }
    (void)InterlockedExchange(&report->window, (LONG)(LONG_PTR)window);
    return true;
}

// What the first child's window procedure and the thread that holds its lock share.
struct block {
    const struct pp_child_self *self;
    CRITICAL_SECTION lock;
    // Set once the other thread holds the lock.
    HANDLE held;
    // Whether the window procedure blocks. It does not before the child is ready.
    bool armed;
};

// Holds the lock until the process ends. The main thread waits for the lock then, so this thread
// ends the process when the parent does not. It uses nothing of the main thread's frames once that
// may go on.
static DWORD WINAPI hold_lock(LPVOID parameter) {
    struct block *block = parameter;
    HANDLE parent = block->self->parent;
    EnterCriticalSection(&block->lock);
    (void)SetEvent(block->held);
    (void)WaitForSingleObject(parent, PP_CHILD_LIFE_MS);
    ExitProcess(PP_CHILD_EXIT_ORPHAN);
}

// Whether the message is one that asks the window about the pointer.
static bool is_about_pointer(UINT message) {
    switch (message) {
    case WM_NCHITTEST:
    case WM_SETCURSOR:
    case WM_MOUSEACTIVATE:
        return true;
    default:
        return false;
    }
}

static LRESULT CALLBACK blocking_procedure(HWND window, UINT message, WPARAM wparam,
                                           LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps the pointer as a number.
    struct block *block = (struct block *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (is_about_pointer(message) && block != NULL && block->armed) {
        struct report *report = block->self->page;
        (void)InterlockedIncrement(&report->blocked);
        EnterCriticalSection(&block->lock);
        (void)InterlockedIncrement(&report->passed);
        LeaveCriticalSection(&block->lock);
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

// Waits for input, and blocks in its window procedure when some comes.
static int child_block(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    struct block block;
    memset(&block, 0, sizeof block);
    block.self = self;
    InitializeCriticalSection(&block.lock);
    block.held = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (block.held == NULL || CreateThread(NULL, 0U, hold_lock, &block, 0U, NULL) == NULL ||
        WaitForSingleObject(block.held, PP_CHILD_SETUP_BOUND_MS) != WAIT_OBJECT_0 ||
        !open_child_window(self, &calls, blocking_procedure, &block)) {
        return pp_child_self_fail(self, &calls);
    }
    block.armed = true;
    if (!pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (!pp_child_self_over(self)) {
        pump_messages(&calls);
        wait_for_message();
    }
    return PP_CHILD_EXIT_ORPHAN;
}

static LRESULT CALLBACK counting_procedure(HWND window, UINT message, WPARAM wparam,
                                           LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps the pointer as a number.
    struct report *report = (struct report *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (message == WM_MOUSEMOVE && report != NULL) {
        (void)InterlockedIncrement(&report->moves);
        return 0;
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

// Asks for messages without a pause, so that it is nearly always in the middle of taking input.
static int child_drain(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    if (!open_child_window(self, &calls, counting_procedure, self->page) ||
        !pp_child_self_ready(self)) {
        return pp_child_self_fail(self, &calls);
    }
    while (!pp_child_self_over(self)) {
        for (unsigned peek = 0U; peek < PEEKS_PER_LOOK; peek++) {
            MSG message;
            if (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != FALSE) {
                (void)DispatchMessageW(&message);
            }
        }
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// ---- the parent ----

struct parent {
    struct pp_test_run *run;
    bool harness;
    HWND window;
    struct pp_calls calls;
    // The keys that have come and gone, which the window procedure counts.
    unsigned keys;
    // The children started so far, which numbers them, and the state of the pseudo-random sequence.
    unsigned children;
    unsigned random;
};

// Prints a key message.
static void print_key(struct pp_test_run *run, const char *what, WPARAM wparam, LPARAM lparam) {
    const unsigned scan = ((unsigned)lparam >> 16U) & 0x1FFU;
    pp_test_line(run, "input: key %s vk=%02x scan=%03x", what, (unsigned)wparam & 0xFFU, scan);
}

static LRESULT CALLBACK parent_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps the pointer as a number.
    struct parent *parent = (struct parent *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (parent == NULL) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    switch (message) {
    case WM_KEYDOWN:
        // A key repeats when a stall of the machine keeps its way up from coming for half a second.
        if (((unsigned)lparam & KEY_WAS_DOWN_BIT) == 0U) {
            print_key(parent->run, "down", wparam, lparam);
        }
        return 0;
    case WM_KEYUP:
        print_key(parent->run, "up", wparam, lparam);
        parent->keys++;
        return 0;
    default:
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

// Asks for the next key with the line, and waits until it has come and gone.
static bool take_key(struct parent *parent, const char *line) {
    if (parent->harness && !pp_test_check(parent->run, take_focus(&parent->calls, parent->window),
                                          "the parent's window gets the focus")) {
        return false;
    }
    pp_test_line(parent->run, "%s", line);
    const unsigned wanted = parent->keys + 1U;
    if (!parent->harness) {
        const struct key *key = &k_keys[parent->keys];
        const DWORD scan = (DWORD)key->scan << 16U;
        (void)PostMessageW(parent->window, WM_KEYDOWN, key->code, (LPARAM)(KEY_DOWN_BITS | scan));
        (void)PostMessageW(parent->window, WM_KEYUP, key->code, (LPARAM)(KEY_UP_BITS | scan));
    }
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_COUNT_BOUND_MS);
    pump_messages(&parent->calls);
    while (parent->keys < wanted && pp_ticks_now() < end) {
        wait_for_message();
        pump_messages(&parent->calls);
    }
    return pp_test_check(parent->run, parent->keys == wanted, "a key reaches the parent");
}

static bool start_child(struct parent *parent, struct pp_child *child, const char *role) {
    parent->children++;
    return (pp_child_start(parent->run, child, role, parent->children,
                           parent->harness ? "harness" : NULL) &&
            pp_child_wait_ready(parent->run, child)) != 0;
}

static HWND child_window(const struct pp_child *child) {
    const struct report *report = child->page;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the page carries the handle as a number.
    return (HWND)(LONG_PTR)report->window;
}

static bool kill_blocked_child(struct parent *parent) {
    struct pp_test_run *run = parent->run;
    struct pp_child child;
    bool good = start_child(parent, &child, "block-child");
    if (good) {
        const struct report *report = child.page;
        pp_test_line(run, "input: a child waits for input");
        if (!parent->harness) {
            (void)SendNotifyMessageW(child_window(&child), WM_NCHITTEST, 0U, 0);
        }
        good = pp_test_check(run, pp_wait_for_count(child.process, &report->blocked, 1),
                             "the child's window procedure runs");
        Sleep(SETTLE_MS);
        good = (pp_child_kill(run, &child, KILL_CODE) && good &&
                pp_test_check(run, report->passed == 0,
                              "the child's window procedure stays blocked")) != 0;
    }
    pp_child_release(&child);
    if (good) {
        pp_test_line(run, "input: the child was terminated in its window procedure");
    }
    return good;
}

// Moves that the parent posts to a child's window, on a thread of its own.
struct flood {
    HWND window;
    volatile LONG stop;
};

static DWORD WINAPI post_moves(LPVOID parameter) {
    struct flood *flood = parameter;
    unsigned moves = 0U;
    while (flood->stop == 0) {
        // The window is gone with its process. Other failures mean that the queue is full.
        if (PostMessageW(flood->window, WM_MOUSEMOVE, 0U, (LPARAM)(moves % HIDDEN_WIDTH)) ==
                FALSE &&
            GetLastError() == ERROR_INVALID_WINDOW_HANDLE) {
            break;
        }
        moves++;
        if (moves % MOVES_PER_BURST == 0U) {
            (void)SwitchToThread();
        }
    }
    return 0U;
}

// Ends the child while it takes moves. The moves come from the harness, or from the parent's
// thread.
static bool kill_while_draining(struct parent *parent, const struct pp_child *child) {
    struct pp_test_run *run = parent->run;
    const struct report *report = child->page;
    const bool takes = pp_wait_for_count(child->process, &report->moves, MOVES_BEFORE_END);
    pp_wait_part_of(&parent->random, DRAINING_DELAY_US);
    return (pp_child_kill(run, child, KILL_CODE) &&
            pp_test_check(run, takes, "the child takes the moves")) != 0;
}

// Does the same with a thread that posts the moves.
static bool kill_in_own_flood(struct parent *parent, const struct pp_child *child) {
    struct flood flood = {child_window(child), 0};
    HANDLE thread = CreateThread(NULL, 0U, post_moves, &flood, 0U, NULL);
    if (!pp_test_check(parent->run, thread != NULL, "the thread that posts moves starts")) {
        return false;
    }
    const bool good = kill_while_draining(parent, child);
    (void)InterlockedExchange(&flood.stop, 1);
    // The thread uses this function's frame, so there is no way on without its end. It makes no
    // call that waits.
    (void)WaitForSingleObject(thread, INFINITE);
    (void)CloseHandle(thread);
    return good;
}

static bool kill_draining_child(struct parent *parent, unsigned number) {
    struct pp_child child;
    bool good = start_child(parent, &child, "drain-child");
    if (good) {
        pp_test_line(parent->run, "input: child %u takes input", number);
        if (parent->harness) {
            good = kill_while_draining(parent, &child);
        } else {
            good = kill_in_own_flood(parent, &child);
        }
    }
    pp_child_release(&child);
    if (good) {
        pp_test_line(parent->run, "input: child %u was terminated", number);
    }
    return good;
}

static bool kill_draining_children(struct parent *parent) {
    for (unsigned number = 1U; number <= DRAINING_CHILDREN; number++) {
        if (!kill_draining_child(parent, number) ||
            !take_key(parent, "input: the parent waits for input")) {
            return false;
        }
    }
    return true;
}

// Waits until the harness has read the last line, so that the program does not end before.
static bool wait_for_harness(struct parent *parent) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(DONE_MS);
    bool done = false;
    while (!done && pp_ticks_now() < end) {
        pump_messages(&parent->calls);
        wait_for_message();
        done = GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
    }
    return pp_test_check(parent->run, done, "the harness read the last line");
}

static void run_kill(struct pp_test_run *run, bool harness) {
    struct parent parent;
    memset(&parent, 0, sizeof parent);
    parent.run = run;
    parent.harness = harness;
    parent.random = RANDOM_SEED;
    parent.window = open_window(&parent.calls, parent_procedure, &parent, harness);
    if (parent.window != NULL) {
        (void)(take_key(&parent, "input: ready") && kill_blocked_child(&parent) &&
               take_key(&parent, "input: the parent waits for input") &&
               kill_draining_children(&parent) && (!harness || wait_for_harness(&parent)));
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
        {"block-child", child_block},
        {"drain-child", child_drain},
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
    if (pp_test_check(&run, ((argc == 2 || harness) && strcmp(argv[1], "kill") == 0) != 0,
                      "the arguments are kill, and maybe harness")) {
        run_kill(&run, harness);
    }
    return pp_test_finish(&run, 0);
}
