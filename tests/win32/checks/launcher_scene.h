// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What proc_launcher.exe and proc_launcher_game.exe share (S8.4.5): the protocol that the two
// speak over a named pipe and a TCP port of the loopback address, their windows, the start of a
// program that the session refuses, and the wait for the harness. Everything is in this header, so
// that no other program of tests/win32 links Winsock for it. A program that includes it links
// ws2_32.
//
// The launcher makes a pipe server and a listener, and then starts the game. The game asks on the
// pipe for a ticket, and gets it with the port. It connects to the port and hands the ticket in:
// first a wrong one, which must be refused, then the right one. Then it asks over the pipe while it
// draws, and the launcher answers. Only one of the two prints at any time, in an order that the
// protocol fixes.

#ifndef PP_LAUNCHER_SCENE_H
#define PP_LAUNCHER_SCENE_H

#include <winsock2.h>

#include <windows.h>

#include <stdbool.h>
#include <stdint.h>
#include <string.h>
#include <wchar.h>

#include "child_process.h"
#include "test_output.h"

// The exit codes of the game: it did all it should, or all but the refusal of its crash reporter,
// which a system without Paneport's policy starts. Neither is 0, 1 or 3.
#define PP_SCENE_GAME_EXIT 57U
#define PP_SCENE_GAME_EXIT_NOT_REFUSED 58U

// The exit code of a copy that a session refuses to start and that runs all the same, and how long
// the helper stays: twice the deadline of the cases (timeout_seconds), so that a session that waits
// for it fails.
#define PP_SCENE_COPY_EXIT 41
#define PP_SCENE_STAY_MS 600000U

// How long the launcher waits for the game to end or to draw, in milliseconds. It is below the
// deadline of the cases, so that the launcher can still say what did not happen.
#define PP_SCENE_GAME_MS 200000U

// The bounds of one step, of the wait for the harness, and the pause between two looks, in
// milliseconds.
#define PP_SCENE_STEP_BOUND_MS 60000U
#define PP_SCENE_HOLD_MS 60000U
#define PP_SCENE_STEP_MS 20U
#define PP_SCENE_FOCUS_RETRY_STEPS 10U

#define PP_SCENE_PATH_MAX 512U
#define PP_SCENE_COMMAND_MAX 1024U
#define PP_SCENE_NAME_MAX 128U

// What the port answers.
#define PP_SCENE_GO 1U
#define PP_SCENE_NO 0U

// The kinds of a message on the pipe: a request of the game and the launcher's answer.
enum pp_scene_kind {
    // The answer: value is the ticket, counter the port, window the launcher's window.
    PP_SCENE_TICKET = 1,
    // The request: value is a number. The answer: value is pp_scene_answer of it, counter how often
    // the launcher's timer has fired, flags PP_SCENE_LOST when its window lost the activation.
    PP_SCENE_PING = 2,
    // The launcher ends first: the game draws. The answer: value is the exit code that the launcher
    // will end with. The launcher then closes the pipe and its port.
    PP_SCENE_DRAWS = 3,
};

#define PP_SCENE_LOST 1U

// A message of either direction. It crosses between an i686 and an x86-64 program.
struct pp_scene_message {
    uint32_t kind;
    uint32_t value;
    uint32_t counter;
    uint32_t flags;
    uint32_t window;
};

_Static_assert(sizeof(struct pp_scene_message) == 20U, "the message is the same for every build");

static inline uint32_t pp_scene_answer(uint32_t number) {
    return (number * 2654435761U) ^ 0x5A5A5A5AU;
}

// ---- names ----

static inline bool pp_scene_name(wchar_t *name, const wchar_t *format, DWORD launcher) {
    const int length = _snwprintf(name, PP_SCENE_NAME_MAX, format, (unsigned long)launcher);
    return (length > 0 && (size_t)length < PP_SCENE_NAME_MAX) != 0;
}

#define PP_SCENE_PIPE_FORMAT L"\\\\.\\pipe\\paneport-proc_launcher-%lu"
#define PP_SCENE_TRAY_FORMAT L"Local\\paneport-proc_launcher-%lu-tray"

// ---- the pipe ----

// Waits for an overlapped operation on the file, within the step's bound and until the stop event,
// which may be NULL. started is what the call that began it returned.
static inline bool pp_scene_finish(HANDLE file, OVERLAPPED *operation, BOOL started, HANDLE stop,
                                   DWORD *done) {
    if (started == FALSE && GetLastError() != ERROR_IO_PENDING) {
        return false;
    }
    const HANDLE handles[2] = {operation->hEvent, stop};
    const DWORD waited =
        WaitForMultipleObjects(stop != NULL ? 2U : 1U, handles, FALSE, PP_SCENE_STEP_BOUND_MS);
    if (waited != WAIT_OBJECT_0) {
        (void)CancelIo(file);
        (void)GetOverlappedResult(file, operation, done, TRUE);
        return false;
    }
    return GetOverlappedResult(file, operation, done, FALSE) != FALSE;
}

// Writes or reads one whole message on a pipe that was opened for overlapped operations.
static inline bool pp_scene_transfer(HANDLE pipe, struct pp_scene_message *message, bool writes,
                                     HANDLE stop) {
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (event == NULL) {
        return false;
    }
    unsigned char *bytes = (unsigned char *)message;
    DWORD total = 0U;
    while (total < sizeof *message) {
        OVERLAPPED operation = {.hEvent = event};
        const DWORD left = (DWORD)sizeof *message - total;
        const BOOL started = writes ? WriteFile(pipe, bytes + total, left, NULL, &operation)
                                    : ReadFile(pipe, bytes + total, left, NULL, &operation);
        DWORD done = 0U;
        if (!pp_scene_finish(pipe, &operation, started, stop, &done) || done == 0U) {
            break;
        }
        total += done;
    }
    (void)CloseHandle(event);
    return total == sizeof *message;
}

// ---- the port ----

// Sends or receives the 4 bytes of a ticket or of a verdict.
static inline bool pp_scene_socket_transfer(SOCKET socket_, uint32_t *value, bool sends) {
    char *bytes = (char *)value;
    int total = 0;
    while (total < (int)sizeof *value) {
        const int left = (int)sizeof *value - total;
        const int done =
            sends ? send(socket_, bytes + total, left, 0) : recv(socket_, bytes + total, left, 0);
        if (done <= 0) {
            return false;
        }
        total += done;
    }
    return true;
}

// Bounds the receives of a socket by the step's bound.
static inline bool pp_scene_socket_bound(SOCKET socket_) {
    const DWORD bound = PP_SCENE_STEP_BOUND_MS;
    return setsockopt(socket_, SOL_SOCKET, SO_RCVTIMEO, (const char *)&bound, (int)sizeof bound) ==
           0;
}

static inline struct sockaddr_in pp_scene_address(uint16_t port) {
    struct sockaddr_in address;
    memset(&address, 0, sizeof address);
    address.sin_family = AF_INET;
    address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    address.sin_port = htons(port);
    return address;
}

// ---- windows ----

// What a window's procedure counts, which the launcher's pipe thread reads.
struct pp_scene_counts {
    volatile LONG paints;
    volatile LONG timers;
    // Set when the window's program lost the activation.
    volatile LONG lost;
};

static LRESULT CALLBACK pp_scene_procedure(HWND window, UINT message, WPARAM wparam,
                                           LPARAM lparam) {
    const LONG_PTR data = GetWindowLongPtrW(window, GWLP_USERDATA);
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps the pointer as a number.
    struct pp_scene_counts *counts = (struct pp_scene_counts *)data;
    if (counts != NULL) {
        if (message == WM_PAINT) {
            // The background of the class is all that there is to draw.
            PAINTSTRUCT paint;
            (void)BeginPaint(window, &paint);
            (void)EndPaint(window, &paint);
            (void)InterlockedIncrement(&counts->paints);
            return 0;
        }
        if (message == WM_TIMER) {
            (void)InterlockedIncrement(&counts->timers);
        } else if (message == WM_ACTIVATEAPP && wparam == FALSE) {
            (void)InterlockedExchange(&counts->lost, 1);
        }
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

struct pp_scene_look {
    COLORREF color;
    // For a run by hand: where the small window is.
    int left;
    bool covers;
};

// Shows a window of the look's color: over the whole monitor, or a small one that does not take
// the focus. A program makes one window. Returns NULL when it cannot.
static inline HWND pp_scene_open_window(const struct pp_scene_look *look,
                                        struct pp_scene_counts *counts) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = pp_scene_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .hbrBackground = CreateSolidBrush(look->color),
        .lpszClassName = L"PaneportProcLauncher",
    };
    if (RegisterClassW(&window_class) == 0) {
        return NULL;
    }
    const DWORD extended = look->covers ? 0U : WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
    HWND window = CreateWindowExW(extended, window_class.lpszClassName, L"Paneport launcher test",
                                  WS_POPUP, look->covers ? 0 : look->left, look->covers ? 0 : 24,
                                  look->covers ? GetSystemMetrics(SM_CXSCREEN) : 160,
                                  look->covers ? GetSystemMetrics(SM_CYSCREEN) : 120, NULL, NULL,
                                  window_class.hInstance, NULL);
    if (window != NULL) {
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)counts);
        (void)ShowWindow(window, look->covers ? SW_SHOW : SW_SHOWNOACTIVATE);
        (void)UpdateWindow(window);
    }
    return window;
}

static inline void pp_scene_pump(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)DispatchMessageW(&message);
    }
}

// Waits for a message, for one step at most, and handles those that came.
static inline void pp_scene_pump_for_a_step(void) {
    (void)MsgWaitForMultipleObjectsEx(0U, NULL, PP_SCENE_STEP_MS, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
    pp_scene_pump();
}

// Whether keys go to the window and it is on the screen.
static inline bool pp_scene_is_in_front(HWND window) {
    return (GetForegroundWindow() == window && GetFocus() == window && IsIconic(window) == FALSE) !=
           0;
}

// Takes the foreground for the window and waits until keys go to it.
static inline bool pp_scene_take_focus(HWND window) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_SCENE_STEP_BOUND_MS);
    pp_scene_pump();
    for (unsigned step = 0U; !pp_scene_is_in_front(window); step++) {
        if (pp_ticks_now() >= end) {
            return false;
        }
        if (step % PP_SCENE_FOCUS_RETRY_STEPS == 0U) {
            (void)SetForegroundWindow(window);
            (void)SetActiveWindow(window);
            (void)SetFocus(window);
        }
        pp_scene_pump_for_a_step();
    }
    return true;
}

// Keeps what the window shows until the harness has read it out of the layer. The harness knows the
// start of the line and compares no such line.
static inline bool pp_scene_hold(struct pp_test_run *run) {
    pp_test_line(run, "info: the last frame stays until the harness read the layer");
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_SCENE_HOLD_MS);
    bool read = false;
    while (!read && pp_ticks_now() < end) {
        pp_scene_pump_for_a_step();
        read = GetFileAttributesA("C:\\paneport-tests\\read") != INVALID_FILE_ATTRIBUTES;
    }
    return pp_test_check(run, read, "the harness read the layer");
}

// ---- the programs ----

// The path of this program, and of a file in its folder.
static inline bool pp_scene_self(wchar_t *self) {
    const DWORD length = GetModuleFileNameW(NULL, self, PP_SCENE_PATH_MAX);
    return (length > 0U && length < PP_SCENE_PATH_MAX) != 0;
}

static inline bool pp_scene_beside(wchar_t *path, const wchar_t *self, const wchar_t *name) {
    const wchar_t *end = wcsrchr(self, L'\\');
    if (end == NULL) {
        return false;
    }
    const int length =
        _snwprintf(path, PP_SCENE_PATH_MAX, L"%.*ls%ls", (int)(end - self) + 1, self, name);
    return (length > 0 && (size_t)length < PP_SCENE_PATH_MAX) != 0;
}

// Copies this program under the name, beside it, and starts the copy with the command line
// "<copy>" <arguments>. Returns ERROR_SUCCESS with the process, which the caller closes, or the
// error of the start; a copy that cannot be made is a failed check and ERROR_GEN_FAILURE.
static inline DWORD pp_scene_start_copy(struct pp_test_run *run, const wchar_t *name,
                                        const wchar_t *arguments, HANDLE *process) {
    wchar_t self[PP_SCENE_PATH_MAX];
    wchar_t copy[PP_SCENE_PATH_MAX];
    wchar_t command[PP_SCENE_COMMAND_MAX];
    *process = NULL;
    if (!pp_test_check(run,
                       (pp_scene_self(self) && pp_scene_beside(copy, self, name) &&
                        CopyFileW(self, copy, FALSE) != FALSE) != 0,
                       "the program is copied")) {
        return ERROR_GEN_FAILURE;
    }
    const int length = _snwprintf(command, PP_SCENE_COMMAND_MAX, L"\"%ls\" %ls", copy, arguments);
    if (!pp_test_check(run, (length > 0 && (size_t)length < PP_SCENE_COMMAND_MAX) != 0,
                       "the command line fits")) {
        return ERROR_GEN_FAILURE;
    }
    STARTUPINFOW startup = {.cb = sizeof startup};
    PROCESS_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (CreateProcessW(copy, command, NULL, NULL, FALSE, 0U, NULL, NULL, &startup, &information) ==
        FALSE) {
        const DWORD error = GetLastError();
        return error != ERROR_SUCCESS ? error : ERROR_GEN_FAILURE;
    }
    (void)CloseHandle(information.hThread);
    *process = information.hProcess;
    return ERROR_SUCCESS;
}

// Tries to start a copy of the name, which the session must refuse, and prints what became of it.
static inline bool pp_scene_refused(struct pp_test_run *run, const wchar_t *name,
                                    const char *what) {
    HANDLE process = NULL;
    const DWORD error = pp_scene_start_copy(run, name, L"exit", &process);
    if (process != NULL) {
        // It runs, as on a system without the policy.
        (void)WaitForSingleObject(process, PP_SCENE_STEP_BOUND_MS);
        (void)CloseHandle(process);
    }
    if (!pp_test_check(run, error == ERROR_ACCESS_DENIED, "the program is refused")) {
        pp_test_line(run, "%s: %s: error %lu", run->program, what, (unsigned long)error);
        return false;
    }
    pp_test_line(run, "%s: %s is refused", run->program, what);
    return true;
}

#endif
