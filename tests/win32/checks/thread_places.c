// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "thread_places.h"

#include <string.h>

#include <windows.h>
#include <winternl.h>

#include "child_process.h"

// The class of the harness's call, which no version of Windows has.
#define HARNESS_CLASS ((PROCESSINFOCLASS)1003)

// How long a thread tries for the harness's lock, which another thread may hold until it is ended,
// and the work of a short call, in milliseconds.
#define LOCK_WAIT_MS 60000U
#define SHORT_WORK_MS 2U

// The program's own exception, which its handler ignores.
#define RAISED_CODE 0xE0505002UL

// What a thread does in a short stay before it makes a system call.
#define SHORT_COUNTS 1000U

#define WINDOW_CLASS L"PaneportThreadPlaces"

static struct {
    CRITICAL_SECTION section;
    // An event that nobody sets, and one that is set over and over.
    HANDLE never;
    HANDLE busy;
    // A file, for handles that Wine's Unix side keeps a descriptor for.
    HANDLE file;
    // A heap of its own for PP_PLACE_HEAP, because a thread that is ended there leaves it locked.
    HANDLE heap;
    // Where each thread finds its struct pp_thread.
    DWORD slot;
} g_places;

// ---- the harness's call ----

// The parameters of the function that the harness's call calls back.
struct callback_parameters {
    ULONGLONG callback;
    ULONGLONG call;
};

static void stay_at_place(struct pp_thread *thread);

// Runs in the program again, below the harness's call, on the thread that made it.
static NTSTATUS NTAPI on_callback(void *parameters, ULONG size) {
    (void)parameters;
    (void)size;
    stay_at_place(TlsGetValue(g_places.slot));
    return 0;
}

bool pp_harness_make(struct pp_harness_call *call) {
    call->callback = (ULONGLONG)(ULONG_PTR)on_callback;
    // NOLINTNEXTLINE(clang-analyzer-optin.core.EnumCastOutOfRange): only the fork knows the class.
    return NtSetInformationProcess(GetCurrentProcess(), HARNESS_CLASS, call, sizeof *call) >= 0;
}

bool pp_harness_count(struct pp_harness_call *counts, bool measure) {
    memset(counts, 0, sizeof *counts);
    if (measure) {
        counts->flags = PP_HARNESS_MEASURE;
    }
    return pp_harness_make(counts);
}

// ---- in the program's code ----

void pp_stay_compute(struct pp_thread *thread) {
    for (;;) {
        thread->counts++;
    }
}

void pp_stay_wait(struct pp_thread *thread) {
    (void)thread;
    (void)WaitForSingleObject(g_places.never, INFINITE);
}

void pp_stay_call(struct pp_thread *thread) {
    for (;;) {
        (void)SetEvent(g_places.busy);
        thread->counts++;
    }
}

static void note_progress(struct pp_thread *thread, LONG progress) {
    (void)InterlockedExchange(&thread->progress, progress);
}

static void stay_at_place(struct pp_thread *thread) {
    note_progress(thread, PP_THREAD_THERE);
    if (thread->stay != NULL) {
        thread->stay(thread);
        return;
    }
    for (unsigned count = 0U; count < SHORT_COUNTS; count++) {
        thread->counts++;
    }
    (void)SetEvent(g_places.busy);
}

static void go_nowhere(struct pp_thread *thread) { stay_at_place(thread); }

static void use_heap(struct pp_thread *thread) {
    // Of many sizes, so that the heap's large blocks take part.
    const SIZE_T size = ((SIZE_T)(thread->counts % 64U) * 1024U) + 16U;
    unsigned char *block = HeapAlloc(g_places.heap, 0U, size);
    if (block != NULL) {
        block[size - 1U] = 1U;
        (void)HeapFree(g_places.heap, 0U, block);
    }
    thread->counts++;
    note_progress(thread, PP_THREAD_THERE);
}

static LONG CALLBACK ignore_own_exception(EXCEPTION_POINTERS *information) {
    if (information->ExceptionRecord->ExceptionCode != RAISED_CODE) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    return EXCEPTION_CONTINUE_EXECUTION;
}

static void raise_exception(struct pp_thread *thread) {
    RaiseException(RAISED_CODE, 0U, 0U, NULL);
    thread->counts++;
    note_progress(thread, PP_THREAD_THERE);
}

// ---- waits ----

static void wait_for_object(struct pp_thread *thread) {
    // A thread that comes back waits for a moment.
    (void)WaitForSingleObject(g_places.never, thread->stay != NULL ? INFINITE : 1U);
}

static void sleep_long(struct pp_thread *thread) {
    Sleep(thread->stay != NULL ? PP_CHILD_LIFE_MS : 1U);
}

static void wait_for_section(struct pp_thread *thread) {
    (void)thread;
    EnterCriticalSection(&g_places.section);
    LeaveCriticalSection(&g_places.section);
}

static void wait_for_message(struct pp_thread *thread) {
    (void)thread;
    MSG message;
    while (GetMessageW(&message, NULL, 0U, 0U) > 0) {
        // Nobody posts one to this thread.
    }
}

// ---- system calls ----

static void use_handles(struct pp_thread *thread) {
    HANDLE copy = NULL;
    if (DuplicateHandle(GetCurrentProcess(), g_places.file, GetCurrentProcess(), &copy, 0U, FALSE,
                        DUPLICATE_SAME_ACCESS) != FALSE) {
        // The size makes the Unix side fetch a descriptor, which it keeps until the handle closes.
        LARGE_INTEGER size;
        (void)GetFileSizeEx(copy, &size);
        (void)CloseHandle(copy);
    }
    thread->counts++;
    note_progress(thread, PP_THREAD_THERE);
}

static HWND make_window(void) {
    return CreateWindowExW(0U, WINDOW_CLASS, L"", 0U, 0, 0, 8, 8, HWND_MESSAGE, NULL,
                           GetModuleHandleW(NULL), NULL);
}

// Moves the window, for which win32u itself sends WM_WINDOWPOSCHANGING to the window procedure, by
// a callback from the Unix side.
static void move_window(struct pp_thread *thread) {
    thread->counts++;
    (void)SetWindowPos(thread->window, NULL, (int)(thread->counts % 100U), 0, 8, 8,
                       SWP_NOZORDER | SWP_NOACTIVATE);
}

static void use_windows(struct pp_thread *thread) {
    thread->window = make_window();
    if (thread->window == NULL) {
        return;
    }
    move_window(thread);
    HDC context = GetDC(thread->window);
    if (context != NULL) {
        (void)ReleaseDC(thread->window, context);
    }
    (void)DestroyWindow(thread->window);
    note_progress(thread, PP_THREAD_THERE);
}

static DWORD WINAPI end_at_once(LPVOID parameter) {
    (void)parameter;
    return 0U;
}

// An end of the process finds the other thread on its way in, too, with pipes to the server that
// only it knows of.
static void start_threads(struct pp_thread *thread) {
    HANDLE other = CreateThread(NULL, 0U, end_at_once, NULL, 0U, NULL);
    if (other != NULL) {
        (void)WaitForSingleObject(other, INFINITE);
        (void)CloseHandle(other);
    }
    thread->counts++;
    note_progress(thread, PP_THREAD_THERE);
}

// ---- callbacks from the Unix side ----

// Calls back under the harness's lock.
static void call_back_locked(struct pp_thread *thread) {
    struct pp_harness_call *call = &thread->own_call;
    call->flags = PP_HARNESS_LOCK | PP_HARNESS_CALLBACK;
    call->lock_ms = LOCK_WAIT_MS;
    (void)pp_harness_make(call);
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    struct pp_thread *thread = TlsGetValue(g_places.slot);
    if (message == WM_WINDOWPOSCHANGING && thread != NULL) {
        if (thread->place == PP_PLACE_PROCEDURE) {
            stay_at_place(thread);
        } else if (thread->place == PP_PLACE_NESTED) {
            call_back_locked(thread);
        }
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

static LRESULT CALLBACK hook_procedure(int code, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the hook gets the message's address as a number.
    const CWPSTRUCT *sent = (const CWPSTRUCT *)lparam;
    if (code == HC_ACTION && sent->message == WM_WINDOWPOSCHANGING) {
        stay_at_place(TlsGetValue(g_places.slot));
    }
    return CallNextHookEx(NULL, code, wparam, lparam);
}

// Goes to the window procedure, and from there under the lock if the place is there.
static void enter_procedure(struct pp_thread *thread) {
    if (thread->window == NULL) {
        thread->window = make_window();
    }
    move_window(thread);
}

static void enter_hook(struct pp_thread *thread) {
    if (thread->window == NULL) {
        thread->window = make_window();
    }
    HHOOK hook = SetWindowsHookExW(WH_CALLWNDPROC, hook_procedure, NULL, GetCurrentThreadId());
    if (hook == NULL) {
        return;
    }
    move_window(thread);
    (void)UnhookWindowsHookEx(hook);
}

// ---- the Unix side's own work ----

static void wait_for_lock(struct pp_thread *thread) {
    struct pp_harness_call *call = &thread->own_call;
    call->flags = PP_HARNESS_LOCK;
    call->lock_ms = LOCK_WAIT_MS;
    (void)pp_harness_make(call);
}

static void work(struct pp_thread *thread) {
    if (thread->call != NULL) {
        (void)pp_harness_make(thread->call);
        if (thread->returned != NULL) {
            (void)InterlockedIncrement(thread->returned);
        }
        return;
    }
    // Every other call sleeps, and two of four hold the lock.
    struct pp_harness_call *call = &thread->own_call;
    call->flags = 0U;
    if ((thread->counts & 1U) != 0U) {
        call->flags |= PP_HARNESS_SLEEP;
    }
    if ((thread->counts & 2U) != 0U) {
        call->flags |= PP_HARNESS_LOCK;
    }
    call->lock_ms = LOCK_WAIT_MS;
    call->work_ms = SHORT_WORK_MS;
    (void)pp_harness_make(call);
    thread->counts++;
}

// ---- the threads ----

typedef void (*go_t)(struct pp_thread *thread);

// Takes a thread to its place once. The places whose thread comes back from there by itself, though
// it should stay, are visited again.
static const go_t k_ways[PP_PLACE_COUNT] = {
    [PP_PLACE_GUEST] = go_nowhere,          [PP_PLACE_HEAP] = use_heap,
    [PP_PLACE_EXCEPTION] = raise_exception, [PP_PLACE_WAIT] = wait_for_object,
    [PP_PLACE_SLEEP] = sleep_long,          [PP_PLACE_SECTION] = wait_for_section,
    [PP_PLACE_MESSAGE] = wait_for_message,  [PP_PLACE_HANDLES] = use_handles,
    [PP_PLACE_WINDOWS] = use_windows,       [PP_PLACE_THREADS] = start_threads,
    [PP_PLACE_PROCEDURE] = enter_procedure, [PP_PLACE_HOOK] = enter_hook,
    [PP_PLACE_LOCK] = call_back_locked,     [PP_PLACE_NESTED] = enter_procedure,
    [PP_PLACE_QUEUE] = wait_for_lock,       [PP_PLACE_WORK] = work,
};

static DWORD WINAPI run_thread(LPVOID parameter) {
    struct pp_thread *thread = parameter;
    if (TlsSetValue(g_places.slot, thread) == FALSE) {
        return PP_CHILD_EXIT_SETUP;
    }
    note_progress(thread, PP_THREAD_ON_ITS_WAY);
    // One long call is all that a thread with a call of the program's makes.
    do {
        k_ways[thread->place](thread);
    } while (thread->call == NULL);
    return 0U;
}

bool pp_places_open(void) {
    InitializeCriticalSection(&g_places.section);
    EnterCriticalSection(&g_places.section);
    g_places.never = CreateEventW(NULL, TRUE, FALSE, NULL);
    g_places.busy = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_places.heap = HeapCreate(0U, 0U, 0U);
    g_places.slot = TlsAlloc();
    wchar_t self[MAX_PATH];
    const DWORD length = GetModuleFileNameW(NULL, self, MAX_PATH);
    if (length == 0U || length >= MAX_PATH || g_places.slot == TLS_OUT_OF_INDEXES) {
        return false;
    }
    g_places.file = CreateFileW(self, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0U, NULL);
    WNDCLASSW window_class;
    memset(&window_class, 0, sizeof window_class);
    window_class.lpfnWndProc = window_procedure;
    window_class.hInstance = GetModuleHandleW(NULL);
    window_class.lpszClassName = WINDOW_CLASS;
    return (g_places.never != NULL && g_places.busy != NULL && g_places.heap != NULL &&
            g_places.file != INVALID_HANDLE_VALUE && RegisterClassW(&window_class) != 0U &&
            AddVectoredExceptionHandler(1U, ignore_own_exception) != NULL) != 0;
}

bool pp_thread_start(struct pp_thread *thread) {
    thread->handle = CreateThread(NULL, 0U, run_thread, thread, 0U, NULL);
    return thread->handle != NULL;
}

bool pp_thread_wait(const struct pp_thread *thread, LONG progress) {
    return pp_wait_for_count(thread->handle, &thread->progress, progress);
}

bool pp_thread_arrive(const struct pp_thread *thread) {
    switch (thread->place) {
    case PP_PLACE_WAIT:
    case PP_PLACE_SLEEP:
    case PP_PLACE_SECTION:
    case PP_PLACE_MESSAGE:
    case PP_PLACE_QUEUE:
    case PP_PLACE_WORK:
        if (!pp_thread_wait(thread, PP_THREAD_ON_ITS_WAY)) {
            return false;
        }
        break;
    default:
        if (!pp_thread_wait(thread, PP_THREAD_THERE)) {
            return false;
        }
        break;
    }
    // Also the wait of a stay begins a moment after the thread's word.
    Sleep(PP_PLACE_SETTLE_MS);
    return true;
}
