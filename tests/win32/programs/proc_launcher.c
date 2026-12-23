// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_launcher.exe, the program of the cases launcher_game_first, launcher_game_back,
// launcher_first_ends and their 32-bit forms (S8.4.5, docs/design/pseudo-processes.md sections
// 7.4, 7.5 and 10.2): a launcher that starts its game in the same session, under the helper policy.
// The game is proc_launcher_game.exe beside it, which may be built for the other architecture.
//
//   proc_launcher.exe game-first [harness]
//   proc_launcher.exe back [harness]
//   proc_launcher.exe launcher-first [harness]
//
// The launcher shows a window of one color. It tries to start a crash reporter and a program that
// the title's entry blocks, both copies of itself, and each must be refused. The name of the second
// copy has none of the words update, setup and install, for which Windows takes a program for an
// installer and asks the user for elevation. It starts a helper, another copy, which stays until
// the session ends. Then it makes a named pipe and a listener on the loopback address, starts the
// game and answers it while it pumps its messages (checks/launcher_scene.h).
//
//   game-first      the game ends first, and the launcher after it. The harness reads the game's
//                   picture while the game keeps it.
//   back            the same, but the harness reads the picture after the game's end, which must be
//                   the launcher's window again.
//   launcher-first  the launcher ends while the game runs, and the game goes on.
//
// The launcher prints before the game's start and after its end, and the game in between. In
// launcher-first the launcher prints its result before it lets the game go on.
//
// "harness" is for the cases: the windows then cover the monitor and take the focus, the helper is
// left to the session, and a window keeps its last frame until the harness made the file
// C:\paneport-tests\read. Without it, for a run by hand, the windows are small, none takes the
// focus, and the launcher ends its helper. The lines are the same but for those that start with
// "info: ". On Windows nothing refuses a start, so there the three checks of refusals fail, and no
// other.

#include "launcher_scene.h"

#include <stdlib.h>

#define PROGRAM "proc_launcher"

#define LAUNCHER_COLOR RGB(40, 160, 90)
#define TIMER_MS 10U
#define ACCEPT_STEP_US 100000L
// The connections that the listener takes: the wrong ticket, the right one, and no more.
#define CONNECTIONS_MAX 4U

enum order { GAME_FIRST, BACK, LAUNCHER_FIRST };

// What the thread that answers the game works with. The main thread fills the first members before
// it starts the thread, and reads the others once the thread has ended.
struct server {
    HANDLE pipe;
    HANDLE stop;
    HANDLE thread;
    SOCKET listener;
    uint32_t window;
    uint16_t port;
    uint32_t ticket;
    // The exit code that the launcher will end with when it ends before the game.
    uint32_t exit_code;
    struct pp_scene_counts *counts;
    bool granted;
    bool refused;
    bool draws;
};

struct launcher {
    struct pp_test_run *run;
    enum order order;
    bool harness;
    struct pp_scene_counts counts;
    HWND window;
    HANDLE tray;
    HANDLE game;
    // The checks that fail where no start is refused.
    unsigned not_refused;
    struct server server;
};

// ---- the thread that answers the game ----

// Waits until the listener has a connection, within the step's bound and until the stop event.
static bool wait_for_connection(const struct server *server) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_SCENE_STEP_BOUND_MS);
    while (pp_ticks_now() < end && WaitForSingleObject(server->stop, 0U) == WAIT_TIMEOUT) {
        fd_set readable;
        FD_ZERO(&readable);
        FD_SET(server->listener, &readable);
        const struct timeval step = {0, ACCEPT_STEP_US};
        if (select(0, &readable, NULL, NULL, &step) == 1) {
            return true;
        }
    }
    return false;
}

// Takes connections until one hands in the right ticket.
static bool grant_ticket(struct server *server) {
    for (unsigned index = 0U; index < CONNECTIONS_MAX && !server->granted; index++) {
        if (!wait_for_connection(server)) {
            return false;
        }
        const SOCKET caller = accept(server->listener, NULL, NULL);
        if (caller == INVALID_SOCKET) {
            return false;
        }
        uint32_t ticket = 0U;
        if (pp_scene_socket_bound(caller) && pp_scene_socket_transfer(caller, &ticket, false)) {
            const bool right = ticket == server->ticket;
            uint32_t verdict = right ? PP_SCENE_GO : PP_SCENE_NO;
            if (pp_scene_socket_transfer(caller, &verdict, true)) {
                server->granted = right;
                server->refused = (server->refused || !right) != 0;
            }
        }
        (void)closesocket(caller);
    }
    return server->granted;
}

// Fills the answer to a request. Returns false for one that the launcher does not know.
static bool answer_request(const struct server *server, struct pp_scene_message *message) {
    if (message->kind == PP_SCENE_PING) {
        message->value = pp_scene_answer(message->value);
        message->counter = (uint32_t)server->counts->timers;
        message->flags = server->counts->lost != 0 ? PP_SCENE_LOST : 0U;
        return true;
    }
    if (message->kind == PP_SCENE_DRAWS) {
        message->value = server->exit_code;
        return true;
    }
    return false;
}

// The pipe and then the port of the launcher: the ticket, and the answers until the game closes the
// pipe or, when the launcher ends first, until the game says that it draws.
static void serve_game(struct server *server) {
    OVERLAPPED operation = {.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL)};
    if (operation.hEvent == NULL) {
        return;
    }
    const BOOL started = ConnectNamedPipe(server->pipe, &operation);
    DWORD done = 0U;
    const bool connected =
        ((started == FALSE && GetLastError() == ERROR_PIPE_CONNECTED) ||
         pp_scene_finish(server->pipe, &operation, started, server->stop, &done)) != 0;
    (void)CloseHandle(operation.hEvent);
    struct pp_scene_message message;
    if (!connected || !pp_scene_transfer(server->pipe, &message, false, server->stop) ||
        message.kind != PP_SCENE_TICKET) {
        return;
    }
    message.value = server->ticket;
    message.counter = server->port;
    message.window = server->window;
    if (!pp_scene_transfer(server->pipe, &message, true, server->stop) || !grant_ticket(server)) {
        return;
    }
    while (!server->draws && pp_scene_transfer(server->pipe, &message, false, server->stop) &&
           answer_request(server, &message)) {
        const bool draws = message.kind == PP_SCENE_DRAWS;
        if (!pp_scene_transfer(server->pipe, &message, true, server->stop)) {
            return;
        }
        server->draws = draws;
    }
}

static void close_server(struct server *server) {
    if (server->pipe != INVALID_HANDLE_VALUE) {
        (void)DisconnectNamedPipe(server->pipe);
        (void)CloseHandle(server->pipe);
        server->pipe = INVALID_HANDLE_VALUE;
    }
    if (server->listener != INVALID_SOCKET) {
        (void)closesocket(server->listener);
        server->listener = INVALID_SOCKET;
    }
}

static DWORD WINAPI server_thread(LPVOID parameter) {
    struct server *server = parameter;
    serve_game(server);
    if (server->draws) {
        // The game has the answer before the pipe goes.
        (void)FlushFileBuffers(server->pipe);
    }
    close_server(server);
    return 0U;
}

// Makes the pipe and the listener on a port that the system picks, and starts the thread.
static bool start_server(struct launcher *launcher) {
    struct server *server = &launcher->server;
    wchar_t name[PP_SCENE_NAME_MAX];
    if (!pp_scene_name(name, PP_SCENE_PIPE_FORMAT, GetCurrentProcessId())) {
        return false;
    }
    server->pipe = CreateNamedPipeW(name, PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED,
                                    PIPE_TYPE_BYTE | PIPE_WAIT, 1U, 4096U, 4096U, 0U, NULL);
    server->listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    struct sockaddr_in address = pp_scene_address(0U);
    int size = (int)sizeof address;
    if (server->pipe == INVALID_HANDLE_VALUE || server->listener == INVALID_SOCKET ||
        bind(server->listener, (const struct sockaddr *)&address, size) != 0 ||
        listen(server->listener, 2) != 0 ||
        getsockname(server->listener, (struct sockaddr *)&address, &size) != 0) {
        return false;
    }
    server->port = ntohs(address.sin_port);
    const uint64_t seed = (uint64_t)pp_ticks_now() ^ ((uint64_t)GetCurrentProcessId() << 32U);
    server->ticket = (uint32_t)((seed * 0x9E3779B97F4A7C15ULL) >> 32U);
    server->window = (uint32_t)(uintptr_t)launcher->window;
    server->counts = &launcher->counts;
    server->stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (server->stop == NULL) {
        return false;
    }
    server->thread = CreateThread(NULL, 0U, server_thread, server, 0U, NULL);
    return server->thread != NULL;
}

// Ends the thread. Returns whether the thread has left, so that its members may be read.
static bool stop_server(struct server *server) {
    if (server->thread == NULL) {
        close_server(server);
        return true;
    }
    // A thread whose game has gone ends by itself, and the event ends one that still waits.
    if (WaitForSingleObject(server->thread, PP_SCENE_STEP_MS * 50U) == WAIT_TIMEOUT) {
        (void)SetEvent(server->stop);
    }
    return WaitForSingleObject(server->thread, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0;
}

// ---- the programs beside the launcher ----

static bool refuse_programs(struct launcher *launcher) {
    struct pp_test_run *run = launcher->run;
    const unsigned before = run->failures;
    const bool reporter =
        pp_scene_refused(run, L"crashpad_handler.exe", "a crash reporter of its own");
    const bool blocked =
        pp_scene_refused(run, L"launcher_blocked.exe", "a program that the title's entry blocks");
    launcher->not_refused = run->failures - before;
    return (reporter && blocked) != 0;
}

// Starts the helper and waits until it runs.
static bool start_helper(struct launcher *launcher) {
    struct pp_test_run *run = launcher->run;
    wchar_t name[PP_SCENE_NAME_MAX];
    wchar_t arguments[PP_SCENE_NAME_MAX];
    if (!pp_scene_name(name, PP_SCENE_TRAY_FORMAT, GetCurrentProcessId()) ||
        _snwprintf(arguments, PP_SCENE_NAME_MAX, L"stay %lu",
                   (unsigned long)GetCurrentProcessId()) <= 0) {
        return false;
    }
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, name);
    if (!pp_test_check(run, event != NULL, "the helper's event is made")) {
        return false;
    }
    const DWORD error = pp_scene_start_copy(run, L"launcher_tray.exe", arguments, &launcher->tray);
    bool runs = pp_test_check(run, error == ERROR_SUCCESS, "the helper starts");
    if (runs) {
        runs =
            pp_test_check(run, WaitForSingleObject(event, PP_SCENE_STEP_BOUND_MS) == WAIT_OBJECT_0,
                          "the helper runs");
    }
    (void)CloseHandle(event);
    if (runs) {
        pp_test_line(run, PROGRAM ": a helper runs");
    }
    return runs;
}

// Ends the helper of a run by hand. In a session the helper is left, which ends it itself.
static void end_helper(struct launcher *launcher) {
    if (launcher->tray == NULL) {
        return;
    }
    if (!launcher->harness) {
        (void)TerminateProcess(launcher->tray, 0U);
        (void)pp_test_check(launcher->run,
                            WaitForSingleObject(launcher->tray, PP_CHILD_END_BOUND_MS) ==
                                WAIT_OBJECT_0,
                            "the helper ends");
    }
    (void)CloseHandle(launcher->tray);
    launcher->tray = NULL;
}

// ---- the game ----

// Makes the standard handle inheritable if it is a handle at all, and returns it.
static HANDLE inheritable(DWORD which) {
    HANDLE handle = GetStdHandle(which);
    if (handle == NULL || handle == INVALID_HANDLE_VALUE) {
        return NULL;
    }
    (void)SetHandleInformation(handle, HANDLE_FLAG_INHERIT, HANDLE_FLAG_INHERIT);
    return handle;
}

// Starts the game from the launcher's folder, with its standard handles.
static bool start_game(struct launcher *launcher, const char *order) {
    wchar_t self[PP_SCENE_PATH_MAX];
    wchar_t path[PP_SCENE_PATH_MAX];
    wchar_t command[PP_SCENE_COMMAND_MAX];
    if (!pp_scene_self(self) || !pp_scene_beside(path, self, L"proc_launcher_game.exe") ||
        _snwprintf(command, PP_SCENE_COMMAND_MAX, L"\"%ls\" %hs %lu %hs", path, order,
                   (unsigned long)GetCurrentProcessId(), launcher->harness ? "harness" : "") <= 0) {
        return false;
    }
    command[PP_SCENE_COMMAND_MAX - 1U] = L'\0';
    STARTUPINFOW startup = {.cb = sizeof startup, .dwFlags = STARTF_USESTDHANDLES};
    startup.hStdInput = inheritable(STD_INPUT_HANDLE);
    startup.hStdOutput = inheritable(STD_OUTPUT_HANDLE);
    startup.hStdError = inheritable(STD_ERROR_HANDLE);
    PROCESS_INFORMATION information;
    memset(&information, 0, sizeof information);
    if (CreateProcessW(path, command, NULL, NULL, TRUE, 0U, NULL, NULL, &startup, &information) ==
        FALSE) {
        pp_test_line(launcher->run, PROGRAM ": the start of the game failed with %lu",
                     (unsigned long)GetLastError());
        return false;
    }
    (void)CloseHandle(information.hThread);
    launcher->game = information.hProcess;
    return true;
}

// Pumps until the game has ended, or, when the launcher ends first, until the thread has ended
// because the game draws.
static bool wait_for_game(struct launcher *launcher) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_LIFE_MS);
    while (pp_ticks_now() < end) {
        pp_scene_pump_for_a_step();
        if (WaitForSingleObject(launcher->game, 0U) == WAIT_OBJECT_0) {
            return true;
        }
        if (launcher->order == LAUNCHER_FIRST &&
            WaitForSingleObject(launcher->server.thread, 0U) == WAIT_OBJECT_0 &&
            launcher->server.draws) {
            return true;
        }
    }
    return pp_test_check(launcher->run, false, "the game ends or draws in time");
}

// Waits until the launcher's window is in front again and is painted.
static bool window_comes_back(struct launcher *launcher) {
    if (launcher->harness) {
        const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
        while (!pp_scene_is_in_front(launcher->window) && pp_ticks_now() < end) {
            pp_scene_pump_for_a_step();
        }
        if (!pp_test_check(launcher->run, pp_scene_is_in_front(launcher->window),
                           "the launcher's window has the focus again")) {
            return false;
        }
    }
    const LONG painted = launcher->counts.paints;
    (void)InvalidateRect(launcher->window, NULL, TRUE);
    (void)UpdateWindow(launcher->window);
    pp_scene_pump();
    return pp_test_check(launcher->run, launcher->counts.paints > painted,
                         "the launcher's window is painted");
}

// After the game's end: its exit code, and the launcher's window.
static bool finish_after_game(struct launcher *launcher) {
    struct pp_test_run *run = launcher->run;
    DWORD code = 0U;
    const bool ran = (WaitForSingleObject(launcher->game, 0U) == WAIT_OBJECT_0 &&
                      GetExitCodeProcess(launcher->game, &code) != FALSE &&
                      (code == PP_SCENE_GAME_EXIT || code == PP_SCENE_GAME_EXIT_NOT_REFUSED)) != 0;
    if (!pp_test_check(run, ran, "the game ends with its own code")) {
        pp_test_line(run, PROGRAM ": the game's exit code was %lu", (unsigned long)code);
        return false;
    }
    pp_test_line(run, PROGRAM ": the game ended with its own code");
    if (!window_comes_back(launcher)) {
        return false;
    }
    pp_test_line(run, PROGRAM ": the window came back after the game");
    return (launcher->order != BACK || !launcher->harness || pp_scene_hold(run)) != 0;
}

// From the game's start to the launcher's last line but the result.
static bool run_game(struct launcher *launcher, const char *order) {
    struct pp_test_run *run = launcher->run;
    // Only an unrefused program may have failed a check so far.
    launcher->server.exit_code =
        run->failures == launcher->not_refused && run->failures != 0U ? 1U : 0U;
    if (!pp_test_check(run, start_server(launcher), "the pipe and the port are made")) {
        return false;
    }
    pp_test_line(run, PROGRAM ": the game starts");
    (void)InterlockedExchange(&launcher->counts.lost, 0);
    if (!pp_test_check(run, start_game(launcher, order), "the game starts") ||
        !wait_for_game(launcher) ||
        !pp_test_check(run, stop_server(&launcher->server), "the pipe's thread ends")) {
        return false;
    }
    if (!pp_test_check(run, (launcher->server.granted && launcher->server.refused) != 0,
                       "the port refused a wrong ticket and took the right one")) {
        return false;
    }
    if (launcher->order != LAUNCHER_FIRST) {
        return finish_after_game(launcher);
    }
    if (!pp_test_check(run,
                       (launcher->server.draws &&
                        WaitForSingleObject(launcher->game, 0U) == WAIT_TIMEOUT) != 0,
                       "the game still runs when the launcher ends")) {
        return false;
    }
    pp_test_line(run, PROGRAM ": the launcher ends before the game");
    return true;
}

static bool show_window(struct launcher *launcher) {
    const struct pp_scene_look look = {LAUNCHER_COLOR, 24, launcher->harness};
    launcher->window = pp_scene_open_window(&look, &launcher->counts);
    return (pp_test_check(launcher->run, launcher->window != NULL, "the launcher's window opens") &&
            pp_test_check(launcher->run,
                          (!launcher->harness || pp_scene_take_focus(launcher->window)) != 0,
                          "the launcher's window gets the focus") &&
            pp_test_check(launcher->run,
                          (SetTimer(launcher->window, 1U, TIMER_MS, NULL) != 0U &&
                           launcher->counts.paints > 0) != 0,
                          "the launcher's window is painted and has its timer")) != 0;
}

static void run_launcher(struct launcher *launcher, const char *order) {
    WSADATA data;
    if (!pp_test_check(launcher->run, WSAStartup(MAKEWORD(2, 2), &data) == 0, "Winsock starts")) {
        return;
    }
    if (show_window(launcher)) {
        (void)refuse_programs(launcher);
        (void)(start_helper(launcher) && run_game(launcher, order));
    }
    // A failed run leaves the thread to the process's end.
    if (launcher->server.thread == NULL) {
        close_server(&launcher->server);
    } else {
        (void)stop_server(&launcher->server);
        (void)CloseHandle(launcher->server.thread);
    }
    end_helper(launcher);
    if (launcher->window != NULL) {
        (void)DestroyWindow(launcher->window);
    }
    (void)WSACleanup();
}

// The helper's part: says that it runs, and stays longer than a case may take.
static int stay(const char *launcher) {
    wchar_t name[PP_SCENE_NAME_MAX];
    if (!pp_scene_name(name, PP_SCENE_TRAY_FORMAT, (DWORD)strtoul(launcher, NULL, 10))) {
        return PP_TEST_EXIT_FAILURE;
    }
    HANDLE event = OpenEventW(EVENT_MODIFY_STATE, FALSE, name);
    if (event == NULL || SetEvent(event) == FALSE) {
        return PP_TEST_EXIT_FAILURE;
    }
    Sleep(PP_SCENE_STAY_MS);
    return 0;
}

int main(int argc, char **argv) {
    static const char *const k_orders[] = {"game-first", "back", "launcher-first"};
    if (argc == 2 && strcmp(argv[1], "exit") == 0) {
        return PP_SCENE_COPY_EXIT;
    }
    if (argc == 3 && strcmp(argv[1], "stay") == 0) {
        return stay(argv[2]);
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    struct launcher launcher;
    memset(&launcher, 0, sizeof launcher);
    launcher.run = &run;
    launcher.harness = (argc == 3 && strcmp(argv[2], "harness") == 0) != 0;
    launcher.server.pipe = INVALID_HANDLE_VALUE;
    launcher.server.listener = INVALID_SOCKET;
    bool found = false;
    for (size_t index = 0U; index < sizeof k_orders / sizeof k_orders[0]; index++) {
        if ((argc == 2 || launcher.harness) && strcmp(argv[1], k_orders[index]) == 0) {
            found = true;
            launcher.order = (enum order)index;
        }
    }
    if (pp_test_check(&run, found,
                      "the arguments are game-first, back or launcher-first, and maybe harness")) {
        run_launcher(&launcher, argv[1]);
    }
    return pp_test_finish(&run, 0);
}
