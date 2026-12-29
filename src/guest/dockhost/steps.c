// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "steps.h"

#include <stdbool.h>

#include "arguments.h"
#include "client_port.h"
#include "library.h"
#include "payload.h"
#include "watch.h"

// The pause between two rounds of callbacks, in milliseconds.
#define ROUND_PAUSE 10U

const struct dock_limits dock_product_limits = {
    .library = 60U * 1000U,
    .sign_in = 90U * 1000U,
    .license = 90U * 1000U,
    .prepare = 10U * 60U * 1000U,
    .launch = 180U * 1000U,
    .sign_off = 4U * 1000U,
    .try_round = 60U * 1000U,
    .try_end = 10U * 1000U,
    .second_round = 5U * 60U * 1000U,
    .settle = 10U * 1000U,
    .licenses = 30U * 1000U,
    .sign_off_try = 30U * 1000U,
    .try_wait = 5U * 1000U,
};

struct run {
    const struct dock_host *host;
    struct dock_token *token;
    struct dock_arguments arguments;
    struct dock_watch watch;
    struct dock_library library;
    struct dock_client client;
    // The texts in the token's buffer.
    struct dock_sign_in texts;
    // Whether there is a client object, so that it has to be shut down.
    bool opened;
    // Whether the library took the token, so that a sign-off is due.
    bool signed_in;
};

// A question of a step that is asked until the library has an answer.
typedef enum dock_answer (*question)(struct run *run);

static const struct dock_client_port *port_of(const struct run *run) {
    return run->library.record->port;
}

static void begin(const struct run *run, const char *name) {
    if (run->host->observer != NULL) {
        run->host->observer->step(name);
    }
}

// The exit code of an answer. The library's word is taken as it is; an answer that the port does
// not know is a fault of ours.
static enum dock_exit judge(enum dock_answer answer, enum dock_exit refused) {
    switch (answer) {
    case DOCK_ANSWER_YES:
        return DOCK_EXIT_OK;
    case DOCK_ANSWER_NO:
        return refused;
    case DOCK_ANSWER_IN_USE:
        return DOCK_EXIT_IN_USE;
    case DOCK_ANSWER_PENDING:
    default:
        return DOCK_EXIT_INTERNAL;
    }
}

// Serves the callbacks and asks until the library has answered or the session ends. The watch ends
// the process when that takes too long.
static enum dock_exit wait_for_answer(struct run *run, question ask, enum dock_exit refused) {
    // The request before may have taken long.
    bool ends = dock_watch_pause(&run->watch, 0U);
    while (!ends) {
        port_of(run)->pump(&run->client);
        const enum dock_answer answer = ask(run);
        if (answer != DOCK_ANSWER_PENDING) {
            return judge(answer, refused);
        }
        ends = dock_watch_pause(&run->watch, ROUND_PAUSE);
    }
    return DOCK_EXIT_OK;
}

static enum dock_answer ask_sign_in(struct run *run) {
    return port_of(run)->sign_in_answer(&run->client);
}

static enum dock_answer ask_license(struct run *run) {
    return port_of(run)->license(&run->client, run->arguments.app);
}

static enum dock_answer ask_prepare(struct run *run) {
    return port_of(run)->prepare(&run->client, run->arguments.app);
}

// The launch has succeeded once a process of the title runs, or ran and has ended already.
static enum dock_answer ask_launch(struct run *run) {
    switch (port_of(run)->running(&run->client, run->arguments.app)) {
    case DOCK_TITLE_AWAITED:
        return DOCK_ANSWER_PENDING;
    case DOCK_TITLE_RUNS:
    case DOCK_TITLE_ENDED:
        return DOCK_ANSWER_YES;
    case DOCK_TITLE_REFUSED:
    default:
        return DOCK_ANSWER_NO;
    }
}

static enum dock_exit take_token(struct run *run) {
    begin(run, "token");
    switch (run->host->take_token(run->token)) {
    case DOCK_TOKEN_TAKEN:
        // The app made the payload, so a damaged one is a fault of ours, as a broken way is.
        return dock_payload_read(run->token, &run->texts) ? DOCK_EXIT_OK : DOCK_EXIT_INTERNAL;
    case DOCK_TOKEN_NONE:
        return DOCK_EXIT_NO_TOKEN;
    case DOCK_TOKEN_FAILED:
    default:
        return DOCK_EXIT_INTERNAL;
    }
}

// Whether a port has every function that the steps call. The candidate of the mode --try has not,
// so it can never serve a session, not even when somebody puts it into the table.
static bool is_whole(const struct dock_client_port *port) {
    if (port->bind == NULL || port->open == NULL || port->sign_in == NULL ||
        port->sign_in_answer == NULL || port->license == NULL || port->prepare == NULL) {
        return false;
    }
    if (port->launch == NULL || port->running == NULL || port->pump == NULL ||
        port->sign_off == NULL || port->close == NULL) {
        return false;
    }
    return true;
}

static enum dock_exit open_library(struct run *run) {
    begin(run, "library");
    const struct dock_record_table *table = run->host->records;
    for (size_t index = 0; index < table->count; index++) {
        if (!is_whole(table->records[index].port)) {
            return DOCK_EXIT_INTERNAL;
        }
    }
    dock_watch_arm(&run->watch, run->host->limits->library, DOCK_EXIT_CLIENT_LOAD_TIMEOUT);
    const enum dock_exit code =
        dock_library_open(run->arguments.client_folder, table, &run->library);
    if (code != DOCK_EXIT_OK) {
        return code;
    }
    if (dock_watch_pause(&run->watch, 0U)) {
        return DOCK_EXIT_OK;
    }
    run->client.library = run->library.module;
    if (!port_of(run)->bind(&run->client)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    if (!port_of(run)->open(&run->client)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    run->opened = true;
    return DOCK_EXIT_OK;
}

static enum dock_exit sign_in(struct run *run) {
    begin(run, "sign-in");
    dock_watch_arm(&run->watch, run->host->limits->sign_in, DOCK_EXIT_SIGN_IN_TIMEOUT);
    const enum dock_answer taken =
        port_of(run)->sign_in(&run->client, run->texts.name, run->texts.token);
    // The library has its own copy of both now, or wants none.
    dock_token_wipe(run->token);
    if (taken != DOCK_ANSWER_PENDING && taken != DOCK_ANSWER_YES) {
        return judge(taken, DOCK_EXIT_SIGN_IN);
    }
    run->signed_in = true;
    return wait_for_answer(run, ask_sign_in, DOCK_EXIT_SIGN_IN);
}

static enum dock_exit check_license(struct run *run) {
    begin(run, "license");
    dock_watch_arm(&run->watch, run->host->limits->license, DOCK_EXIT_LICENSE_TIMEOUT);
    return wait_for_answer(run, ask_license, DOCK_EXIT_NO_LICENSE);
}

static enum dock_exit prepare(struct run *run) {
    if (!run->arguments.prepare) {
        return DOCK_EXIT_OK;
    }
    begin(run, "prepare");
    dock_watch_arm(&run->watch, run->host->limits->prepare, DOCK_EXIT_PREPARE_TIMEOUT);
    return wait_for_answer(run, ask_prepare, DOCK_EXIT_PREPARE);
}

static enum dock_exit launch(struct run *run) {
    begin(run, "launch");
    dock_watch_arm(&run->watch, run->host->limits->launch, DOCK_EXIT_LAUNCH_TIMEOUT);
    const enum dock_answer taken = port_of(run)->launch(&run->client, run->arguments.app);
    if (taken != DOCK_ANSWER_PENDING && taken != DOCK_ANSWER_YES) {
        return judge(taken, DOCK_EXIT_LAUNCH);
    }
    return wait_for_answer(run, ask_launch, DOCK_EXIT_LAUNCH);
}

// Serves the title until it or the session has ended. There is no limit: this is the game.
static enum dock_exit serve(struct run *run) {
    begin(run, "running");
    dock_watch_disarm(&run->watch);
    bool ends = false;
    while (!ends) {
        port_of(run)->pump(&run->client);
        const enum dock_title_state state = port_of(run)->running(&run->client, run->arguments.app);
        if (state == DOCK_TITLE_ENDED) {
            return DOCK_EXIT_OK;
        }
        if (state != DOCK_TITLE_RUNS) {
            return DOCK_EXIT_INTERNAL;
        }
        ends = dock_watch_pause(&run->watch, ROUND_PAUSE);
    }
    return DOCK_EXIT_OK;
}

// The steps behind the arguments, in their order. Each runs only when the one before it
// succeeded and the session does not end. The token comes first, before any foreign code is checked
// or loaded.
static enum dock_exit run_steps(struct run *run) {
    static enum dock_exit (*const steps[])(struct run *) = {
        take_token, open_library, sign_in, check_license, prepare, launch, serve,
    };
    for (size_t index = 0; index < sizeof steps / sizeof steps[0]; index++) {
        // Asked here, right before each request, above all before the launch.
        if (dock_watch_pause(&run->watch, 0U)) {
            break;
        }
        const enum dock_exit code = steps[index](run);
        if (code != DOCK_EXIT_OK) {
            return code;
        }
    }
    return DOCK_EXIT_OK;
}

// Decides the code, signs off and shuts the client object down, as far as either is due. Neither a
// failure nor a call that hangs changes the code.
static enum dock_exit leave(struct run *run, enum dock_exit result) {
    const enum dock_exit code = dock_watch_leave(&run->watch, run->host->limits->sign_off, result);
    if (!run->opened) {
        return code;
    }
    if (run->signed_in) {
        port_of(run)->sign_off(&run->client);
    }
    (void)port_of(run)->close(&run->client);
    return code;
}

enum dock_exit dock_run(const struct dock_host *host, struct dock_token *token, int argc,
                        wchar_t *const *argv) {
    struct run run = {.host = host, .token = token, .library = {.file = INVALID_HANDLE_VALUE}};
    enum dock_exit code = DOCK_EXIT_INTERNAL;
    const bool limited = dock_library_limit_search();
    begin(&run, "arguments");
    if (!dock_arguments_read(argc, argv, &run.arguments)) {
        code = DOCK_EXIT_ARGUMENTS;
    } else if (limited && dock_watch_start(&run.watch, token, host->observer)) {
        dock_watch_follow(&run.watch, host->take_session_end(), host->limits->sign_off);
        code = run_steps(&run);
        // Before the library gets to run again. The watch may also have overwritten the buffer
        // before the token came into it.
        dock_token_wipe(token);
        code = leave(&run, code);
        // The library stays loaded and its file open until the process is gone.
        dock_watch_finish(&run.watch, code);
    }
    // No library was touched, and the token was not taken.
    if (host->observer != NULL) {
        host->observer->end(code, token);
    }
    return code;
}
