// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_launcher_game.exe, the game of proc_launcher.exe (S8.4.5), which starts it from its own
// folder; nothing else does.
//
//   proc_launcher_game.exe <order> <launcher's process id> [harness]
//
// Before it makes anything it connects to the launcher's pipe, gets a ticket and a port, and hands
// the ticket in at the port (checks/launcher_scene.h). It tries to start a crash reporter of its
// own, a copy of itself, which must be refused. Then it shows a window in front of the launcher's,
// draws a color of its own with a Direct3D 11 device and a flip-model swap chain, reads each frame
// back and presents it, and asks the launcher over the pipe while it does.
//
// In the order game-first it keeps its last frame for the harness and ends; in back it ends at
// once; in launcher-first it tells the launcher that it draws, waits for the launcher's end, draws
// on, and keeps its last frame. Its exit code says whether it did all it should
// (PP_SCENE_GAME_EXIT, PP_SCENE_GAME_EXIT_NOT_REFUSED).

#define COBJMACROS

#include "launcher_scene.h"

#include <stdlib.h>

#include <d3d11.h>

#define PROGRAM "proc_launcher_game"

#define GAME_COLOR_RED 60U
#define GAME_COLOR_GREEN 90U
#define GAME_COLOR_BLUE 210U

// The frames that are drawn beside the launcher, after how many of them the game asks it, and the
// frames after the launcher's end.
#define FRAMES 150U
#define PING_FRAMES 6U
#define FRAMES_AFTER 60U
#define OCCLUDED_MS 4U

struct game {
    struct pp_test_run *run;
    bool harness;
    DWORD launcher_pid;
    HANDLE launcher;
    HANDLE pipe;
    HWND launcher_window;
    HWND window;
    struct pp_scene_counts counts;
    // The launcher's answers: how often its timer had fired, at the first and at the last one, and
    // whether its window had lost the activation.
    uint32_t pings;
    uint32_t first_ticks;
    uint32_t last_ticks;
    bool lost;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    ID3D11Texture2D *image;
    ID3D11RenderTargetView *target;
    ID3D11Texture2D *staging;
};

// ---- the launcher ----

static bool ask(struct game *game, struct pp_scene_message *message) {
    return (pp_scene_transfer(game->pipe, message, true, NULL) &&
            pp_scene_transfer(game->pipe, message, false, NULL)) != 0;
}

// Asks the launcher a number that no other ping of the run asked.
static bool ping(struct game *game) {
    const uint32_t number = ++game->pings;
    struct pp_scene_message message = {.kind = PP_SCENE_PING, .value = number};
    if (!ask(game, &message) || message.value != pp_scene_answer(number)) {
        return pp_test_check(game->run, false, "the launcher answers a ping");
    }
    if (number == 1U) {
        game->first_ticks = message.counter;
    }
    game->last_ticks = message.counter;
    game->lost = (message.flags & PP_SCENE_LOST) != 0U;
    return true;
}

// Hands a ticket in at the port and returns whether the port said go; *answered tells whether it
// said anything.
static bool hand_in(uint16_t port, uint32_t ticket, bool *answered) {
    *answered = false;
    const SOCKET connection = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (connection == INVALID_SOCKET) {
        return false;
    }
    const struct sockaddr_in address = pp_scene_address(port);
    uint32_t verdict = PP_SCENE_NO;
    if (pp_scene_socket_bound(connection) &&
        connect(connection, (const struct sockaddr *)&address, (int)sizeof address) == 0 &&
        pp_scene_socket_transfer(connection, &ticket, true)) {
        *answered = pp_scene_socket_transfer(connection, &verdict, false);
    }
    (void)closesocket(connection);
    return (*answered && verdict == PP_SCENE_GO) != 0;
}

// Connects to the launcher's pipe, gets the ticket and the port, and hands the ticket in.
static bool sign_in(struct game *game) {
    struct pp_test_run *run = game->run;
    wchar_t name[PP_SCENE_NAME_MAX];
    if (!pp_scene_name(name, PP_SCENE_PIPE_FORMAT, game->launcher_pid)) {
        return false;
    }
    game->pipe = CreateFileW(name, GENERIC_READ | GENERIC_WRITE, 0U, NULL, OPEN_EXISTING,
                             FILE_FLAG_OVERLAPPED, NULL);
    if (!pp_test_check(run, game->pipe != INVALID_HANDLE_VALUE, "the launcher's pipe opens")) {
        return false;
    }
    struct pp_scene_message message = {.kind = PP_SCENE_TICKET};
    if (!pp_test_check(run, ask(game, &message), "the launcher gives a ticket")) {
        return false;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the handle as a number.
    game->launcher_window = (HWND)(uintptr_t)message.window;
    const uint16_t port = (uint16_t)message.counter;
    bool answered = false;
    const bool wrong = hand_in(port, ~message.value, &answered);
    if (!pp_test_check(run, (answered && !wrong) != 0, "the port refuses a wrong ticket")) {
        return false;
    }
    if (!pp_test_check(run, hand_in(port, message.value, &answered), "the port takes the ticket")) {
        return false;
    }
    pp_test_line(run, PROGRAM ": the launcher's ticket opened its port, and a wrong one did not");
    return true;
}

// ---- Direct3D ----

static bool create_device(struct game *game) {
    const D3D_FEATURE_LEVEL level = D3D_FEATURE_LEVEL_11_0;
    // A size of 0 takes the window's.
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Format = DXGI_FORMAT_B8G8R8A8_UNORM},
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 2U,
        .OutputWindow = game->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    return (SUCCEEDED(D3D11CreateDeviceAndSwapChain(
                NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, &level, 1U, D3D11_SDK_VERSION,
                &description, &game->swap_chain, &game->device, NULL, &game->context)) &&
            SUCCEEDED(IDXGISwapChain_GetBuffer(game->swap_chain, 0U, &IID_ID3D11Texture2D,
                                               (void **)&game->image))) != 0;
}

// Makes the view that fills the image and the texture of one pixel that takes a pixel of it.
static bool create_target(struct game *game) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 1U,
        .Height = 1U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    return (SUCCEEDED(ID3D11Device_CreateRenderTargetView(
                game->device, (ID3D11Resource *)game->image, NULL, &game->target)) &&
            SUCCEEDED(ID3D11Device_CreateTexture2D(game->device, &description, NULL,
                                                   &game->staging))) != 0;
}

// Fills the image, reads a pixel of it back, and presents it.
static bool draw_frame(const struct game *game) {
    const FLOAT color[4] = {
        (FLOAT)GAME_COLOR_RED / 255.0F,
        (FLOAT)GAME_COLOR_GREEN / 255.0F,
        (FLOAT)GAME_COLOR_BLUE / 255.0F,
        1.0F,
    };
    const D3D11_BOX pixel = {0U, 0U, 0U, 1U, 1U, 1U};
    ID3D11Resource *staging = (ID3D11Resource *)game->staging;
    ID3D11DeviceContext_ClearRenderTargetView(game->context, game->target, color);
    ID3D11DeviceContext_CopySubresourceRegion(game->context, staging, 0U, 0U, 0U, 0U,
                                              (ID3D11Resource *)game->image, 0U, &pixel);
    D3D11_MAPPED_SUBRESOURCE mapped;
    if (FAILED(ID3D11DeviceContext_Map(game->context, staging, 0U, D3D11_MAP_READ, 0U, &mapped))) {
        return false;
    }
    // The format's order in memory is blue, green, red.
    static const unsigned char k_wanted[3] = {GAME_COLOR_BLUE, GAME_COLOR_GREEN, GAME_COLOR_RED};
    const bool same = memcmp(mapped.pData, k_wanted, sizeof k_wanted) == 0;
    ID3D11DeviceContext_Unmap(game->context, staging, 0U);
    const HRESULT result = IDXGISwapChain_Present(game->swap_chain, 1U, 0U);
    if (result == DXGI_STATUS_OCCLUDED) {
        // Nothing shows the window, so the present did not wait for the display.
        Sleep(OCCLUDED_MS);
    }
    pp_scene_pump();
    return (same && SUCCEEDED(result)) != 0;
}

static void release_object(void *object) {
    if (object != NULL) {
        IUnknown *unknown = object;
        (void)IUnknown_Release(unknown);
    }
}

static void release_device(struct game *game) {
    release_object(game->staging);
    release_object(game->target);
    release_object(game->image);
    release_object(game->swap_chain);
    release_object(game->context);
    release_object(game->device);
}

// ---- the game ----

static bool show(struct game *game) {
    struct pp_test_run *run = game->run;
    const struct pp_scene_look look = {
        RGB(GAME_COLOR_RED, GAME_COLOR_GREEN, GAME_COLOR_BLUE),
        200,
        game->harness,
    };
    game->window = pp_scene_open_window(&look, &game->counts);
    return (pp_test_check(run, game->window != NULL, "the game's window opens") &&
            pp_test_check(run, (!game->harness || pp_scene_take_focus(game->window)) != 0,
                          "the game's window gets the focus") &&
            pp_test_check(run, (create_device(game) && create_target(game)) != 0,
                          "the device and its swap chain are made")) != 0;
}

// Whether the game's window lies above the launcher's.
static bool is_above(const struct game *game) {
    for (HWND window = GetTopWindow(NULL); window != NULL;
         window = GetWindow(window, GW_HWNDNEXT)) {
        if (window == game->window) {
            return true;
        }
        if (window == game->launcher_window) {
            return false;
        }
    }
    return false;
}

// Draws the frames beside the launcher, and asks it while it draws. It goes on asking until the
// launcher's timer has moved and, in a session, until its window has lost the activation.
static bool run_beside(struct game *game) {
    struct pp_test_run *run = game->run;
    for (unsigned frame = 0U; frame < FRAMES; frame++) {
        if (!pp_test_check(run, draw_frame(game), "a frame is drawn, read back and presented") ||
            (frame % PING_FRAMES == 0U && !ping(game))) {
            return false;
        }
    }
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
    while ((game->last_ticks == game->first_ticks || (game->harness && !game->lost)) &&
           pp_ticks_now() < end) {
        pp_scene_pump_for_a_step();
        if (!ping(game)) {
            return false;
        }
    }
    if (!pp_test_check(run, game->last_ticks != game->first_ticks,
                       "the launcher pumps its messages while the game draws") ||
        (game->harness &&
         !(pp_test_check(run, game->lost, "the launcher's window lost the activation") &&
           pp_test_check(run, is_above(game), "the game's window is above the launcher's") &&
           pp_test_check(run, GetForegroundWindow() == game->window,
                         "the game's window is the foreground window")))) {
        return false;
    }
    pp_test_line(run, PROGRAM ": drew in front of the launcher, which answered all along");
    return true;
}

// Tells the launcher that the game draws, waits for its end, and draws on.
static bool outlive_launcher(struct game *game) {
    struct pp_test_run *run = game->run;
    struct pp_scene_message message = {.kind = PP_SCENE_DRAWS};
    if (!pp_test_check(run, ask(game, &message), "the launcher hears that the game draws")) {
        return false;
    }
    const uint32_t expected = message.value;
    DWORD code = 0U;
    if (!pp_test_check(
            run,
            (WaitForSingleObject(game->launcher, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0 &&
             GetExitCodeProcess(game->launcher, &code) != FALSE && code == expected) != 0,
            "the launcher ends with its exit code")) {
        pp_test_line(run, PROGRAM ": the launcher's exit code was %lu", (unsigned long)code);
        return false;
    }
    for (unsigned frame = 0U; frame < FRAMES_AFTER; frame++) {
        if (!pp_test_check(run, draw_frame(game), "a frame is drawn after the launcher's end")) {
            return false;
        }
    }
    if (game->harness && !pp_scene_hold(run)) {
        return false;
    }
    pp_test_line(run, PROGRAM ": went on after the launcher ended");
    return true;
}

static void close_game(struct game *game) {
    release_device(game);
    if (game->window != NULL) {
        (void)DestroyWindow(game->window);
    }
    if (game->pipe != INVALID_HANDLE_VALUE) {
        (void)CloseHandle(game->pipe);
    }
    if (game->launcher != NULL) {
        (void)CloseHandle(game->launcher);
    }
}

// Returns how many checks failed only because a start was not refused.
static unsigned play(struct game *game, bool launcher_first, bool hold) {
    struct pp_test_run *run = game->run;
    game->launcher =
        OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, game->launcher_pid);
    if (!pp_test_check(run, game->launcher != NULL, "the launcher is opened") || !sign_in(game)) {
        return 0U;
    }
    const unsigned before = run->failures;
    (void)pp_scene_refused(run, L"UnityCrashHandler64.exe", "a crash reporter of its own");
    const unsigned not_refused = run->failures - before;
    if (show(game) && run_beside(game)) {
        if (launcher_first) {
            (void)outlive_launcher(game);
        } else if (hold && game->harness) {
            (void)pp_scene_hold(run);
        }
    }
    return not_refused;
}

int main(int argc, char **argv) {
    if (argc == 2 && strcmp(argv[1], "exit") == 0) {
        return PP_SCENE_COPY_EXIT;
    }
    struct pp_test_run run = {PROGRAM, 0U, false};
    struct game game;
    memset(&game, 0, sizeof game);
    game.run = &run;
    game.pipe = INVALID_HANDLE_VALUE;
    game.harness = (argc == 4 && strcmp(argv[3], "harness") == 0) != 0;
    game.launcher_pid = argc >= 3 ? (DWORD)strtoul(argv[2], NULL, 10) : 0U;
    if (!pp_test_check(&run, ((argc == 3 || game.harness) && game.launcher_pid != 0U) != 0,
                       "the launcher's arguments are there")) {
        return pp_test_finish(&run, 0);
    }
    const bool launcher_first = strcmp(argv[1], "launcher-first") == 0;
    WSADATA data;
    unsigned not_refused = 0U;
    if (pp_test_check(&run, WSAStartup(MAKEWORD(2, 2), &data) == 0, "Winsock starts")) {
        not_refused = play(&game, launcher_first, strcmp(argv[1], "game-first") == 0);
        close_game(&game);
        (void)WSACleanup();
    }
    // The launcher reads the exit code, unless it has ended: then the game prints the result.
    if (launcher_first) {
        return pp_test_finish(&run, (int)PP_SCENE_GAME_EXIT);
    }
    if (run.failures > not_refused || run.output_failed) {
        return PP_TEST_EXIT_FAILURE;
    }
    return (int)(not_refused == 0U ? PP_SCENE_GAME_EXIT : PP_SCENE_GAME_EXIT_NOT_REFUSED);
}
