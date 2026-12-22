// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.2.4: the Steam group of paneport/steam.h and the bridge's take_steam_token (C-0005 sections 2
// and 3). The token is taken once, and the host's storage is zero after a take, a replacement, a
// clear, every end of a session, a start that fails and pp_shutdown; the bounds hold; a session
// that began takes no further token; a set races a take and a session's start; and no log line and
// no error text holds the token or its size. The session cases run against the fake of the Wine
// fork in fake_wine_fork.c, which takes the token through the bridge that the session gave it.
// Every token here is synthetic.

#include <ctype.h>
#include <dlfcn.h>
#include <limits.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "paneport/host.h"
#include "paneport/session.h"
#include "paneport/steam.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "steam_token.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

// A synthetic token.
#define TOKEN "synthetic-token-for-the-tests-and-nothing-else"
#define TOKEN_SIZE ((uint32_t)(sizeof TOKEN - 1U))

static pp_status_t set_text(const char *text) {
    return pp_steam_set_token((const uint8_t *)text, (uint32_t)strlen(text));
}

static bool storage_is_zero(void) {
    uint8_t zeroed = 2U;
    PP_CHECK_EQUAL(pp_test_steam_token_is_zeroed(&zeroed), PP_OK);
    return zeroed == 1U;
}

// Checks that a take gives the text, and that it leaves nothing behind.
static void check_taken(const char *expected) {
    char buffer[PP_WINE_STEAM_TOKEN_MAX_BYTES];
    uint32_t size = UINT32_MAX;
    PP_CHECK_EQUAL(pp_steam_token_take(buffer, (uint32_t)sizeof buffer, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, strlen(expected));
    PP_CHECK(memcmp(buffer, expected, size) == 0);
    PP_CHECK(storage_is_zero());
}

// --- The token without a session --------------------------------------------------------------

// The first take gets the token, the second none, and neither leaves anything in the storage.
static void taken_once(void) {
    pp_start_host(NULL);
    PP_CHECK(storage_is_zero());
    check_taken("");
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK(!storage_is_zero());
    check_taken(TOKEN);
    check_taken("");
    // A token may follow one that was taken.
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    check_taken(TOKEN);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A replacement leaves nothing of the longer token before it, and a clear leaves nothing.
static void replace_and_clear_wipe(void) {
    pp_start_host(NULL);
    static uint8_t longest[PP_STEAM_TOKEN_MAX_BYTES];
    memset(longest, 'x', sizeof longest);
    PP_CHECK_EQUAL(pp_steam_set_token(longest, (uint32_t)sizeof longest), PP_OK);
    PP_CHECK(!storage_is_zero());
    // A token of one zero byte shows what the replacement left of the old one: nothing.
    const uint8_t zero = 0U;
    PP_CHECK_EQUAL(pp_steam_set_token(&zero, 1U), PP_OK);
    PP_CHECK(storage_is_zero());

    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 0U), PP_OK);
    PP_CHECK(storage_is_zero());
    check_taken("");
    // Clearing nothing is fine too.
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// 1 and 16384 bytes pass, and every refused call leaves the token that was there.
static void bounds(void) {
    PP_CHECK_EQUAL(set_text(TOKEN), PP_E_NOT_INITIALIZED);
    PP_CHECK(strstr(pp_last_error(), "pp_init") != NULL);
    PP_CHECK(storage_is_zero());

    pp_start_host(NULL);
    static uint8_t bytes[PP_STEAM_TOKEN_MAX_BYTES + 1];
    memset(bytes, 'y', sizeof bytes);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(pp_steam_set_token(bytes, (uint32_t)sizeof bytes), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_steam_set_token(bytes, UINT32_MAX), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_steam_set_token(bytes, 0U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 1U), PP_E_INVALID_ARGUMENT);
    PP_CHECK(pp_last_error()[0] != '\0');
    check_taken(TOKEN);

    PP_CHECK_EQUAL(pp_steam_set_token(bytes, 1U), PP_OK);
    check_taken("y");
    PP_CHECK_EQUAL(pp_steam_set_token(bytes, (uint32_t)PP_STEAM_TOKEN_MAX_BYTES), PP_OK);
    static char taken[PP_WINE_STEAM_TOKEN_MAX_BYTES];
    uint32_t size = 0U;
    PP_CHECK_EQUAL(pp_steam_token_take(taken, (uint32_t)sizeof taken, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, PP_STEAM_TOKEN_MAX_BYTES);
    PP_CHECK(memcmp(taken, bytes, sizeof taken) == 0);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_E_NOT_INITIALIZED);
    PP_CHECK(storage_is_zero());
}

// A buffer that is too small gets nothing but the size, and the token stays for the next call.
static void small_buffer_leaves_the_token(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    char buffer[TOKEN_SIZE];
    memset(buffer, '#', sizeof buffer);
    uint32_t size = 0U;
    PP_CHECK_EQUAL(pp_steam_token_take(buffer, TOKEN_SIZE - 1U, &size), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    for (size_t index = 0U; index < sizeof buffer; index++) {
        PP_CHECK_EQUAL(buffer[index], '#');
    }
    size = 0U;
    PP_CHECK_EQUAL(pp_steam_token_take(NULL, 0U, &size), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    // The arguments that are wrong whatever the token is.
    PP_CHECK_EQUAL(pp_steam_token_take(buffer, TOKEN_SIZE, NULL), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_steam_token_take(NULL, TOKEN_SIZE, &size), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(size, 0U);
    // A buffer that just fits takes it.
    PP_CHECK_EQUAL(pp_steam_token_take(buffer, TOKEN_SIZE, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK(memcmp(buffer, TOKEN, TOKEN_SIZE) == 0);
    PP_CHECK(storage_is_zero());
    // Without a token, a call without a buffer succeeds with size 0.
    PP_CHECK_EQUAL(pp_steam_token_take(NULL, 0U, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void shutdown_wipes(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK(storage_is_zero());
}

// The stand-in for the Dock host that the binding tests use.
static void test_export_takes(void) {
    uint8_t buffer[TOKEN_SIZE];
    uint32_t size = UINT32_MAX;
    PP_CHECK_EQUAL(pp_test_steam_take_token(buffer, TOKEN_SIZE, &size), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_test_steam_token_is_zeroed(NULL), PP_E_INVALID_ARGUMENT);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(pp_test_steam_take_token(buffer, TOKEN_SIZE, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_steam_take_token(buffer, 1U, &size), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK_EQUAL(pp_test_steam_take_token(buffer, TOKEN_SIZE, &size), PP_OK);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK(memcmp(buffer, TOKEN, TOKEN_SIZE) == 0);
    PP_CHECK_EQUAL(pp_test_steam_take_token(buffer, TOKEN_SIZE, &size), PP_OK);
    PP_CHECK_EQUAL(size, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- Races ------------------------------------------------------------------------------------

enum { RACE_ROUNDS = 3000, RACE_LETTERS = 26, RACE_STEP = 600 };

// The token of a round starts with the round's number, so that a take knows which one it got, and
// goes on with one letter, over and over. The round fixes the letter and the size, so a take that
// mixed two tokens, or got a part of one, shows.
static char race_letter(uint32_t round) {
    return (char)('a' + (int)(round % (uint32_t)RACE_LETTERS));
}

static uint32_t race_size(uint32_t round) {
    return ((round % (uint32_t)RACE_LETTERS) + 1U) * (uint32_t)RACE_STEP;
}

// Checks that the token is whole, and returns its round.
static uint32_t check_whole(const char *token, uint32_t size) {
    uint32_t round = UINT32_MAX;
    PP_CHECK(size > sizeof round);
    memcpy(&round, token, sizeof round);
    PP_CHECK(round < (uint32_t)RACE_ROUNDS);
    PP_CHECK_EQUAL(size, race_size(round));
    for (uint32_t index = (uint32_t)sizeof round; index < size; index++) {
        PP_CHECK_EQUAL(token[index], race_letter(round));
    }
    return round;
}

typedef struct race_t {
    _Atomic(bool) set_done;
    _Atomic(uint64_t) taken;
    // Whether a take got the token of the round.
    _Atomic(bool) rounds[RACE_ROUNDS];
} race_t;

static void *set_many(void *argument) {
    race_t *race = argument;
    uint8_t token[RACE_LETTERS * RACE_STEP];
    for (uint32_t round = 0U; round < (uint32_t)RACE_ROUNDS; round++) {
        const uint32_t size = race_size(round);
        memset(token, race_letter(round), size);
        memcpy(token, &round, sizeof round);
        PP_CHECK_EQUAL(pp_steam_set_token(token, size), PP_OK);
    }
    atomic_store(&race->set_done, true);
    return NULL;
}

static void *take_many(void *argument) {
    race_t *race = argument;
    char buffer[PP_WINE_STEAM_TOKEN_MAX_BYTES];
    bool last = false;
    while (!last) {
        // Once more after the last set, which may have come after the take before.
        last = atomic_load(&race->set_done);
        uint32_t size = 0U;
        PP_CHECK_EQUAL(pp_steam_token_take(buffer, (uint32_t)sizeof buffer, &size), PP_WINE_OK);
        if (size > 0U) {
            const uint32_t round = check_whole(buffer, size);
            // No take before this one, of either thread, got the same token.
            PP_CHECK(!atomic_exchange(&race->rounds[round], true));
            (void)atomic_fetch_add(&race->taken, 1U);
        }
    }
    return NULL;
}

// One thread sets tokens while two take them: each take gets one whole token or none, no token is
// taken twice, and the storage ends as zeros.
static void set_and_take_race(void) {
    pp_start_host(NULL);
    static race_t race;
    const pthread_t setter = pp_start_thread(set_many, &race);
    const pthread_t first = pp_start_thread(take_many, &race);
    const pthread_t second = pp_start_thread(take_many, &race);
    pp_join_thread(setter);
    pp_join_thread(first);
    pp_join_thread(second);
    PP_CHECK(atomic_load(&race.taken) >= 1U);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- The session --------------------------------------------------------------------------------

typedef struct fixture_t {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    char library[PATH_MAX];
} fixture_t;

// A runtime folder whose ntdll.so is the fake, and a prefix, as test_session.c makes them.
static void make_fixture(fixture_t *fixture) {
    pp_make_folder(fixture->runtime, sizeof fixture->runtime);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    static const char *const k_folders[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", fixture->runtime, k_folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
    PP_CHECK(snprintf(fixture->library, sizeof fixture->library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, fixture->library), 0);
}

static pp_status_t start_session(const fixture_t *fixture, const char *environment) {
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = fixture->prefix,
        .runtime_folder = fixture->runtime,
        .environment = environment,
    };
    return pp_session_start(&config);
}

// Takes the token as the fork does, through the bridge that the session gave the fake.
static int32_t take_in_fake(const fixture_t *fixture, char *buffer, uint32_t capacity,
                            uint32_t *size) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_take_steam_token");
    PP_CHECK(symbol != NULL);
    int (*function)(char *, uint32_t, uint32_t *) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    const int32_t status = function(buffer, capacity, size);
    PP_CHECK_EQUAL(dlclose(module), 0);
    return status;
}

// A token that the app set before the session reaches the fork through the bridge, once, and a
// second start, which the running session refuses, leaves that session its token.
static void fork_takes_the_token(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_E_SESSION_EXISTS);

    char buffer[PP_WINE_STEAM_TOKEN_MAX_BYTES];
    uint32_t size = 0U;
    // A token for a session has to come before it, and one that comes later changes nothing.
    PP_CHECK_EQUAL(set_text("late"), PP_E_SESSION_EXISTS);
    PP_CHECK(strstr(pp_last_error(), "session") != NULL);
    // The binding tests' stand-in leaves the token to the session's Dock host.
    PP_CHECK_EQUAL(pp_test_steam_take_token((uint8_t *)buffer, (uint32_t)sizeof buffer, &size),
                   PP_E_BUSY);
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, 1U, &size), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, (uint32_t)sizeof buffer, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK(memcmp(buffer, TOKEN, TOKEN_SIZE) == 0);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, (uint32_t)sizeof buffer, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, 0U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Nothing is kept after a session's end, and nothing that comes later either; clearing still works.
static void check_ended(void) {
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(set_text(TOKEN), PP_E_SESSION_EXISTS);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 0U), PP_OK);
    check_taken("");
}

// The app stops a session whose Dock host never took the token.
static void stop_wipes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, "FAKE_FORK_MODE=wait\0"), PP_OK);
    PP_CHECK(!storage_is_zero());
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    check_ended();
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The app may take the token back from a running session, and cannot set another.
static void running_session_clears_but_takes_none(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, "FAKE_FORK_MODE=wait\0"), PP_OK);
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 0U), PP_OK);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, 0U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_E_SESSION_EXISTS);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// What the event callback saw when the session's end arrived.
typedef struct end_seen_t {
    _Atomic(bool) arrived;
    _Atomic(bool) storage_was_zero;
} end_seen_t;

static void note_session_end(const pp_event_t *event, void *user_data) {
    end_seen_t *seen = user_data;
    if (event->kind == PP_EVENT_SESSION_ENDED) {
        atomic_store(&seen->storage_was_zero, pp_steam_token_storage_is_zero());
        atomic_store(&seen->arrived, true);
    }
}

// A session that ends by itself, with its last program, leaves no token: the storage is zero when
// the event callback runs for the session's end. The event thread delivers that event later than
// the host posts it, so this does not show that the host zeroes the token before it posts the
// event.
static void own_end_wipes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    static end_seen_t seen;
    PP_CHECK_EQUAL(pp_set_event_callback(note_session_end, &seen), PP_OK);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, "FAKE_FORK_MODE=normal\0"), PP_OK);
    PP_CHECK(!storage_is_zero());
    const pp_process_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_process_config_t),
        .capture_output = 0U,
        .program_folder = NULL,
        .program = "C:\\tests\\fake.exe",
        .arguments = NULL,
    };
    uint64_t process = 0U;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_OK);
    pp_wait_for_flag(&seen.arrived);
    PP_CHECK(atomic_load(&seen.storage_was_zero));
    check_ended();
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A start that fails once the session counts as having run is an end of the session.
static void failed_start_wipes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK(start_session(&fixture, "FAKE_FORK_MODE=refuse\0") != PP_OK);
    check_ended();
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void *start_off_main(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_WRONG_THREAD);
    return NULL;
}

// A start that is refused before that wipes the token too, whatever the reason, so a later session
// of the process, such as a Direct game's, finds none; the app may set it again and try again.
static void refused_start_wipes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_E_JIT_NOT_READY);
    PP_CHECK(strstr(pp_last_error(), "JIT") != NULL);
    PP_CHECK(storage_is_zero());

    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK(storage_is_zero());

    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    pp_join_thread(pp_start_thread(start_off_main, NULL));
    PP_CHECK(storage_is_zero());

    char buffer[TOKEN_SIZE];
    uint32_t size = UINT32_MAX;
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_OK);
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, TOKEN_SIZE, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, 0U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A start that is refused after another thread's session has begun leaves that session its token.
// The case puts the refused start where the race would: the channel is closed, as session.c closes
// it when a session begins, and no session is there yet to ask about.
static void refused_start_leaves_a_begun_session_its_token(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    pp_steam_token_close();
    PP_CHECK(!pp_session_is_active());
    pp_join_thread(pp_start_thread(start_off_main, NULL));
    PP_CHECK(!storage_is_zero());
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_JIT_NOT_READY);
    check_taken(TOKEN);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// After a refused start, the next one may carry the token again.
static void token_set_again_after_a_refused_start(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_E_JIT_NOT_READY);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(set_text(TOKEN), PP_OK);
    PP_CHECK_EQUAL(start_session(&fixture, NULL), PP_OK);
    char buffer[TOKEN_SIZE];
    uint32_t size = 0U;
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, TOKEN_SIZE, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, TOKEN_SIZE);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Sets tokens until the host refuses one, because the session began.
static void *set_until_refused(void *argument) {
    _Atomic(uint64_t) *rounds = argument;
    for (;;) {
        const pp_status_t status = set_text(TOKEN);
        if (status == PP_E_SESSION_EXISTS) {
            return NULL;
        }
        PP_CHECK_EQUAL(status, PP_OK);
        (void)atomic_fetch_add(rounds, 1U);
    }
}

// Tokens that are set while the session starts reach it or are refused, and none survives its end.
static void set_and_start_race(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    static _Atomic(uint64_t) rounds;
    const pthread_t setter = pp_start_thread(set_until_refused, &rounds);
    for (int round = 0; round < 60000 && atomic_load(&rounds) == 0U; round++) {
        pp_sleep_milliseconds(1);
    }
    PP_CHECK_EQUAL(start_session(&fixture, "FAKE_FORK_MODE=wait\0"), PP_OK);
    pp_join_thread(setter);
    PP_CHECK(atomic_load(&rounds) > 0U);
    PP_CHECK(!storage_is_zero());
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK(storage_is_zero());
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- Silence ------------------------------------------------------------------------------------

// The size of the token of the silent case, which no other number of the host's lines equals.
enum { SILENT_SIZE = 13579 };
#define SILENT_SIZE_TEXT "13579"
#define SILENT_PIECE "s1lent-p1ece-"

// Whether text holds number as a number of its own, not as a part of a longer one or of an address.
static bool holds_number(const char *text, const char *number) {
    const size_t length = strlen(number);
    for (const char *found = strstr(text, number); found != NULL;
         found = strstr(found + 1, number)) {
        if (found != text && isalnum((unsigned char)found[-1]) != 0) {
            continue;
        }
        if (isalnum((unsigned char)found[length]) == 0) {
            return true;
        }
    }
    return false;
}

static bool tells_of_the_token(const char *text) {
    if (strstr(text, SILENT_PIECE) != NULL) {
        return true;
    }
    return holds_number(text, SILENT_SIZE_TEXT);
}

typedef struct lines_seen_t {
    _Atomic(uint64_t) lines;
    _Atomic(uint64_t) telling;
} lines_seen_t;

static void check_line(const pp_log_line_t *line, void *user_data) {
    lines_seen_t *seen = user_data;
    (void)atomic_fetch_add(&seen->lines, 1U);
    if (tells_of_the_token(line->text)) {
        (void)atomic_fetch_add(&seen->telling, 1U);
    }
}

// Every call around a token, right and wrong, leaves neither the token nor its size in the log or
// in the last error. The host's own lines around them do arrive.
static void nothing_tells_of_the_token(void) {
    PP_CHECK(tells_of_the_token("a token of " SILENT_SIZE_TEXT " bytes"));
    PP_CHECK(!tells_of_the_token("at 0x1" SILENT_SIZE_TEXT "000"));
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    static lines_seen_t seen;
    PP_CHECK_EQUAL(pp_set_log_callback(check_line, &seen), PP_OK);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);

    static uint8_t token[SILENT_SIZE];
    for (size_t index = 0U; index < sizeof token; index++) {
        token[index] = (uint8_t)SILENT_PIECE[index % (sizeof SILENT_PIECE - 1U)];
    }
    static uint8_t too_long[PP_STEAM_TOKEN_MAX_BYTES + SILENT_SIZE];
    memset(too_long, 'z', sizeof too_long);
    memcpy(too_long, token, sizeof token);

    PP_CHECK_EQUAL(pp_steam_set_token(token, (uint32_t)sizeof token), PP_OK);
    PP_CHECK(!tells_of_the_token(pp_last_error()));
    PP_CHECK_EQUAL(pp_steam_set_token(too_long, (uint32_t)sizeof too_long), PP_E_INVALID_ARGUMENT);
    PP_CHECK(!tells_of_the_token(pp_last_error()));
    PP_CHECK_EQUAL(pp_steam_set_token(NULL, (uint32_t)sizeof token), PP_E_INVALID_ARGUMENT);
    PP_CHECK(!tells_of_the_token(pp_last_error()));
    PP_CHECK_EQUAL(start_session(&fixture, "FAKE_FORK_MODE=wait\0"), PP_OK);
    char buffer[SILENT_SIZE];
    uint32_t size = 0U;
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, 1U, &size), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK(!tells_of_the_token(pp_last_error()));
    PP_CHECK_EQUAL(take_in_fake(&fixture, buffer, (uint32_t)sizeof buffer, &size), PP_WINE_OK);
    PP_CHECK_EQUAL(size, SILENT_SIZE);
    PP_CHECK(memcmp(buffer, token, sizeof token) == 0);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_steam_set_token(token, (uint32_t)sizeof token), PP_E_SESSION_EXISTS);
    PP_CHECK(!tells_of_the_token(pp_last_error()));
    // The host delivers every line before pp_shutdown returns.
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK(atomic_load(&seen.lines) > 0U);
    PP_CHECK_EQUAL(atomic_load(&seen.telling), 0U);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"taken_once", taken_once},
        {"replace_and_clear_wipe", replace_and_clear_wipe},
        {"bounds", bounds},
        {"small_buffer_leaves_the_token", small_buffer_leaves_the_token},
        {"shutdown_wipes", shutdown_wipes},
        {"test_export_takes", test_export_takes},
        {"set_and_take_race", set_and_take_race},
        {"fork_takes_the_token", fork_takes_the_token},
        {"stop_wipes", stop_wipes},
        {"own_end_wipes", own_end_wipes},
        {"failed_start_wipes", failed_start_wipes},
        {"refused_start_wipes", refused_start_wipes},
        {
            "refused_start_leaves_a_begun_session_its_token",
            refused_start_leaves_a_begun_session_its_token,
        },
        {"token_set_again_after_a_refused_start", token_set_again_after_a_refused_start},
        {"running_session_clears_but_takes_none", running_session_clears_but_takes_none},
        {"set_and_start_race", set_and_start_race},
        {"nothing_tells_of_the_token", nothing_tells_of_the_token},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
