// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_d3d11.exe, the program of the case kill_d3d_device (S8.1.7, docs/design/pseudo-processes.md
// sections 7.5 and 11): it ends processes that own a Direct3D 11 device, at the moments that are
// hardest for the driver below them, while the parent presents with a device of its own.
//
//   proc_d3d11.exe kill <count> [harness]
//
// The parent shows a window of one color and presents to it from its first line to its last, on a
// thread of its own, so that a call that hangs fails a check of the main thread instead of hanging
// the run. It reads each frame back before it presents it. Its children, one after another:
//
//   1. a child that draws with a device without a window is terminated;
//   2. five children end themselves with a live device, by ExitProcess;
//   3. children that create and release devices in a loop are terminated in the middle of a
//      creation, <count> times, and then in the middle of a release, <count> times;
//   4. a child that presents is terminated, three times.
//
// After each end the parent checks the child's exit code and that its own presents go on, and at
// the end that none of its calls failed and that they stayed quick.
//
// Wine's ExitProcess ends the process's other threads, which are the driver's here, and waits for
// them, 2 s at most, before it runs the loader's shutdown. The children of 2 measure that wait,
// from their call to the first callback of the shutdown, and three of the five must stay below
// the 2 s: a thread of the driver that does not leave costs every child the whole wait, while a
// slow machine costs one of them some of it.
//
// Whether a termination of 3 hit the step that it aimed at is luck, and the last step that the
// child wrote to its page tells it. The parent aims at a pseudo-random moment of the step, whose
// length it knows once a child has been through it, and goes on until it has hit it <count> times,
// for a bounded number of attempts. A step creates or releases several devices, so that it is long
// against the time that a termination takes.
//
// "harness" is for the case. The parent's window and those of the children that present then cover
// the monitor, each child's in front of the parent's, and at the end the parent keeps its last
// frame until the harness made the file C:\paneport-tests\read, which says that it read the layer.
// Only that shows that the parent got its drawable back after the third child, because Present
// succeeds without one. Without "harness", for a run by hand, the windows are small and none takes
// the focus. The lines are the same but for the one that starts with "info: ".

#include <stdbool.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <dxgi.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_d3d11"

// The exit codes of a child that was terminated and of one that ended itself.
#define KILL_CODE 77U
#define EXIT_CODE 23U

// How many children end themselves, how many of them must be shut down before the bound of Wine's
// ExitProcess, and that bound, in microseconds.
#define EXIT_CHILDREN 5U
#define EXIT_CHILDREN_IN_TIME 3U
#define EXIT_BOUND_US 2000000

// The frames that the parent must present after each end, those that a child must have presented
// before it is terminated, and the longest pause between the two, in microseconds, which is about
// three frames.
#define FRAMES_AFTER_END 10
#define CHILD_FRAMES 5
#define PRESENTING_CHILDREN 3U
#define PRESENTING_DELAY_US 50000U

// The largest <count>, and how many children the parent may use for each hit, and beyond that.
#define COUNT_MAX 100U
#define ATTEMPTS_PER_HIT 10U
#define SPARE_ATTEMPTS 20U
// The children are ended in one of their first cycles: in the first, whose creation also loads and
// sets up the driver, or in one of the next two.
#define CYCLES_TO_AIM_AT 3U

// How many devices a child creates and releases in one cycle, and the steps of the cycle. The page
// counts the steps.
#define CHURN_DEVICES 4U
#define STEP_CREATING 1
#define STEP_DRAWING 2
#define STEP_RELEASING 3
#define STEPS_PER_CYCLE 4

// The side of the image of a device without a window, and how often a child that ends itself draws
// before.
#define IMAGE_SIDE 64U
#define DRAWS_BEFORE_EXIT 3U

// The small windows of a run by hand: the parent's, and the children's beside it.
#define SMALL_WIDTH 160
#define SMALL_HEIGHT 120
#define SMALL_TOP 24
#define SMALL_PARENT_LEFT 24
#define SMALL_CHILD_LEFT 200

// The pause after a present that no display paced, how long the last frame waits for the harness,
// and the pause between two looks, in milliseconds.
#define OCCLUDED_MS 10U
#define HOLD_MS 60000U
#define HOLD_STEP_MS 20U

// The start of the pseudo-random sequence.
#define RANDOM_SEED 0x2545F491U

struct color {
    unsigned char red;
    unsigned char green;
    unsigned char blue;
};

static const struct color k_parent_color = {40U, 160U, 90U};
static const struct color k_child_color = {200U, 60U, 40U};

// What a child writes to its page. The members are single words, so that a child that is ended in
// the middle of a write leaves no half value.
struct report {
    // The frames of a child that presents.
    volatile LONG frames;
    // The steps that a child that creates and releases devices has begun, and how long its first
    // creation, its last other creation and its last release took, in microseconds.
    volatile LONG steps;
    volatile LONG first_creation_us;
    volatile LONG creation_us;
    volatile LONG release_us;
    // The time from a child's ExitProcess to the first callback of the loader's shutdown, in
    // microseconds, and whether that callback came.
    volatile LONG shutdown_us;
    volatile LONG shut_down;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- drawing ----

// What a thread draws with: a device, and an image that it fills with one color and reads back.
// The image is a swap chain's back buffer, or a texture for a device without a window.
struct canvas {
    struct pp_calls *calls;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    ID3D11Texture2D *image;
    ID3D11RenderTargetView *target;
    ID3D11Texture2D *staging;
    D3D11_BOX center;
};

static bool create_device(struct canvas *canvas) {
    const D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL_11_0;
    return PP_CALL(canvas->calls, "D3D11CreateDevice",
                   D3D11CreateDevice(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, &level, 1U,
                                     D3D11_SDK_VERSION, &canvas->device, NULL, &canvas->context));
}

static bool create_device_for_window(struct canvas *canvas, HWND window) {
    const D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL_11_0;
    // A size of 0 takes the window's.
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Format = DXGI_FORMAT_B8G8R8A8_UNORM},
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 2U,
        .OutputWindow = window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    return (PP_CALL(canvas->calls, "D3D11CreateDeviceAndSwapChain",
                    D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, &level,
                                                  1U, D3D11_SDK_VERSION, &description,
                                                  &canvas->swap_chain, &canvas->device, NULL,
                                                  &canvas->context)) &&
            PP_CALL(canvas->calls, "IDXGISwapChain::GetBuffer",
                    IDXGISwapChain_GetBuffer(canvas->swap_chain, 0U, &IID_ID3D11Texture2D,
                                             (void **)&canvas->image))) != 0;
}

static bool create_image(struct canvas *canvas) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = IMAGE_SIDE,
        .Height = IMAGE_SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    return PP_CALL(
        canvas->calls, "ID3D11Device::CreateTexture2D",
        ID3D11Device_CreateTexture2D(canvas->device, &description, NULL, &canvas->image));
}

// Makes the view that fills the image and the texture of one pixel that takes its center.
static bool create_target(struct canvas *canvas) {
    if (!PP_CALL(canvas->calls, "ID3D11Device::CreateRenderTargetView",
                 ID3D11Device_CreateRenderTargetView(
                     canvas->device, (ID3D11Resource *)canvas->image, NULL, &canvas->target))) {
        return false;
    }
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(canvas->image, &description);
    const UINT x = description.Width / 2U;
    const UINT y = description.Height / 2U;
    canvas->center = (D3D11_BOX){x, y, 0U, x + 1U, y + 1U, 1U};
    description = (D3D11_TEXTURE2D_DESC){
        .Width = 1U,
        .Height = 1U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    return PP_CALL(
        canvas->calls, "ID3D11Device::CreateTexture2D",
        ID3D11Device_CreateTexture2D(canvas->device, &description, NULL, &canvas->staging));
}

// Creates the device and its image, for the window or, when that is NULL, for none. What a failure
// leaves is for canvas_close.
static bool canvas_open(struct canvas *canvas, struct pp_calls *calls, HWND window) {
    memset(canvas, 0, sizeof *canvas);
    canvas->calls = calls;
    if (window != NULL) {
        return (create_device_for_window(canvas, window) && create_target(canvas)) != 0;
    }
    return (create_device(canvas) && create_image(canvas) && create_target(canvas)) != 0;
}

static void release_object(void *object) {
    if (object != NULL) {
        (void)IUnknown_Release((IUnknown *)object);
    }
}

// Releases everything, the device last.
static void canvas_close(struct canvas *canvas) {
    pp_calls_begin(canvas->calls);
    release_object(canvas->staging);
    release_object(canvas->target);
    release_object(canvas->image);
    release_object(canvas->swap_chain);
    release_object(canvas->context);
    release_object(canvas->device);
    (void)pp_calls_note(canvas->calls, "the release of a device", S_OK);
}

// Fills the image with the color and copies its center, and leaves both to the GPU.
static void canvas_fill(const struct canvas *canvas, const struct color *color) {
    const FLOAT values[4] = {
        (FLOAT)color->red / 255.0F,
        (FLOAT)color->green / 255.0F,
        (FLOAT)color->blue / 255.0F,
        1.0F,
    };
    pp_calls_begin(canvas->calls);
    ID3D11DeviceContext_ClearRenderTargetView(canvas->context, canvas->target, values);
    ID3D11DeviceContext_CopySubresourceRegion(canvas->context, (ID3D11Resource *)canvas->staging,
                                              0U, 0U, 0U, 0U, (ID3D11Resource *)canvas->image, 0U,
                                              &canvas->center);
    ID3D11DeviceContext_Flush(canvas->context);
    (void)pp_calls_note(canvas->calls, "ID3D11DeviceContext::Flush", S_OK);
}

// Fills the image and reads its center back, which waits for the GPU.
static bool canvas_draw(const struct canvas *canvas, const struct color *color) {
    canvas_fill(canvas, color);
    ID3D11Resource *staging = (ID3D11Resource *)canvas->staging;
    D3D11_MAPPED_SUBRESOURCE mapped;
    if (!PP_CALL(
            canvas->calls, "ID3D11DeviceContext::Map",
            ID3D11DeviceContext_Map(canvas->context, staging, 0U, D3D11_MAP_READ, 0U, &mapped))) {
        return false;
    }
    // The format's order in memory is blue, green, red.
    const unsigned char pixel[3] = {color->blue, color->green, color->red};
    pp_calls_begin(canvas->calls);
    const bool same = memcmp(mapped.pData, pixel, sizeof pixel) == 0;
    ID3D11DeviceContext_Unmap(canvas->context, staging, 0U);
    return pp_calls_note(canvas->calls, "the comparison of a frame with its color",
                         same ? S_OK : E_FAIL);
}

static bool canvas_present(const struct canvas *canvas) {
    pp_calls_begin(canvas->calls);
    const HRESULT result = IDXGISwapChain_Present(canvas->swap_chain, 1U, 0U);
    const bool presented = pp_calls_note(canvas->calls, "IDXGISwapChain::Present", result);
    if (result == DXGI_STATUS_OCCLUDED) {
        // Nothing shows the window, so the present did not wait for the display.
        Sleep(OCCLUDED_MS);
    }
    return presented;
}

// ---- the window ----

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_ERASEBKGND) {
        return 1;
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

// Shows a window over the whole monitor, or a small one, at left, that does not take the focus.
static HWND open_window(struct pp_calls *calls, bool covers, int left) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportProcD3D11",
    };
    pp_calls_begin(calls);
    HWND window = NULL;
    if (RegisterClassW(&window_class) != 0) {
        if (covers) {
            window = CreateWindowExW(0U, window_class.lpszClassName, L"Paneport process end test",
                                     WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                                     GetSystemMetrics(SM_CYSCREEN), NULL, NULL,
                                     window_class.hInstance, NULL);
        } else {
            window = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW,
                                     window_class.lpszClassName, L"Paneport process end test",
                                     WS_POPUP, left, SMALL_TOP, SMALL_WIDTH, SMALL_HEIGHT, NULL,
                                     NULL, window_class.hInstance, NULL);
        }
    }
    const HRESULT result = window != NULL ? S_OK : HRESULT_FROM_WIN32(GetLastError());
    if (pp_calls_note(calls, "CreateWindowExW", result) && !covers) {
        (void)ShowWindow(window, SW_SHOWNOACTIVATE);
    }
    return window;
}

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)DispatchMessageW(&message);
    }
}

// ---- the parent's presents ----

// The thread that presents for the parent. The main thread owns it, and leaves it to the process's
// end when the thread does not end.
struct presenter {
    HANDLE thread;
    bool covers;
    // The main thread sets these: end, and keep the last frame.
    volatile LONG stop;
    volatile LONG hold;
    // The thread raises this after each present.
    volatile LONG frames;
    // The thread's, for the main thread to read once the thread has ended.
    struct pp_calls calls;
};

static DWORD WINAPI present_until_stopped(LPVOID parameter) {
    struct presenter *presenter = parameter;
    struct canvas canvas;
    HWND window = open_window(&presenter->calls, presenter->covers, SMALL_PARENT_LEFT);
    if (window == NULL) {
        return 0U;
    }
    bool good = canvas_open(&canvas, &presenter->calls, window);
    while (good && presenter->stop == 0) {
        pump_messages();
        if (presenter->hold != 0) {
            Sleep(HOLD_STEP_MS);
            continue;
        }
        good = (canvas_draw(&canvas, &k_parent_color) && canvas_present(&canvas)) != 0;
        if (good) {
            (void)InterlockedIncrement(&presenter->frames);
        }
    }
    canvas_close(&canvas);
    (void)DestroyWindow(window);
    return 0U;
}

static struct presenter *presenter_start(struct pp_test_run *run, bool covers) {
    struct presenter *presenter =
        HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(struct presenter));
    if (presenter == NULL) {
        (void)pp_test_check(run, false, "there is memory for the parent's presenting thread");
        return NULL;
    }
    presenter->covers = covers;
    presenter->thread = CreateThread(NULL, 0U, present_until_stopped, presenter, 0U, NULL);
    if (!pp_test_check(run, presenter->thread != NULL, "the parent's presenting thread starts")) {
        (void)HeapFree(GetProcessHeap(), 0U, presenter);
        return NULL;
    }
    return presenter;
}

// Ends the thread and checks its calls. Returns whether the parent's presents were as they should.
static bool presenter_stop(struct pp_test_run *run, struct presenter *presenter) {
    (void)InterlockedExchange(&presenter->stop, 1);
    const DWORD waited = WaitForSingleObject(presenter->thread, PP_CHILD_END_BOUND_MS);
    if (!pp_test_check(run, waited == WAIT_OBJECT_0, "the parent's presenting thread ends")) {
        return false;
    }
    const bool good = pp_calls_check(run, &presenter->calls);
    (void)CloseHandle(presenter->thread);
    (void)HeapFree(GetProcessHeap(), 0U, presenter);
    return good;
}

// ---- the children ----

static LONG microseconds_since(LONGLONG start) {
    return (LONG)pp_ticks_to_us(pp_ticks_now() - start);
}

// Draws with a device until it is ended, so that the driver's threads have work at that moment.
static int child_draw(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    struct canvas canvas;
    bool good = (canvas_open(&canvas, &calls, NULL) && canvas_draw(&canvas, &k_child_color)) != 0;
    if (good) {
        good = pp_child_self_ready(self);
    }
    while (good) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        good = canvas_draw(&canvas, &k_child_color);
    }
    return pp_child_self_fail(self, &calls);
}

// What the callback of the loader's shutdown needs. Its slot holds the address.
struct shutdown_mark {
    struct report *report;
    LONGLONG start;
};

static void NTAPI note_shutdown(PVOID value) {
    const struct shutdown_mark *mark = value;
    mark->report->shutdown_us = microseconds_since(mark->start);
    (void)InterlockedExchange(&mark->report->shut_down, 1);
}

// Ends its process by ExitProcess with a device that is alive and has just got work. The loader's
// shutdown begins with the callbacks of the fiber-local storage, before the libraries', so that a
// slot of it marks the end of the wait for the other threads.
static int child_exit(const struct pp_child_self *self) {
    struct pp_calls calls = {0};
    struct canvas canvas;
    bool good = canvas_open(&canvas, &calls, NULL);
    for (unsigned index = 0U; good && index < DRAWS_BEFORE_EXIT; index++) {
        good = canvas_draw(&canvas, &k_child_color);
    }
    const DWORD slot = FlsAlloc(note_shutdown);
    if (!good || slot == FLS_OUT_OF_INDEXES || !pp_child_self_ready(self)) {
        return pp_child_self_fail(self, &calls);
    }
    canvas_fill(&canvas, &k_child_color);
    // The callback reads this frame, so the slot is set only now that the function does not return.
    // It has no callback until then, also when the setting fails.
    struct shutdown_mark mark = {self->page, pp_ticks_now()};
    if (FlsSetValue(slot, &mark) == FALSE) {
        return pp_child_self_fail(self, &calls);
    }
    ExitProcess(EXIT_CODE);
}

// Creates the devices of a cycle and draws with none yet.
static bool open_canvases(struct canvas canvases[CHURN_DEVICES], struct pp_calls *calls) {
    for (unsigned index = 0U; index < CHURN_DEVICES; index++) {
        if (!canvas_open(&canvases[index], calls, NULL)) {
            return false;
        }
    }
    return true;
}

static bool draw_canvases(const struct canvas canvases[CHURN_DEVICES]) {
    for (unsigned index = 0U; index < CHURN_DEVICES; index++) {
        if (!canvas_draw(&canvases[index], &k_child_color)) {
            return false;
        }
    }
    return true;
}

static void close_canvases(struct canvas canvases[CHURN_DEVICES]) {
    for (unsigned index = 0U; index < CHURN_DEVICES; index++) {
        canvas_close(&canvases[index]);
    }
}

// Creates devices, draws with each and releases them, again and again until it is ended, and
// writes each step before it begins.
static int child_churn(const struct pp_child_self *self) {
    struct report *report = self->page;
    struct pp_calls calls = {0};
    struct canvas canvases[CHURN_DEVICES];
    volatile LONG *creation_us = &report->first_creation_us;
    while (!pp_child_self_over(self)) {
        LONGLONG start = pp_ticks_now();
        (void)InterlockedIncrement(&report->steps);
        if (!open_canvases(canvases, &calls)) {
            break;
        }
        *creation_us = microseconds_since(start);
        creation_us = &report->creation_us;
        (void)InterlockedIncrement(&report->steps);
        if (!draw_canvases(canvases)) {
            break;
        }
        start = pp_ticks_now();
        (void)InterlockedIncrement(&report->steps);
        close_canvases(canvases);
        report->release_us = microseconds_since(start);
        (void)InterlockedIncrement(&report->steps);
    }
    return calls.failed != NULL ? pp_child_self_fail(self, &calls) : PP_CHILD_EXIT_ORPHAN;
}

// Presents to a window of its own until it is ended.
static int child_present(const struct pp_child_self *self) {
    struct report *report = self->page;
    struct pp_calls calls = {0};
    struct canvas canvas;
    const bool covers = strcmp(self->option, "harness") == 0;
    HWND window = open_window(&calls, covers, SMALL_CHILD_LEFT);
    if (window == NULL || !canvas_open(&canvas, &calls, window) || !pp_child_self_ready(self)) {
        return pp_child_self_fail(self, &calls);
    }
    while (!pp_child_self_over(self)) {
        pump_messages();
        if (!canvas_draw(&canvas, &k_child_color) || !canvas_present(&canvas)) {
            return pp_child_self_fail(self, &calls);
        }
        (void)InterlockedIncrement(&report->frames);
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// ---- the parent ----

struct parent {
    struct pp_test_run *run;
    struct presenter *presenter;
    bool harness;
    unsigned count;
    // The children started so far, which numbers them, and the state of the pseudo-random sequence.
    unsigned children;
    unsigned random;
    // The last known times of a churning child's steps, in microseconds, as in struct report, and 0
    // for a step that no child has been through yet: a child is then ended as the step begins.
    LONG first_creation_us;
    LONG creation_us;
    LONG release_us;
};

static bool start_child(struct parent *parent, struct pp_child *child, const char *role) {
    parent->children++;
    return pp_child_start(parent->run, child, role, parent->children,
                          parent->harness ? "harness" : NULL);
}

// Checks that the parent presents FRAMES_AFTER_END frames from now on.
static bool parent_presents(const struct parent *parent) {
    const struct presenter *presenter = parent->presenter;
    const LONG wanted = presenter->frames + FRAMES_AFTER_END;
    return pp_test_check(parent->run,
                         pp_wait_for_count(presenter->thread, &presenter->frames, wanted),
                         "the parent goes on presenting");
}

// Takes the times that the child has written, for the moments at which the next ones are ended.
static void learn_times(struct parent *parent, const struct report *report) {
    if (report->first_creation_us > 0) {
        parent->first_creation_us = report->first_creation_us;
    }
    if (report->creation_us > 0) {
        parent->creation_us = report->creation_us;
    }
    if (report->release_us > 0) {
        parent->release_us = report->release_us;
    }
}

static bool kill_drawing_child(struct parent *parent) {
    struct pp_child child;
    if (!start_child(parent, &child, "draw-child")) {
        return false;
    }
    const bool good =
        (pp_child_wait_ready(parent->run, &child) &&
         pp_child_kill(parent->run, &child, KILL_CODE) && parent_presents(parent)) != 0;
    pp_child_release(&child);
    if (good) {
        pp_test_line(parent->run, PROGRAM ": a child with a live device was terminated");
    }
    return good;
}

// One child that ends itself. Gives how long it waited for its other threads, or -1 when the
// loader's shutdown never came.
static bool let_child_exit(struct parent *parent, LONG *waited_us) {
    struct pp_child child;
    if (!start_child(parent, &child, "exit-child")) {
        return false;
    }
    const bool good =
        (pp_child_wait_ready(parent->run, &child) &&
         pp_child_ends_with(parent->run, &child, EXIT_CODE) && parent_presents(parent)) != 0;
    const struct report *report = child.page;
    *waited_us = report->shut_down != 0 ? report->shutdown_us : -1;
    pp_child_release(&child);
    return good;
}

static bool let_children_exit(struct parent *parent) {
    LONG waited_us[EXIT_CHILDREN];
    unsigned in_time = 0U;
    for (unsigned index = 0U; index < EXIT_CHILDREN; index++) {
        if (!let_child_exit(parent, &waited_us[index])) {
            return false;
        }
        if (waited_us[index] >= 0 && waited_us[index] < EXIT_BOUND_US) {
            in_time++;
        }
    }
    if (!pp_test_check(parent->run, in_time >= EXIT_CHILDREN_IN_TIME,
                       "most children that end themselves do not wait out the 2 s")) {
        for (unsigned index = 0U; index < EXIT_CHILDREN; index++) {
            pp_test_line(parent->run, PROGRAM ": child %u waited %ld us", index + 1U,
                         waited_us[index]);
        }
        return false;
    }
    pp_test_line(parent->run,
                 PROGRAM ": children ended themselves with a live device, without a wait of 2 s");
    return true;
}

// Waits until the child is in the step, in the cycle of that number, from 0 on, or in a later one.
// It looks all the time, because a step may take less than a millisecond, and once in a
// millisecond at the child itself.
static bool wait_for_step(const struct pp_child *child, LONG step, LONG cycle) {
    const struct report *report = child->page;
    const LONGLONG start = pp_ticks_now();
    const LONGLONG end = start + pp_ticks_of_ms(PP_CHILD_SETUP_BOUND_MS);
    LONGLONG next_look = start;
    for (;;) {
        const LONG steps = report->steps;
        if (steps % STEPS_PER_CYCLE == step && steps / STEPS_PER_CYCLE >= cycle) {
            return true;
        }
        const LONGLONG now = pp_ticks_now();
        if (now >= next_look) {
            next_look = now + pp_ticks_of_ms(1ULL);
            if (now >= end || !pp_child_runs(child)) {
                return false;
            }
        }
        (void)SwitchToThread();
    }
}

// One child that is terminated at a moment of the step, in one of its first cycles. Says whether
// the child was still in the step when it ended.
static bool aim_at_step(struct parent *parent, LONG step, unsigned attempt, bool *hit) {
    struct pp_test_run *run = parent->run;
    struct pp_child child;
    if (!start_child(parent, &child, "churn-child")) {
        return false;
    }
    const LONG cycle = (LONG)(attempt % CYCLES_TO_AIM_AT);
    const struct report *report = child.page;
    const bool reached = wait_for_step(&child, step, cycle);
    learn_times(parent, report);
    LONG length_us = parent->release_us;
    if (step == STEP_CREATING) {
        length_us = cycle == 0 ? parent->first_creation_us : parent->creation_us;
    }
    if (reached) {
        pp_wait_part_of(&parent->random, (unsigned long long)length_us);
    }
    // The order matters: a child that did not reach the step has often failed, and its exit code
    // and the call that it names say more than the check of the step.
    const bool good =
        (pp_child_kill(run, &child, KILL_CODE) &&
         pp_test_check(run, reached, "the child reaches the step") && parent_presents(parent)) != 0;
    *hit = report->steps % STEPS_PER_CYCLE == step;
    pp_child_release(&child);
    return good;
}

static bool kill_churning_children(struct parent *parent, LONG step, const char *name) {
    const unsigned attempts = (parent->count * ATTEMPTS_PER_HIT) + SPARE_ATTEMPTS;
    unsigned hits = 0U;
    for (unsigned attempt = 0U; attempt < attempts && hits < parent->count; attempt++) {
        bool hit = false;
        if (!aim_at_step(parent, step, attempt, &hit)) {
            return false;
        }
        if (hit) {
            hits++;
        }
    }
    if (!pp_test_check(parent->run, hits == parent->count, "enough children end in the step")) {
        pp_test_line(parent->run, PROGRAM ": %u of %u children ended during a device's %s", hits,
                     attempts, name);
        return false;
    }
    pp_test_line(parent->run, PROGRAM ": children were terminated during a device's %s", name);
    return true;
}

static bool kill_presenting_child(struct parent *parent) {
    struct pp_test_run *run = parent->run;
    struct pp_child child;
    if (!start_child(parent, &child, "present-child")) {
        return false;
    }
    bool good = pp_child_wait_ready(run, &child);
    if (good) {
        // A child whose presents fail has ended by now, and its exit code then fails the kill.
        const struct report *report = child.page;
        const bool presents = pp_wait_for_count(child.process, &report->frames, CHILD_FRAMES);
        pp_wait_part_of(&parent->random, PRESENTING_DELAY_US);
        good = (pp_child_kill(run, &child, KILL_CODE) &&
                pp_test_check(run, presents, "the child presents") && parent_presents(parent)) != 0;
    }
    pp_child_release(&child);
    return good;
}

static bool kill_presenting_children(struct parent *parent) {
    for (unsigned index = 0U; index < PRESENTING_CHILDREN; index++) {
        if (!kill_presenting_child(parent)) {
            return false;
        }
    }
    pp_test_line(parent->run, PROGRAM ": a child that presents was terminated three times");
    return true;
}

// Keeps the last frame, which the parent presented after the end of the last child, until the
// harness has read it out of the layer. The harness knows the start of the line and compares no
// line that starts so.
static bool hold_last_frame(const struct parent *parent) {
    (void)InterlockedExchange(&parent->presenter->hold, 1);
    pp_test_line(parent->run, "info: the last frame stays until the harness read the layer");
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(HOLD_MS);
    bool read = false;
    while (!read && pp_ticks_now() < end) {
        Sleep(HOLD_STEP_MS);
        read = GetFileAttributesA("C:\\paneport-tests\\read") != INVALID_FILE_ATTRIBUTES;
    }
    return pp_test_check(parent->run, read, "the harness read the layer");
}

static void run_kill(struct pp_test_run *run, unsigned count, bool harness) {
    struct parent parent = {
        .run = run,
        .harness = harness,
        .count = count,
        .random = RANDOM_SEED,
    };
    parent.presenter = presenter_start(run, harness);
    if (parent.presenter == NULL) {
        return;
    }
    const bool good =
        (parent_presents(&parent) && kill_drawing_child(&parent) && let_children_exit(&parent) &&
         kill_churning_children(&parent, STEP_CREATING, "creation") &&
         kill_churning_children(&parent, STEP_RELEASING, "release") &&
         kill_presenting_children(&parent) && (!harness || hold_last_frame(&parent))) != 0;
    if (presenter_stop(run, parent.presenter) && good) {
        pp_test_line(run, PROGRAM ": the parent presented after every end, and its calls stayed "
                                  "quick");
    }
}

// ---- main ----

// The number that text spells with one to three digits, or 0.
static unsigned parse_count(const char *text) {
    const size_t length = strlen(text);
    if (length == 0U || length > 3U) {
        return 0U;
    }
    unsigned value = 0U;
    for (size_t index = 0U; index < length; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return 0U;
        }
        value = (value * 10U) + (unsigned)(text[index] - '0');
    }
    return value;
}

struct child_role {
    const char *name;
    int (*run)(const struct pp_child_self *self);
};

int main(int argc, char **argv) {
    static const struct child_role k_child_roles[] = {
        {"draw-child", child_draw},
        {"exit-child", child_exit},
        {"churn-child", child_churn},
        {"present-child", child_present},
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
    const bool harness = (argc == 4 && strcmp(argv[3], "harness") == 0) != 0;
    unsigned count = 0U;
    if ((argc == 3 || harness) && strcmp(argv[1], "kill") == 0) {
        count = parse_count(argv[2]);
    }
    if (pp_test_check(&run, (count >= 1U && count <= COUNT_MAX) != 0,
                      "the arguments are kill, a count from 1 to 100, and maybe harness")) {
        run_kill(&run, count, harness);
    }
    return pp_test_finish(&run, 0);
}
