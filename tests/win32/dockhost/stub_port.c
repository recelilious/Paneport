// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "stub_port.h"

#include <string.h>

#include "payload.h"
#include "stub_client.h"
#include "stub_scenario.h"
#include "test_marker.h"
#include "test_output.h"
#include "token.h"

PP_TEST_IMPLEMENTATION_MARKER;

// Where each function of the stub is in dock_client.functions.
enum {
    STUB_OPEN,
    STUB_SIGN_IN,
    STUB_SIGN_IN_ANSWER,
    STUB_LICENSE,
    STUB_PREPARE,
    STUB_PREPARE_ANSWER,
    STUB_LAUNCH,
    STUB_TITLE,
    STUB_SERVE,
    STUB_SIGN_OFF,
    STUB_CLOSE,
    STUB_FUNCTIONS,
};

_Static_assert(STUB_FUNCTIONS <= DOCK_CLIENT_FUNCTIONS, "the port's functions must fit");

// Calls the function at an index as a function of a type.
#define STUB_CALL(client, index, type) ((type)(void (*)(void))(client)->functions[index])

static enum dock_answer translate(int answer) {
    switch (answer) {
    case PP_STUB_WAIT:
        return DOCK_ANSWER_PENDING;
    case PP_STUB_YES:
        return DOCK_ANSWER_YES;
    case PP_STUB_NO:
        return DOCK_ANSWER_NO;
    case PP_STUB_ELSEWHERE:
        return DOCK_ANSWER_IN_USE;
    default:
        // Something that the steps do not know either.
        return (enum dock_answer)answer;
    }
}

static bool stub_bind(struct dock_client *client) {
    static const char *const names[STUB_FUNCTIONS] = {
        [STUB_OPEN] = "pp_stub_open",
        [STUB_SIGN_IN] = "pp_stub_sign_in",
        [STUB_SIGN_IN_ANSWER] = "pp_stub_sign_in_answer",
        [STUB_LICENSE] = "pp_stub_license",
        [STUB_PREPARE] = "pp_stub_prepare",
        [STUB_PREPARE_ANSWER] = "pp_stub_prepare_answer",
        [STUB_LAUNCH] = "pp_stub_launch",
        [STUB_TITLE] = "pp_stub_title",
        [STUB_SERVE] = "pp_stub_serve",
        [STUB_SIGN_OFF] = "pp_stub_sign_off",
        [STUB_CLOSE] = "pp_stub_close",
    };
    for (size_t index = 0; index < STUB_FUNCTIONS; index++) {
        client->functions[index] = GetProcAddress(client->library, names[index]);
        if (client->functions[index] == NULL) {
            return false;
        }
    }
    return true;
}

static bool stub_open(struct dock_client *client) {
    client->object = STUB_CALL(client, STUB_OPEN, pp_stub_open_function)();
    return client->object != NULL;
}

static enum dock_answer stub_sign_in(struct dock_client *client, const char *name,
                                     const char *token) {
    // The buffer outlives the run, so that stub_license can look at it after the sign-in.
    client->note = name - DOCK_PAYLOAD_HEADER;
    return translate(
        STUB_CALL(client, STUB_SIGN_IN, pp_stub_sign_in_function)(client->object, name, token));
}

static enum dock_answer stub_sign_in_answer(struct dock_client *client) {
    return translate(STUB_CALL(client, STUB_SIGN_IN_ANSWER, pp_stub_ask_function)(client->object));
}

// Whether the whole buffer of the token holds only zeros.
static bool token_is_gone(const struct dock_client *client) {
    const char *bytes = client->note;
    for (size_t index = 0; index < sizeof((struct dock_token *)NULL)->bytes; index++) {
        if (bytes[index] != '\0') {
            return false;
        }
    }
    return true;
}

// Whether the file of the loaded library refuses to be opened for its deletion.
static bool nobody_can_delete(HMODULE library) {
    wchar_t path[MAX_PATH];
    const DWORD length = GetModuleFileNameW(library, path, MAX_PATH);
    if (length == 0U || length >= MAX_PATH) {
        return false;
    }
    HANDLE file = CreateFileW(path, DELETE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                              NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file != INVALID_HANDLE_VALUE) {
        (void)CloseHandle(file);
        return false;
    }
    return GetLastError() == ERROR_SHARING_VIOLATION;
}

static enum dock_answer stub_license(struct dock_client *client, uint32_t app) {
    if (client->note != NULL) {
        struct pp_test_run run = {"test", 0U, false};
        pp_test_line(&run, "test: the name and the token are gone after the sign-in: %s",
                     pp_test_verdict(token_is_gone(client)));
        // Windows itself refuses writers to a loaded library, so dockhost_unit looks at those.
        pp_test_line(&run, "test: nobody can delete the library: %s",
                     pp_test_verdict(nobody_can_delete(client->library)));
        client->note = NULL;
    }
    return translate(STUB_CALL(client, STUB_LICENSE, pp_stub_app_function)(client->object, app));
}

static enum dock_answer stub_prepare(struct dock_client *client, uint32_t app) {
    if (!client->prepare_asked) {
        client->prepare_asked = true;
        return translate(
            STUB_CALL(client, STUB_PREPARE, pp_stub_app_function)(client->object, app));
    }
    return translate(STUB_CALL(client, STUB_PREPARE_ANSWER, pp_stub_ask_function)(client->object));
}

static enum dock_answer stub_launch(struct dock_client *client, uint32_t app) {
    return translate(STUB_CALL(client, STUB_LAUNCH, pp_stub_app_function)(client->object, app));
}

static enum dock_title_state stub_running(struct dock_client *client, uint32_t app) {
    (void)app;
    switch (STUB_CALL(client, STUB_TITLE, pp_stub_ask_function)(client->object)) {
    case PP_STUB_WAIT:
        return DOCK_TITLE_AWAITED;
    case PP_STUB_YES:
        return DOCK_TITLE_RUNS;
    case PP_STUB_ENDED:
        return DOCK_TITLE_ENDED;
    default:
        return DOCK_TITLE_REFUSED;
    }
}

static void stub_pump(struct dock_client *client) {
    STUB_CALL(client, STUB_SERVE, pp_stub_do_function)(client->object);
}

static void stub_sign_off(struct dock_client *client) {
    STUB_CALL(client, STUB_SIGN_OFF, pp_stub_do_function)(client->object);
}

static bool stub_close(struct dock_client *client) {
    const int answer = STUB_CALL(client, STUB_CLOSE, pp_stub_ask_function)(client->object);
    client->object = NULL;
    return answer == PP_STUB_YES;
}

const struct dock_client_port pp_stub_port = {
    .bind = stub_bind,
    .open = stub_open,
    .sign_in = stub_sign_in,
    .sign_in_answer = stub_sign_in_answer,
    .license = stub_license,
    .prepare = stub_prepare,
    .launch = stub_launch,
    .running = stub_running,
    .pump = stub_pump,
    .sign_off = stub_sign_off,
    .close = stub_close,
};
