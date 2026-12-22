// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// input.exe, the test program of the input stack (S6.1.7, docs/design/input.md sections 2, 5 and
// 6): it opens a borderless window over the primary monitor, takes the foreground, and prints one
// line for each input that reaches it, so that the harness can inject a scripted sequence through
// the driver and compare what the program saw with what it sent. Every line starts with "input: ".
// The gamepads are read with XInput, which the program loads by name at run time, so that the
// same program can show what xinput1_4.dll, xinput1_3.dll and xinput9_1_0.dll each give; the
// rest comes from the window's messages and from raw input.
//
// The arguments:
//
//   --xinput NAME   loads NAME for the gamepads: xinput1_4.dll (the default), xinput1_3.dll or
//                   xinput9_1_0.dll
//   --no-raw        registers no raw input device, for the messages alone
//   --pads-only     opens no window and only polls the gamepads; "ready" comes at once
//   --stall         stops reading messages when F9 goes down, until a line about a gamepad was
//                   printed, so that the harness can fill the host's input queue meanwhile. The
//                   gamepads are no messages, so they still reach the program. The lines "stops
//                   reading" and "reads again" stand around the pause
//   --seconds N     ends after N seconds, from 1 to 3600; the default is 60
//
// The program also ends when the file C:\paneport-tests\input-done exists, which the harness makes
// once it has read what it waited for, and when the window gets WM_CLOSE. It then prints the
// result line and exits with 0, or with 1 when a check failed. An unknown argument exits with 2.
//
// Two threads print: the main thread for the window and a worker for the gamepads, which are
// polled in a loop because XInput has no messages. A lock makes each line one whole write.

#include <stdarg.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <windows.h>

#include "test_output.h"

// The slots of XInput.
#define PAD_SLOTS 4U
// How often the worker polls, in milliseconds. A wait of this length, not Sleep, so that the stop
// event ends the worker at once.
#define POLL_MILLISECONDS 2U
// How often the main thread looks at the file, the clock and the focus, in milliseconds.
#define STEP_MILLISECONDS 20U
// After this many steps without the focus the program asks for it again.
#define FOCUS_RETRY_STEPS 12U
// How long the main thread waits for the worker at the end, in milliseconds.
#define JOIN_MILLISECONDS 5000U
// The longest that --stall keeps the main thread from its messages, in milliseconds, so that the
// program still ends by itself when the gamepad that it waits for never comes.
#define STALL_MILLISECONDS 20000U

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U

// The longest text of one line after "input: ".
#define SAY_MAX 256U

// The raw input usages that the program registers, from the HID usage tables (page 1, generic
// desktop). They are written out here because the header that names them is not part of every
// toolchain's windows.h.
#define USAGE_PAGE_GENERIC 0x01U
#define USAGE_MOUSE 0x02U
#define USAGE_KEYBOARD 0x06U

#define EXTENDED_BIT 0x100U

// XInput's types, declared here with the layout of the SDK's xinput.h, because that header is not
// part of every toolchain. Only XInputGetState is used, and it is exported by name by all three
// DLLs.
struct xinput_gamepad {
    WORD buttons;
    BYTE left_trigger;
    BYTE right_trigger;
    SHORT left_x;
    SHORT left_y;
    SHORT right_x;
    SHORT right_y;
};

_Static_assert(sizeof(struct xinput_gamepad) == 12U, "XINPUT_GAMEPAD has 12 bytes");

struct xinput_state {
    DWORD packet;
    struct xinput_gamepad gamepad;
};

typedef DWORD(WINAPI *xinput_get_state_function)(DWORD slot, struct xinput_state *state);

struct options {
    const char *xinput;
    unsigned seconds;
    bool no_raw;
    bool pads_only;
    bool stall;
};

// What the program shares between its threads and its window procedure. The window procedure
// finds it through the window's user data, as window.c does; no global holds it.
struct program {
    struct pp_test_run *run;
    const struct options *options;
    // Makes each line one whole write, and guards run, which two threads touch.
    CRITICAL_SECTION lock;
    // Set at the end, so that the worker stops.
    HANDLE stop;
    // Set by the worker after each line about a gamepad, which ends the pause of --stall. It
    // resets itself when a wait ends with it.
    HANDLE pad_printed;
    xinput_get_state_function get_state;
    // The rest belongs to the main thread, which runs the window procedure.
    bool finished;
    bool ready;
    // The cursor when "ready" went out, in client coordinates, and whether no move was seen since.
    bool baseline_valid;
    POINT baseline;
    bool first_move_pending;
};

// What the worker remembers of one slot.
struct pad_slot {
    bool connected;
    struct xinput_gamepad last;
};

// Prints "input: " and the text as one line, whole, whichever thread calls.
static void say(struct program *program, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

static void say(struct program *program, const char *format, ...) {
    char text[SAY_MAX];
    va_list arguments;
    va_start(arguments, format);
    const int length = vsnprintf(text, sizeof text, format, arguments);
    va_end(arguments);
    EnterCriticalSection(&program->lock);
    if (length < 0) {
        program->run->output_failed = true;
    } else {
        pp_test_line(program->run, "input: %s", text);
    }
    LeaveCriticalSection(&program->lock);
}

// ---- Arguments ------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "input: %s: %s\n", problem, argument);
    return false;
}

static bool is_xinput_name(const char *name) {
    if (strcmp(name, "xinput1_4.dll") == 0 || strcmp(name, "xinput1_3.dll") == 0 ||
        strcmp(name, "xinput9_1_0.dll") == 0) {
        return true;
    }
    return false;
}

// The number of seconds that text spells, or 0 when it is none from 1 to MAX_SECONDS.
static unsigned seconds_of(const char *text) {
    char *end = NULL;
    const unsigned long value = strtoul(text, &end, 10);
    if (end == text || *end != '\0' || value < 1UL || value > MAX_SECONDS) {
        return 0U;
    }
    return (unsigned)value;
}

// Reads the value of the option at argv[*index], and moves the index past it.
static bool read_value_option(int argc, char *const *argv, int *index, struct options *options) {
    const char *name = argv[*index];
    if (*index + 1 >= argc) {
        return bad_argument("missing value after", name);
    }
    const char *value = argv[*index + 1];
    if (strcmp(name, "--xinput") == 0) {
        if (!is_xinput_name(value)) {
            return bad_argument("not xinput1_4.dll, xinput1_3.dll or xinput9_1_0.dll", value);
        }
        options->xinput = value;
    } else {
        options->seconds = seconds_of(value);
        if (options->seconds == 0U) {
            return bad_argument("not a number from 1 to 3600", value);
        }
    }
    (*index)++;
    return true;
}

// Fills the options from the arguments. An unknown or malformed argument prints one line on the
// standard error and gives false; main then exits with 2.
static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--xinput") == 0 || strcmp(argument, "--seconds") == 0) {
            if (!read_value_option(argc, argv, &index, options)) {
                return false;
            }
        } else if (strcmp(argument, "--no-raw") == 0) {
            options->no_raw = true;
        } else if (strcmp(argument, "--pads-only") == 0) {
            options->pads_only = true;
        } else if (strcmp(argument, "--stall") == 0) {
            options->stall = true;
        } else {
            return bad_argument("unknown argument", argument);
        }
    }
    return true;
}

// ---- Gamepads -------------------------------------------------------------------------------

static bool same_state(const struct xinput_gamepad *left, const struct xinput_gamepad *right) {
    if (left->buttons != right->buttons || left->left_trigger != right->left_trigger ||
        left->right_trigger != right->right_trigger) {
        return false;
    }
    if (left->left_x != right->left_x || left->left_y != right->left_y ||
        left->right_x != right->right_x || left->right_y != right->right_y) {
        return false;
    }
    return true;
}

// Reads one slot and prints what changed since the last time. A slot that is not connected is
// read too, which is how a connection is noticed. A new connection starts from the neutral state,
// so that its first state prints only when it is not neutral. Returns whether it printed a line.
static bool poll_slot(struct program *program, unsigned index, struct pad_slot *slot) {
    bool printed = false;
    struct xinput_state state = {0};
    if (program->get_state(index, &state) != ERROR_SUCCESS) {
        if (slot->connected) {
            slot->connected = false;
            say(program, "pad %u gone", index);
            printed = true;
        }
        return printed;
    }
    if (!slot->connected) {
        slot->connected = true;
        slot->last = (struct xinput_gamepad){0};
        say(program, "pad %u connected", index);
        printed = true;
    }
    const struct xinput_gamepad *pad = &state.gamepad;
    if (same_state(&slot->last, pad)) {
        return printed;
    }
    slot->last = *pad;
    say(program, "pad %u buttons=%04x lt=%u rt=%u lx=%d ly=%d rx=%d ry=%d", index,
        (unsigned)pad->buttons, (unsigned)pad->left_trigger, (unsigned)pad->right_trigger,
        (int)pad->left_x, (int)pad->left_y, (int)pad->right_x, (int)pad->right_y);
    return true;
}

static DWORD WINAPI poll_pads(LPVOID parameter) {
    struct program *program = parameter;
    struct pad_slot slots[PAD_SLOTS] = {{.connected = false}};
    do {
        for (unsigned index = 0U; index < PAD_SLOTS; index++) {
            if (poll_slot(program, index, &slots[index])) {
                (void)SetEvent(program->pad_printed);
            }
        }
    } while (WaitForSingleObject(program->stop, POLL_MILLISECONDS) == WAIT_TIMEOUT);
    return 0U;
}

// Loads the library that the options name. A library that is missing, or lacks the function, is a
// failed check, and the program then runs without gamepads.
static void load_xinput(struct pp_test_run *run, struct program *program) {
    const char *name = program->options->xinput;
    HMODULE library = LoadLibraryA(name);
    if (!pp_test_check(run, library != NULL, "the XInput library loads")) {
        return;
    }
    program->get_state =
        (xinput_get_state_function)(void (*)(void))GetProcAddress(library, "XInputGetState");
    (void)pp_test_check(run, program->get_state != NULL, "the library exports XInputGetState");
}

// ---- Window messages ------------------------------------------------------------------------

// The low and the high word of a message parameter, as signed numbers, which is how the
// coordinates and the wheel's delta are packed.
static int signed_low_word(unsigned long long value) {
    return (int)(int16_t)(uint16_t)(value & 0xffffU);
}

static int signed_high_word(unsigned long long value) {
    return (int)(int16_t)(uint16_t)((value >> 16U) & 0xffffU);
}

static unsigned high_word(unsigned long long value) { return (unsigned)((value >> 16U) & 0xffffU); }

// The scan code of a key message, with the extended bit as 0x100.
static unsigned scan_of(unsigned long long lparam) {
    unsigned scan = (unsigned)((lparam >> 16U) & 0xffU);
    if (((lparam >> 24U) & 1U) != 0U) {
        scan |= EXTENDED_BIT;
    }
    return scan;
}

// A key goes up, down, or down again because it is held: the previous-state bit of a down message
// tells the last two apart.
static void report_key(struct program *program, UINT message, WPARAM wparam, LPARAM lparam) {
    const unsigned long long bits = (unsigned long long)lparam;
    const char *what = "up";
    if (message == WM_KEYDOWN || message == WM_SYSKEYDOWN) {
        what = ((bits >> 30U) & 1U) != 0U ? "repeat" : "down";
    }
    say(program, "key %s vk=%02x scan=%03x", what, (unsigned)((unsigned long long)wparam & 0xffU),
        scan_of(bits));
}

// Keeps the main thread from its messages until the worker has printed a line about a gamepad. No
// other thread of the program has a window, so nothing takes the host's input meanwhile.
static void stop_reading(struct program *program) {
    // An event that an earlier line left set is not what this pause waits for.
    (void)ResetEvent(program->pad_printed);
    say(program, "stops reading");
    if (WaitForSingleObject(program->pad_printed, STALL_MILLISECONDS) == WAIT_OBJECT_0) {
        say(program, "reads again");
    } else {
        say(program, "reads again, since no gamepad changed");
    }
}

static void report_button(struct program *program, const char *name, bool down, LPARAM lparam) {
    const unsigned long long bits = (unsigned long long)lparam;
    const char *what = "up";
    if (down) {
        what = "down";
    }
    say(program, "button %s %s x=%d y=%d", name, what, signed_low_word(bits),
        signed_high_word(bits));
}

// The first move that Windows sends for a new window repeats the cursor's place and says nothing
// new, so it prints only when the place differs from where the cursor was at "ready". Moves
// before "ready" are not input of the harness.
static void report_move(struct program *program, LPARAM lparam) {
    if (!program->ready) {
        return;
    }
    const unsigned long long bits = (unsigned long long)lparam;
    const int x = signed_low_word(bits);
    const int y = signed_high_word(bits);
    if (program->first_move_pending) {
        program->first_move_pending = false;
        if (program->baseline_valid && program->baseline.x == x && program->baseline.y == y) {
            return;
        }
    }
    say(program, "move x=%d y=%d", x, y);
}

// Prints what a WM_INPUT message carries. The buffer holds a mouse or keyboard report, the only
// devices that the program registers.
static void report_raw(struct program *program, LPARAM lparam) {
    RAWINPUT raw;
    UINT size = sizeof raw;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the handle as a number.
    HRAWINPUT handle = (HRAWINPUT)lparam;
    if (GetRawInputData(handle, RID_INPUT, &raw, &size, sizeof(RAWINPUTHEADER)) == (UINT)-1) {
        return;
    }
    if (raw.header.dwType == RIM_TYPEMOUSE) {
        const RAWMOUSE *mouse = &raw.data.mouse;
        if ((mouse->usFlags & MOUSE_MOVE_ABSOLUTE) != 0U) {
            say(program, "raw position x=%d y=%d", (int)mouse->lLastX, (int)mouse->lLastY);
        } else if (mouse->lLastX != 0 || mouse->lLastY != 0) {
            say(program, "raw move dx=%d dy=%d", (int)mouse->lLastX, (int)mouse->lLastY);
        }
        if (mouse->usButtonFlags != 0U) {
            say(program, "raw buttons=%04x data=%d", (unsigned)mouse->usButtonFlags,
                (int)(int16_t)mouse->usButtonData);
        }
    } else if (raw.header.dwType == RIM_TYPEKEYBOARD) {
        const RAWKEYBOARD *key = &raw.data.keyboard;
        unsigned scan = key->MakeCode;
        if ((key->Flags & RI_KEY_E0) != 0U) {
            scan |= EXTENDED_BIT;
        }
        say(program, "raw key vk=%02x scan=%03x %s", (unsigned)key->VKey & 0xffU, scan,
            (key->Flags & RI_KEY_BREAK) != 0U ? "up" : "down");
    }
}

// Handles the mouse buttons. The caller has checked that the message is one of them.
static void handle_button(struct program *program, UINT message, WPARAM wparam, LPARAM lparam) {
    switch (message) {
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
        report_button(program, "left", message == WM_LBUTTONDOWN, lparam);
        break;
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
        report_button(program, "right", message == WM_RBUTTONDOWN, lparam);
        break;
    case WM_MBUTTONDOWN:
    case WM_MBUTTONUP:
        report_button(program, "middle", message == WM_MBUTTONDOWN, lparam);
        break;
    default:
        report_button(program, high_word((unsigned long long)wparam) == 1U ? "x1" : "x2",
                      message == WM_XBUTTONDOWN, lparam);
        break;
    }
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_CREATE) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct program *program = (struct program *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (program == NULL) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    switch (message) {
    case WM_CLOSE:
        program->finished = true;
        return 0;
    case WM_KEYDOWN:
    case WM_KEYUP:
        report_key(program, message, wparam, lparam);
        if (program->options->stall && message == WM_KEYDOWN && wparam == VK_F9) {
            stop_reading(program);
        }
        return 0;
    case WM_SYSKEYDOWN:
    case WM_SYSKEYUP:
        // The default handling stays, so that Alt+F4 still closes the window.
        report_key(program, message, wparam, lparam);
        return DefWindowProcW(window, message, wparam, lparam);
    case WM_CHAR:
    case WM_SYSCHAR:
        say(program, "char %04x", (unsigned)((unsigned long long)wparam & 0xffffU));
        return 0;
    case WM_MOUSEMOVE:
        report_move(program, lparam);
        return 0;
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
    case WM_MBUTTONDOWN:
    case WM_MBUTTONUP:
        handle_button(program, message, wparam, lparam);
        return 0;
    case WM_XBUTTONDOWN:
    case WM_XBUTTONUP:
        handle_button(program, message, wparam, lparam);
        // The documentation asks for TRUE here, not 0.
        return TRUE;
    case WM_MOUSEWHEEL:
        say(program, "wheel %d", signed_high_word((unsigned long long)wparam));
        return 0;
    case WM_MOUSEHWHEEL:
        say(program, "hwheel %d", signed_high_word((unsigned long long)wparam));
        return 0;
    case WM_INPUT:
        report_raw(program, lparam);
        // Raw input is cleaned up by the default handling.
        return DefWindowProcW(window, message, wparam, lparam);
    default:
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

// Handles the messages that wait.
static void pump(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0, 0, PM_REMOVE)) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// ---- The window and the run -----------------------------------------------------------------

static void take_foreground(HWND window) {
    (void)SetForegroundWindow(window);
    (void)SetActiveWindow(window);
    (void)SetFocus(window);
}

// Opens the window over the primary monitor and registers raw input for it. False after a failed
// check, which has printed its line.
static bool open_window(struct pp_test_run *run, struct program *program, HWND *window) {
    const WNDCLASSW class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        // A black window shows nothing that could be taken for an image of the test.
        .hbrBackground = (HBRUSH)GetStockObject(BLACK_BRUSH),
        .lpszClassName = L"PaneportInput",
    };
    if (!pp_test_check(run, RegisterClassW(&class) != 0, "RegisterClassW works")) {
        return false;
    }
    *window = CreateWindowExW(0U, class.lpszClassName, L"Paneport input test",
                              WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                              GetSystemMetrics(SM_CYSCREEN), NULL, NULL, class.hInstance, program);
    if (!pp_test_check(run, *window != NULL, "CreateWindowExW works")) {
        return false;
    }
    if (!program->options->no_raw) {
        const RAWINPUTDEVICE devices[] = {
            {USAGE_PAGE_GENERIC, USAGE_MOUSE, 0U, *window},
            {USAGE_PAGE_GENERIC, USAGE_KEYBOARD, 0U, *window},
        };
        if (!pp_test_check(run, RegisterRawInputDevices(devices, 2U, sizeof devices[0]) != FALSE,
                           "RegisterRawInputDevices works")) {
            return false;
        }
    }
    take_foreground(*window);
    return true;
}

// Prints "ready" and starts the worker. Gamepad lines then follow "ready" always, so that a
// harness that waits for it sees the lines of its own script and nothing from the start-up. The
// cursor's place is taken first, as the base of the move that Windows sends for a new window.
static HANDLE announce_ready(struct program *program, HWND window) {
    POINT cursor = {0, 0};
    program->baseline_valid = false;
    if (window != NULL && GetCursorPos(&cursor) != FALSE &&
        ScreenToClient(window, &cursor) != FALSE) {
        program->baseline_valid = true;
    }
    program->baseline = cursor;
    program->first_move_pending = true;
    program->ready = true;
    say(program, "ready");
    if (program->get_state == NULL) {
        return NULL;
    }
    return CreateThread(NULL, 0U, poll_pads, program, 0U, NULL);
}

static bool is_done(void) {
    return GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

// Handles messages until the file exists, the time is over or the window is closed. Waits in
// steps, because the file is a flag that no message announces.
static HANDLE run_until_done(struct program *program, HWND window) {
    const ULONGLONG end = GetTickCount64() + ((ULONGLONG)program->options->seconds * 1000U);
    HANDLE worker = NULL;
    unsigned steps = 0U;
    while (!program->finished && !is_done() && GetTickCount64() < end) {
        if (window != NULL) {
            pump();
        }
        if (!program->ready && (window == NULL || GetFocus() == window)) {
            worker = announce_ready(program, window);
        } else if (!program->ready && window != NULL && steps % FOCUS_RETRY_STEPS == 0U) {
            take_foreground(window);
        }
        steps++;
        if (window != NULL) {
            (void)MsgWaitForMultipleObjectsEx(0U, NULL, STEP_MILLISECONDS, QS_ALLINPUT,
                                              MWMO_INPUTAVAILABLE);
        } else {
            Sleep(STEP_MILLISECONDS);
        }
    }
    return worker;
}

int main(int argc, char **argv) {
    struct options options = {"xinput1_4.dll", DEFAULT_SECONDS, false, false, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"input", 0U, false};
    struct program program = {.run = &run, .options = &options};
    InitializeCriticalSection(&program.lock);
    program.stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    program.pad_printed = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (!pp_test_check(&run, program.stop != NULL, "CreateEventW works") ||
        !pp_test_check(&run, program.pad_printed != NULL, "CreateEventW works a second time")) {
        return pp_test_finish(&run, 0);
    }
    load_xinput(&run, &program);

    HWND window = NULL;
    if (options.pads_only || open_window(&run, &program, &window)) {
        HANDLE worker = run_until_done(&program, window);
        (void)SetEvent(program.stop);
        if (worker != NULL) {
            (void)pp_test_check(&run,
                                WaitForSingleObject(worker, JOIN_MILLISECONDS) == WAIT_OBJECT_0,
                                "the gamepad thread ends");
            (void)CloseHandle(worker);
        }
        // Without the focus no key arrives. Whether the lines are the right ones is for the harness
        // to say, which compares them.
        (void)pp_test_check(&run, program.ready, "the window gets the focus");
    }
    if (window != NULL) {
        (void)DestroyWindow(window);
    }
    (void)CloseHandle(program.pad_printed);
    (void)CloseHandle(program.stop);
    DeleteCriticalSection(&program.lock);
    return pp_test_finish(&run, 0);
}
