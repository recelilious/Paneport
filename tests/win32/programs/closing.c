// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// closing.exe: a game that is asked to close. "Quit game" in the app presses Alt+F4 before it ends
// a game, so that the game can write what it keeps. This program shows that the request arrives
// and that what a game writes then stays.
//
// It opens a borderless window over the primary monitor, takes the foreground and prints
// "input: ready" once it has the focus. It leaves the keys to DefWindowProcW, which turns Alt+F4
// into WM_SYSCOMMAND with SC_CLOSE and that into WM_CLOSE. At WM_CLOSE it prints
// "input: asked to close"; writes closing.save beside itself, by a temporary file that replaces
// it, and reads it back; writes a value below HKEY_CURRENT_USER and reads it back; prints a line
// after each; and only then destroys the window and exits with 0. A step that fails prints its
// reason and the Windows error code in the place of its line, and the program exits with 1. It
// removes neither the file nor the key, as a game does not.
//
// The arguments:
//
//   --seconds N      gives up without a close after N seconds, from 1 to 3600, and exits with 1;
//                    the default is 120
//   --close-itself   posts to its own window what the system posts for Alt+F4, for a run without
//                    anybody who presses the keys
//   --clean-up       removes the file and the key, and opens no window
//
// An unknown or malformed argument exits with 2.

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_CLOSING_EXIT_ARGUMENTS 2
#define PP_CLOSING_DEFAULT_SECONDS 120U
#define PP_CLOSING_MAX_SECONDS 3600U
#define PP_CLOSING_PATH_MAX 1024U
#define PP_CLOSING_SAVE_MAX 64U
#define PP_CLOSING_STEP_MILLISECONDS 20U
// After this many steps without the focus the program asks for it again.
#define PP_CLOSING_FOCUS_RETRY_STEPS 12U

#define PP_CLOSING_KEY L"Software\\Paneport Tests Closing"
#define PP_CLOSING_VALUE L"closed by"

struct options {
    unsigned seconds;
    bool close_itself;
    bool clean_up;
};

// What main and the window procedure share. The procedure finds it through the window's user
// data.
struct closing {
    struct pp_test_run *run;
    bool closed;
};

// The files beside the program.
struct save_paths {
    wchar_t save[PP_CLOSING_PATH_MAX];
    wchar_t temporary[PP_CLOSING_PATH_MAX];
};

// Prints the line of a step that failed, with its reason and the Windows error code, and counts
// the failure.
static bool failed(struct pp_test_run *run, const char *step, const char *reason, DWORD error) {
    pp_test_line(run, "input: %s failed: %s, error %lu", step, reason, error);
    run->failures++;
    return false;
}

// Puts name in the program's folder into path.
static bool beside_program(const wchar_t *name, wchar_t *path) {
    const DWORD length = GetModuleFileNameW(NULL, path, PP_CLOSING_PATH_MAX);
    if (length == 0U || length >= PP_CLOSING_PATH_MAX) {
        return false;
    }
    wchar_t *end = wcsrchr(path, L'\\');
    if (end == NULL) {
        return false;
    }
    const size_t used = (size_t)(end - path) + 1U;
    const size_t size = wcslen(name) + 1U;
    if (used + size > PP_CLOSING_PATH_MAX) {
        return false;
    }
    memcpy(path + used, name, size * sizeof *name);
    return true;
}

static bool find_save_paths(struct save_paths *paths) {
    return (beside_program(L"closing.save", paths->save) &&
            beside_program(L"closing.save.tmp", paths->temporary)) != 0;
}

// Writes the save as games do: a temporary file, flushed, which then takes the save's place.
static bool write_save(struct pp_test_run *run, const struct save_paths *paths, const char *text,
                       DWORD size) {
    static const char *const k_step = "the save";
    HANDLE file = CreateFileW(paths->temporary, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return failed(run, k_step, "the temporary file is not made", GetLastError());
    }
    DWORD written = 0U;
    const bool complete = (WriteFile(file, text, size, &written, NULL) != FALSE &&
                           written == size && FlushFileBuffers(file) != FALSE) != 0;
    const DWORD error = complete ? ERROR_SUCCESS : GetLastError();
    if (CloseHandle(file) == FALSE) {
        return failed(run, k_step, "the temporary file does not close", GetLastError());
    }
    if (!complete) {
        return failed(run, k_step, "the temporary file is not written", error);
    }
    if (MoveFileExW(paths->temporary, paths->save,
                    MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH) == FALSE) {
        return failed(run, k_step, "the temporary file does not replace it", GetLastError());
    }
    return true;
}

static bool read_save(struct pp_test_run *run, const struct save_paths *paths, const char *text,
                      DWORD size) {
    static const char *const k_step = "the save";
    HANDLE file = CreateFileW(paths->save, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                              FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return failed(run, k_step, "it does not open", GetLastError());
    }
    char found[PP_CLOSING_SAVE_MAX];
    DWORD got = 0U;
    const bool read = ReadFile(file, found, sizeof found, &got, NULL) != FALSE;
    const DWORD error = read ? ERROR_SUCCESS : GetLastError();
    (void)CloseHandle(file);
    if (!read) {
        return failed(run, k_step, "it cannot be read", error);
    }
    if (got != size || memcmp(found, text, size) != 0) {
        return failed(run, k_step, "it holds something else", ERROR_INVALID_DATA);
    }
    return true;
}

// The save holds the process's number, so that what is read back is what this run wrote.
static void keep_save(struct pp_test_run *run) {
    struct save_paths paths;
    if (!find_save_paths(&paths)) {
        (void)failed(run, "the save", "the program's folder is not found", GetLastError());
        return;
    }
    char text[PP_CLOSING_SAVE_MAX];
    const int length = snprintf(text, sizeof text, "saved by process %lu\n", GetCurrentProcessId());
    if (length <= 0 || (size_t)length >= sizeof text) {
        (void)failed(run, "the save", "its text is not made", ERROR_INVALID_DATA);
        return;
    }
    if (write_save(run, &paths, text, (DWORD)length) &&
        read_save(run, &paths, text, (DWORD)length)) {
        pp_test_line(run, "input: the save is written");
    }
}

static void keep_registry_value(struct pp_test_run *run) {
    static const char *const k_step = "the registry value";
    const DWORD value = GetCurrentProcessId();
    HKEY key = NULL;
    LSTATUS status = RegCreateKeyExW(HKEY_CURRENT_USER, PP_CLOSING_KEY, 0U, NULL, 0U, KEY_SET_VALUE,
                                     NULL, &key, NULL);
    if (status != ERROR_SUCCESS) {
        (void)failed(run, k_step, "the key is not made", (DWORD)status);
        return;
    }
    status =
        RegSetValueExW(key, PP_CLOSING_VALUE, 0U, REG_DWORD, (const BYTE *)&value, sizeof value);
    const LSTATUS closed = RegCloseKey(key);
    if (status != ERROR_SUCCESS) {
        (void)failed(run, k_step, "it is not set", (DWORD)status);
        return;
    }
    if (closed != ERROR_SUCCESS) {
        (void)failed(run, k_step, "the key does not close", (DWORD)closed);
        return;
    }
    DWORD found = 0U;
    DWORD size = sizeof found;
    status = RegGetValueW(HKEY_CURRENT_USER, PP_CLOSING_KEY, PP_CLOSING_VALUE, RRF_RT_REG_DWORD,
                          NULL, &found, &size);
    if (status != ERROR_SUCCESS) {
        (void)failed(run, k_step, "it cannot be read", (DWORD)status);
        return;
    }
    if (found != value) {
        (void)failed(run, k_step, "it holds something else", ERROR_INVALID_DATA);
        return;
    }
    pp_test_line(run, "input: the registry value is written");
}

// Removes one file, which need not be there.
static void remove_file(struct pp_test_run *run, const wchar_t *path) {
    if (DeleteFileW(path) == FALSE) {
        const DWORD error = GetLastError();
        if (error != ERROR_FILE_NOT_FOUND) {
            (void)failed(run, "the clean-up", "a file stays", error);
        }
    }
}

static void clean_up(struct pp_test_run *run) {
    struct save_paths paths;
    if (find_save_paths(&paths)) {
        remove_file(run, paths.save);
        remove_file(run, paths.temporary);
    } else {
        (void)failed(run, "the clean-up", "the program's folder is not found", GetLastError());
    }
    const LSTATUS status = RegDeleteKeyW(HKEY_CURRENT_USER, PP_CLOSING_KEY);
    if (status != ERROR_SUCCESS && status != ERROR_FILE_NOT_FOUND) {
        (void)failed(run, "the clean-up", "the key stays", (DWORD)status);
    }
    if (run->failures == 0U) {
        pp_test_line(run, "input: cleaned up");
    }
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_NCCREATE) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct closing *closing = (struct closing *)GetWindowLongPtrW(window, GWLP_USERDATA);
    // The keys, and the system commands that they make, go to the default handling.
    if (closing == NULL || message != WM_CLOSE) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    pp_test_line(closing->run, "input: asked to close");
    keep_save(closing->run);
    keep_registry_value(closing->run);
    closing->closed = true;
    (void)DestroyWindow(window);
    return 0;
}

static void take_foreground(HWND window) {
    (void)SetForegroundWindow(window);
    (void)SetActiveWindow(window);
    (void)SetFocus(window);
}

static HWND open_window(struct closing *closing) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        // A black window shows nothing that could be taken for an image of the test.
        .hbrBackground = (HBRUSH)GetStockObject(BLACK_BRUSH),
        .lpszClassName = L"PaneportClosing",
    };
    if (!pp_test_check(closing->run, RegisterClassW(&window_class) != 0, "RegisterClassW works")) {
        return NULL;
    }
    HWND window =
        CreateWindowExW(0U, window_class.lpszClassName, L"Paneport closing test",
                        WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                        GetSystemMetrics(SM_CYSCREEN), NULL, NULL, window_class.hInstance, closing);
    if (!pp_test_check(closing->run, window != NULL, "CreateWindowExW works")) {
        return NULL;
    }
    take_foreground(window);
    return window;
}

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// Handles messages until the window was asked to close or the time is over. A run that closes
// itself does not wait for the focus, which a system may refuse to a program that nobody started
// by hand, and needs none for a message that it posts to itself.
static void run_until_closed(struct closing *closing, HWND window, const struct options *options) {
    const ULONGLONG end = GetTickCount64() + ((ULONGLONG)options->seconds * 1000U);
    bool ready = false;
    unsigned steps = 0U;
    while (!closing->closed && GetTickCount64() < end) {
        pump_messages();
        if (closing->closed) {
            return;
        }
        if (!ready && (options->close_itself || GetFocus() == window)) {
            ready = true;
            pp_test_line(closing->run, "input: ready");
            if (options->close_itself &&
                !pp_test_check(closing->run,
                               PostMessageW(window, WM_SYSCOMMAND, SC_CLOSE, 0) != FALSE,
                               "PostMessageW works")) {
                return;
            }
        } else if (!ready && steps % PP_CLOSING_FOCUS_RETRY_STEPS == 0U) {
            take_foreground(window);
        }
        steps++;
        (void)MsgWaitForMultipleObjectsEx(0U, NULL, PP_CLOSING_STEP_MILLISECONDS, QS_ALLINPUT,
                                          MWMO_INPUTAVAILABLE);
    }
    if (!closing->closed) {
        pp_test_line(closing->run, "input: no close came within %u seconds", options->seconds);
        closing->run->failures++;
    }
}

static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--close-itself") == 0) {
            options->close_itself = true;
            continue;
        }
        if (strcmp(argv[index], "--clean-up") == 0) {
            options->clean_up = true;
            continue;
        }
        if (strcmp(argv[index], "--seconds") != 0 || index + 1 >= argc) {
            return false;
        }
        index++;
        char *end = NULL;
        const unsigned long seconds = strtoul(argv[index], &end, 10);
        if (end == argv[index] || *end != '\0' || seconds == 0U ||
            seconds > PP_CLOSING_MAX_SECONDS) {
            return false;
        }
        options->seconds = (unsigned)seconds;
    }
    return true;
}

int main(int argc, char **argv) {
    struct options options = {PP_CLOSING_DEFAULT_SECONDS, false, false};
    if (!parse_options(argc, argv, &options)) {
        (void)fprintf(stderr, "closing: the arguments are --seconds <1 to 3600>, --close-itself "
                              "and --clean-up\n");
        return PP_CLOSING_EXIT_ARGUMENTS;
    }
    struct pp_test_run run = {"closing", 0U, false};
    if (options.clean_up) {
        clean_up(&run);
        return pp_test_finish(&run, 0);
    }
    struct closing closing = {.run = &run};
    HWND window = open_window(&closing);
    if (window != NULL) {
        run_until_closed(&closing, window, &options);
        if (!closing.closed) {
            (void)DestroyWindow(window);
        }
    }
    return pp_test_finish(&run, 0);
}
