// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "dockhost_test.h"

#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "candidate.h"
#include "library.h"
#include "payload.h"
#include "records.h"
#include "steps.h"
#include "stub_part.h"
#include "stub_port.h"
// Made by eng/mac/build-dockhost.sh after it built the stub: PP_STUB_SIZE, PP_STUB_SHA256 and the
// same two of the incomplete stub, from the tools of the build machine and not from our SHA-256.
#include "stub_records.h"
#include "stub_scenario.h"
#include "stub_token.h"
#include "test_marker.h"
#include "test_output.h"
#include "try.h"

PP_TEST_IMPLEMENTATION_MARKER;

// The exit code of a case that could not be laid out, which no case expects.
#define EXIT_SETUP 1

// The limit of the step that a scenario lets run out, in milliseconds, with room for what the stub
// prints before it blocks, also in translated code that runs for the first time. The other steps
// keep the limits of the program that ships, so that a slow machine fails no case.
#define SHORT_LIMIT 4000U

// What the Wine fork gives the Dock host after the event of the session's end, in milliseconds.
#define SESSION_END_TIME 5000U

// A wait of the third round that a scenario lets run out, in milliseconds, and one in which a
// message of the second turn has to arrive first. Nothing blocks in them, so they can be short.
#define SHORT_WAIT_LIMIT 1000U
#define TURNS_WAIT_LIMIT 2000U

// The wait of the mode --try after its last call.
#define SHORT_WAIT 200U

// The longest --library, with the digits of 32 bits as the size, and the most arguments of a case.
#define LIBRARY_TEXT_MAX (10U + 1U + (2U * DOCK_SHA256_SIZE) + 1U)
#define ARGUMENTS_MAX 12

// The libraries that a case puts into the client's folder travel inside the program, so that the
// harness has one file to copy. #embed is C23, which clang accepts in C17 with this warning.
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wc23-extensions"
static const unsigned char stub_file[] = {
#embed "dock_stub.dll"
};
static const unsigned char incomplete_file[] = {
#embed "dock_stub_incomplete.dll"
};
static const unsigned char part_file[] = {
#embed "dock_stub_part.dll"
};
#pragma clang diagnostic pop

// When the session ended, for observe_end. A thread of its own notes it, so that neither the stub
// nor the watch has to.
static HANDLE session_end;
static volatile LONG64 session_end_time;

static void observe_step(const char *name) {
    struct pp_test_run run = {"dockhost", 0U, false};
    pp_test_line(&run, "dockhost: step %s", name);
}

static bool is_zero(const struct dock_token *token) {
    const unsigned char *bytes = (const unsigned char *)token;
    for (size_t index = 0; index < sizeof *token; index++) {
        if (bytes[index] != 0U) {
            return false;
        }
    }
    return true;
}

// The modules of our own that the modes of try.h name in a case. Those of Windows differ from
// system to system, and only their number is in the output.
static bool names_module(const wchar_t *name) {
    if (wcscmp(name, DOCK_LIBRARY_NAME) == 0) {
        return true;
    }
    return wcscmp(name, PP_STUB_PART_NAME) == 0;
}

// The last that a run prints, whichever thread ends it. pp_test_line writes each line with
// WriteFile and keeps no buffer, so the TerminateProcess that follows loses nothing.
static void observe_end(enum dock_exit code, const struct dock_token *token) {
    struct pp_test_run run = {"dockhost_test", 0U, false};
    pp_test_line(&run, "test: the name and the token are gone at the end: %s",
                 pp_test_verdict(is_zero(token)));
    if (session_end != NULL && WaitForSingleObject(session_end, 0U) == WAIT_OBJECT_0) {
        // The note may not be written yet when the session has ended just now. When Wine ended the
        // process at its limit, the code would be 1 and this line would not come at all.
        const LONG64 noted = InterlockedCompareExchange64(&session_end_time, 0, 0);
        const ULONGLONG passed = noted == 0 ? 0U : GetTickCount64() - (ULONGLONG)noted;
        pp_test_line(&run, "test: the process ends in the time that Wine gives it: %s",
                     pp_test_verdict(passed < SESSION_END_TIME));
    }
    pp_test_line(&run, "dockhost: code %d", (int)code);
    if (code == DOCK_EXIT_ARGUMENTS || code == DOCK_EXIT_NO_TOKEN ||
        code == DOCK_EXIT_CLIENT_MISSING || code == DOCK_EXIT_CLIENT_UNKNOWN ||
        code == DOCK_EXIT_CLIENT_LOAD) {
        (void)pp_test_check(&run, GetModuleHandleW(DOCK_LIBRARY_NAME) == NULL,
                            "a refused library is not loaded");
    }
    (void)pp_test_finish(&run, (int)code);
}

// The buffer, for what follows, and the filter that the guard installed.
static struct dock_token *guarded;
static LPTOP_LEVEL_EXCEPTION_FILTER guard_filter;

// Stands in front of the guard's filter and looks at what that one did. It overwrites nothing.
static LONG WINAPI watch_filter(EXCEPTION_POINTERS *exception) {
    struct pp_test_run run = {"test", 0U, false};
    pp_test_line(&run, "test: the token is there when a fault arrives: %s",
                 is_zero(guarded) ? "fail" : "pass");
    LONG answer = EXCEPTION_EXECUTE_HANDLER;
    if (guard_filter != NULL) {
        answer = guard_filter(exception);
    }
    bool done = false;
    if (answer == EXCEPTION_CONTINUE_SEARCH) {
        done = is_zero(guarded);
    }
    pp_test_line(&run, "test: the guard overwrites it and passes the fault on: %s",
                 pp_test_verdict(done));
    return answer;
}

// The loader's callbacks of this program right before and right after the guard's (guard.c). At the
// end of a process that Windows runs, the guard's slot has overwritten the token by then, so the
// first one puts some of it back, and what the second one sees is the work of the guard's callback
// alone. Wine calls none of them at the end, so no case of the harness plays this scenario.
static bool plays_late_exit(DWORD reason) {
    if (reason != DLL_PROCESS_DETACH || guarded == NULL) {
        return false;
    }
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    return pp_stub_scenario_is(&scenario, "sign_in_exits_late");
}

static void NTAPI before_guard(void *image, DWORD reason, void *reserved) {
    (void)image;
    (void)reserved;
    if (plays_late_exit(reason)) {
        memcpy(guarded->bytes, PP_STUB_TOKEN, strlen(PP_STUB_TOKEN));
    }
}

static void NTAPI after_guard(void *image, DWORD reason, void *reserved) {
    (void)image;
    (void)reserved;
    if (plays_late_exit(reason)) {
        struct pp_test_run run = {"test", 0U, false};
        pp_test_line(&run, "test: the loader's last call overwrites the token: %s",
                     pp_test_verdict(is_zero(guarded)));
    }
}

__attribute__((section(".CRT$XLE"),
               used)) static void(NTAPI *const before_entry)(void *, DWORD, void *) = before_guard;
__attribute__((section(".CRT$XLG"),
               used)) static void(NTAPI *const after_entry)(void *, DWORD, void *) = after_guard;

// The payload of the test's name and a token, as the app builds it. Neither is longer than 255.
static void put_payload(struct dock_token *token, const char *text) {
    const size_t name = strlen(PP_STUB_NAME);
    const size_t secret = strlen(text);
    token->bytes[0] = (char)name;
    token->bytes[sizeof(uint32_t)] = (char)secret;
    memcpy(token->bytes + DOCK_PAYLOAD_HEADER, PP_STUB_NAME, name + 1U);
    memcpy(token->bytes + DOCK_PAYLOAD_HEADER + name + 1U, text, secret + 1U);
    token->length = DOCK_PAYLOAD_OVERHEAD + name + secret;
}

// Writes the third round's token: one with the ID of the made-up account, or, in the scenarios
// token_..., a text in which the program must not find the ID of a player.
static void put_account_token(struct dock_token *token, const struct pp_stub_scenario *scenario) {
    char text[PP_STUB_ACCOUNT_TOKEN_MAX];
    char middle[48];
    pp_stub_account_token(text);
    if (pp_stub_scenario_is(scenario, "token_plain")) {
        // No token of this form at all.
        (void)snprintf(text, sizeof text, "%s", PP_STUB_TOKEN);
    } else if (pp_stub_scenario_is(scenario, "token_no_id")) {
        pp_stub_token_of(text, "{\"iss\":\"steam\"}");
    } else if (pp_stub_scenario_is(scenario, "token_other_kind")) {
        // The same number as an account of another kind than a player's.
        (void)snprintf(middle, sizeof middle, "{\"sub\":\"%llu\"}",
                       pp_stub_account_id() + (6ULL << 52U));
        pp_stub_token_of(text, middle);
    } else if (pp_stub_scenario_is(scenario, "token_long_id")) {
        // The right ID with zeros before it, a digit more than a 64-bit number has.
        (void)snprintf(middle, sizeof middle, "{\"sub\":\"%021llu\"}",
                       (unsigned long long)pp_stub_account_id());
        pp_stub_token_of(text, middle);
    }
    put_payload(token, text);
    SecureZeroMemory(text, sizeof text);
    SecureZeroMemory(middle, sizeof middle);
}

static enum dock_token_result take_test_token(struct dock_token *token) {
    // A run whose output lacks this line never asked for the token.
    struct pp_test_run run = {"test", 0U, false};
    pp_test_line(&run, "test: the token is asked for");
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    if (pp_stub_scenario_is(&scenario, "session_token")) {
        // The way of the program that ships, with the token that the harness gave the native host.
        return dock_token_take_from_ntdll(token);
    }
    if (pp_stub_scenario_is(&scenario, "no_token")) {
        return DOCK_TOKEN_NONE;
    }
    // Also when the way to the token breaks, some of it may be in the buffer.
    if (pp_stub_scenario_is(&scenario, "end_with_token")) {
        // The watch overwrites the empty buffer, and only then the token comes.
        (void)SetEvent(session_end);
        Sleep(SHORT_WAIT);
    }
    if (pp_stub_plays_account()) {
        // The third round reads the account's ID from the token, so it gets one of that form.
        put_account_token(token, &scenario);
    } else {
        put_payload(token, PP_STUB_TOKEN);
    }
    if (pp_stub_scenario_is(&scenario, "payload_damaged")) {
        token->length--;
    }
    if (pp_stub_scenario_is(&scenario, "token_failed")) {
        return DOCK_TOKEN_FAILED;
    }
    return DOCK_TOKEN_TAKEN;
}

static DWORD WINAPI note_session_end(void *parameter) {
    (void)parameter;
    if (WaitForSingleObject(session_end, INFINITE) == WAIT_OBJECT_0) {
        (void)InterlockedExchange64(&session_end_time, (LONG64)GetTickCount64());
    }
    return 0U;
}

// An event of the test's own in place of the Wine fork's, which the stub can set at a chosen
// moment. In the scenarios end_by_harness... the harness ends the session, and the event is the
// fork's, taken as the program that ships takes it.
static HANDLE take_test_session_end(void) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    if (!pp_stub_scenario_ends(&scenario)) {
        // As when the call fails: the scenarios without an end run as they did. The third round
        // signs nobody in without the event, so it gets one that nobody sets.
        return pp_stub_plays_account() ? CreateEventW(NULL, TRUE, FALSE, NULL) : NULL;
    }
    struct pp_test_run run = {"test", 0U, false};
    pp_test_line(&run, "test: the event of the session's end is asked for");
    if (pp_stub_scenario_is(&scenario, "end_none")) {
        return NULL;
    }
    if (strncmp(scenario.name, "end_by_harness", sizeof "end_by_harness" - 1U) == 0) {
        session_end = dock_session_end_from_ntdll();
    } else {
        char name[PP_STUB_END_NAME_MAX];
        pp_stub_end_name(name);
        session_end = CreateEventA(NULL, TRUE, FALSE, name);
    }
    if (session_end == NULL) {
        return NULL;
    }
    if (pp_stub_scenario_is(&scenario, "end_at_once")) {
        (void)SetEvent(session_end);
    }
    HANDLE thread = CreateThread(NULL, 0U, note_session_end, NULL, 0U, NULL);
    if (thread != NULL) {
        (void)CloseHandle(thread);
    }
    if (pp_stub_scenario_is(&scenario, "end_unusable")) {
        // A handle that cannot be waited for.
        HANDLE unusable = NULL;
        (void)DuplicateHandle(GetCurrentProcess(), session_end, GetCurrentProcess(), &unusable,
                              EVENT_MODIFY_STATE, FALSE, 0U);
        return unusable;
    }
    return session_end;
}

static bool is_known(const struct pp_stub_scenario *scenario) {
    static const char *const names[] = {PP_STUB_SCENARIOS};
    for (size_t index = 0; index < sizeof names / sizeof names[0]; index++) {
        if (pp_stub_scenario_is(scenario, names[index])) {
            return true;
        }
    }
    return false;
}

static struct dock_limits limits_for(const struct pp_stub_scenario *scenario) {
    struct dock_limits limits = dock_product_limits;
    const struct {
        const char *scenario;
        DWORD *limit;
    } shortened[] = {
        {"load_blocks", &limits.library},
        {"open_blocks", &limits.library},
        {"open_blocks", &limits.try_round},
        {"close_blocks", &limits.sign_off},
        {"close_blocks", &limits.try_round},
        {"output_filled", &limits.try_round},
        {"output_filled_aside", &limits.try_round},
        {"sign_in_silent", &limits.sign_in},
        {"sign_in_blocks", &limits.sign_in},
        {"license_silent", &limits.license},
        {"prepare_silent", &limits.prepare},
        {"launch_silent", &limits.launch},
        {"sign_off_blocks", &limits.sign_off},
        {"c2_blocks", &limits.try_round},
        {"x2_blocks", &limits.try_round},
        {"x3_blocks", &limits.try_round},
        {"u22_blocks", &limits.try_round},
        {"c13_blocks", &limits.try_round},
        {"u3_yes_c13_blocks", &limits.try_round},
        {"c10_blocks_total", &limits.second_round},
        {"u1_blocks", &limits.try_round},
        {"u2_slow", &limits.try_round},
        {"u2_blocks", &limits.try_round},
        {"u10_slow", &limits.try_round},
        {"u10_slow", &limits.licenses},
        {"u10_blocks", &limits.try_round},
        {"u19_slow", &limits.try_round},
        {"u19_blocks", &limits.try_round},
        // Here the session's end decides the time, so the call's own limit only must not come
        // first.
        {"end_in_u19_blocks", &limits.try_round},
    };
    for (size_t index = 0; index < sizeof shortened / sizeof shortened[0]; index++) {
        if (pp_stub_scenario_is(scenario, shortened[index].scenario)) {
            *shortened[index].limit = SHORT_LIMIT;
        }
    }
    const struct {
        const char *scenario;
        DWORD *limit;
        DWORD wait;
    } waits[] = {
        {"e3_late", &limits.sign_in, SHORT_WAIT_LIMIT},
        {"e5_none", &limits.sign_in, SHORT_WAIT_LIMIT},
        {"e5_none", &limits.settle, SHORT_WAIT_LIMIT},
        {"e5_servers_only", &limits.sign_in, TURNS_WAIT_LIMIT},
        {"e5_other_user", &limits.sign_in, TURNS_WAIT_LIMIT},
        {"e5_other_user", &limits.settle, SHORT_WAIT_LIMIT},
        {"e5_part", &limits.sign_in, TURNS_WAIT_LIMIT},
        {"e5_part", &limits.settle, SHORT_WAIT_LIMIT},
        {"u3_stays_no", &limits.settle, SHORT_WAIT_LIMIT},
        {"u4_stays_3", &limits.settle, SHORT_WAIT_LIMIT},
        {"u4_without_u3", &limits.settle, SHORT_WAIT_LIMIT},
        {"u3_off_stays", &limits.sign_off_try, SHORT_WAIT_LIMIT},
        {"u4_off_stays", &limits.sign_off_try, SHORT_WAIT_LIMIT},
        // The answers about licenses do not depend on how long the client rested.
        {"i2_empty", &limits.licenses, SHORT_WAIT_LIMIT},
        {"i2_other", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u10_known_no", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u10_other_yes", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u10_list_no", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u10_blocks", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u11_zero", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u11_changes", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u11_many", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u11_without_known", &limits.licenses, SHORT_WAIT_LIMIT},
        {"a1_unlicensed", &limits.licenses, SHORT_WAIT_LIMIT},
        {"a1_place_16", &limits.licenses, SHORT_WAIT_LIMIT},
        {"a1_neither", &limits.licenses, SHORT_WAIT_LIMIT},
        {"end_in_licenses", &limits.licenses, SHORT_WAIT_LIMIT},
        {"u10_faults", &limits.licenses, SHORT_WAIT_LIMIT},
    };
    for (size_t index = 0; index < sizeof waits / sizeof waits[0]; index++) {
        if (pp_stub_scenario_is(scenario, waits[index].scenario)) {
            *waits[index].limit = waits[index].wait;
        }
    }
    // The unit program shows the wait of the program that a phone runs.
    limits.try_wait = SHORT_WAIT;
    return limits;
}

// Writes a file into a folder.
static bool put_file(const wchar_t *folder, const wchar_t *name, const unsigned char *bytes,
                     size_t size) {
    wchar_t path[MAX_PATH];
    const size_t folder_length = wcslen(folder);
    const size_t name_length = wcslen(name);
    if (folder_length + name_length + 2U > MAX_PATH) {
        return false;
    }
    wmemcpy(path, folder, folder_length);
    path[folder_length] = L'\\';
    wmemcpy(path + folder_length + 1U, name, name_length + 1U);
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0;
    if (WriteFile(file, bytes, (DWORD)size, &written, NULL) == FALSE) {
        written = 0;
    }
    if (CloseHandle(file) == FALSE) {
        return false;
    }
    return written == size;
}

// Puts the stub into the client's folder with its last byte changed, or with one more byte.
// Neither change is in what the loader reads, so Windows would load either file.
static bool put_other_stub(const wchar_t *folder, bool longer) {
    unsigned char *bytes = HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof stub_file + 1U);
    if (bytes == NULL) {
        return false;
    }
    memcpy(bytes, stub_file, sizeof stub_file);
    size_t size = sizeof stub_file;
    if (longer) {
        size++;
    } else {
        bytes[size - 1U] ^= 1U;
    }
    const bool done = put_file(folder, DOCK_LIBRARY_NAME, bytes, size);
    (void)HeapFree(GetProcessHeap(), 0U, bytes);
    return done;
}

// The folder of this program, without the backslash at its end.
static bool program_folder(wchar_t folder[MAX_PATH]) {
    const DWORD length = GetModuleFileNameW(NULL, folder, MAX_PATH);
    if (length == 0U || length >= MAX_PATH) {
        return false;
    }
    wchar_t *end = wcsrchr(folder, L'\\');
    if (end == NULL) {
        return false;
    }
    *end = L'\0';
    return true;
}

// Lays out the client's folder and the libraries beside this program.
static bool lay_out(const struct pp_stub_scenario *scenario, const wchar_t *folder) {
    wchar_t away[MAX_PATH];
    if (!program_folder(away) || CreateDirectoryW(folder, NULL) == FALSE ||
        !put_file(folder, PP_STUB_BESIDE_NAME, part_file, sizeof part_file) ||
        !put_file(away, PP_STUB_AWAY_NAME, part_file, sizeof part_file)) {
        return false;
    }
    // Without its part in its own folder the stub does not load, although the part is beside this
    // program, where Windows looks for a program's libraries first unless it is told not to.
    if (!put_file(pp_stub_scenario_is(scenario, "part_missing") ? away : folder, PP_STUB_PART_NAME,
                  part_file, sizeof part_file)) {
        return false;
    }
    if (pp_stub_scenario_is(scenario, "client_missing")) {
        return true;
    }
    if (pp_stub_scenario_is(scenario, "client_changed")) {
        return put_other_stub(folder, false);
    }
    if (pp_stub_scenario_is(scenario, "client_longer")) {
        return put_other_stub(folder, true);
    }
    if (pp_stub_scenario_is(scenario, "client_incomplete")) {
        return put_file(folder, DOCK_LIBRARY_NAME, incomplete_file, sizeof incomplete_file);
    }
    return put_file(folder, DOCK_LIBRARY_NAME, stub_file, sizeof stub_file);
}

// The argument behind --client, or NULL. The Dock host reads its arguments itself.
static const wchar_t *client_folder(int argc, wchar_t *const *argv) {
    for (int index = 1; index + 1 < argc; index++) {
        if (wcscmp(argv[index], L"--client") == 0) {
            return argv[index + 1];
        }
    }
    return NULL;
}

// Writes the size and the hash of a stub as --library takes them.
static void write_library(const struct dock_record *record, wchar_t text[LIBRARY_TEXT_MAX]) {
    static const wchar_t digits[] = L"0123456789abcdef";
    size_t used = (size_t)swprintf(text, LIBRARY_TEXT_MAX, L"%lu:", (unsigned long)record->size);
    for (size_t index = 0; index < DOCK_SHA256_SIZE; index++) {
        text[used] = digits[record->sha256[index] >> 4U];
        text[used + 1U] = digits[record->sha256[index] & 15U];
        used += 2U;
    }
    text[used] = L'\0';
}

enum dock_exit dock_test_run(struct dock_token *token, int argc, wchar_t *const *argv) {
    static const struct dock_record records[] = {
        {PP_STUB_SIZE, PP_STUB_SHA256, &pp_stub_port},
        {PP_STUB_INCOMPLETE_SIZE, PP_STUB_INCOMPLETE_SHA256, &pp_stub_port},
    };
    // The candidate port in a table of records, where it must never serve a session.
    static const struct dock_record partial[] = {
        {PP_STUB_SIZE, PP_STUB_SHA256, &dock_candidate_port},
    };
    static const struct dock_record_table table = {records, sizeof records / sizeof records[0]};
    static const struct dock_record_table partial_table = {partial, 1U};
    static const struct dock_observer observer = {observe_step, observe_end, names_module};

    guarded = token;
    guard_filter = SetUnhandledExceptionFilter(watch_filter);
    struct pp_test_run run = {"dockhost_test", 0U, false};
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    const wchar_t *folder = client_folder(argc, argv);
    if (!pp_test_check(&run, is_known(&scenario), "the scenario is known") ||
        !pp_test_check(&run, folder != NULL, "the arguments name the client's folder")) {
        return (enum dock_exit)pp_test_finish(&run, EXIT_SETUP);
    }
    if (folder == NULL ||
        !pp_test_check(&run, lay_out(&scenario, folder), "the client's folder is laid out")) {
        return (enum dock_exit)pp_test_finish(&run, EXIT_SETUP);
    }

    const struct dock_limits limits = limits_for(&scenario);
    const struct dock_host host = {
        take_test_token,
        take_test_session_end,
        pp_stub_scenario_is(&scenario, "port_partial") ? &partial_table : &table,
        &limits,
        &observer,
    };
    // Either comes back only when no library was loaded, after observe_end.
    if (dock_try_wanted(argc, argv)) {
        // A case cannot know the hash of the stub, which this build made, so it writes
        // "--library stub", for the file that its scenario lays out before it is changed.
        wchar_t library[LIBRARY_TEXT_MAX];
        write_library(&records[pp_stub_scenario_is(&scenario, "client_incomplete") ? 1 : 0],
                      library);
        wchar_t *arguments[ARGUMENTS_MAX] = {NULL};
        const int count = argc < ARGUMENTS_MAX ? argc : ARGUMENTS_MAX;
        for (int index = 0; index < count; index++) {
            arguments[index] = argv[index];
            if (index > 0 && wcscmp(argv[index - 1], L"--library") == 0 &&
                wcscmp(argv[index], L"stub") == 0) {
                arguments[index] = library;
            }
        }
        return dock_try_run(&host, token, count, arguments);
    }
    return dock_run(&host, token, argc, argv);
}
