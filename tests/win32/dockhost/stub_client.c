// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// dock_stub.dll and dock_stub_incomplete.dll: the stub client (stub_client.h). It prints each call
// that it gets on the standard output, so that a case's expected output holds the calls and their
// order. It plays the scenario of the case (stub_scenario.h). Nothing that it is asked is
// answered before it was given two rounds of callbacks, so a run that serves none never ends.
//
// dock_stub_incomplete.dll is built with PP_STUB_INCOMPLETE and lacks one export.

#define PP_STUB_CLIENT_BUILD
#include "stub_client.h"

#include <stdbool.h>
#include <stdlib.h>

#include "stub_faults.h"
#include "stub_part.h"
#include "stub_scenario.h"
#include "stub_session.h"
#include "test_output.h"

// How many rounds of callbacks come before an answer.
#define ROUNDS_BEFORE_ANSWER 2U

// The caller's limit for everything after the session's end, in milliseconds.
#define END_LIMIT 4000U

struct pp_stub {
    struct pp_stub_scenario scenario;
    // Rounds of callbacks since the last request or the last answer.
    unsigned rounds;
    bool served;
    bool license_asked;
    bool title_ran;
    bool end_said;
};

static void say(const char *text) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s", text);
}

static void say_app(const char *text, uint32_t app) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s %lu", text, (unsigned long)app);
}

static bool plays(const struct pp_stub *stub, const char *scenario) {
    return pp_stub_scenario_is(&stub->scenario, scenario);
}

// Never comes back, as a library that waits for something that does not come.
static void block(void) {
    for (;;) {
        Sleep(INFINITE);
    }
}

void pp_stub_end_session(void) {
    char name[PP_STUB_END_NAME_MAX];
    pp_stub_end_name(name);
    HANDLE event = OpenEventA(EVENT_MODIFY_STATE, FALSE, name);
    say(event == NULL ? "no event of the session's end" : "the session ends");
    if (event != NULL) {
        (void)SetEvent(event);
        (void)CloseHandle(event);
    }
}

// Whether the answer to the last request is due. A silent library never gets there.
static bool due(struct pp_stub *stub, const char *silent) {
    if (stub->rounds < ROUNDS_BEFORE_ANSWER || plays(stub, silent)) {
        return false;
    }
    stub->rounds = 0U;
    return true;
}

struct pp_stub *pp_stub_open(void) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    // The part that the loader had to find beside this library.
    say(pp_stub_part_answer() == PP_STUB_PART_ANSWER ? "open" : "open with a wrong part");
    if (pp_stub_scenario_is(&scenario, "open_blocks")) {
        block();
    }
    if (pp_stub_scenario_is(&scenario, "open_refused") ||
        pp_stub_scenario_is(&scenario, "open_refused_detach_blocks")) {
        return NULL;
    }
    const bool refused = pp_stub_scenario_is(&scenario, "end_in_open_refused");
    if (refused || pp_stub_scenario_is(&scenario, "end_in_open")) {
        pp_stub_end_session();
    }
    if (refused) {
        return NULL;
    }
    struct pp_stub *stub = calloc(1U, sizeof *stub);
    if (stub != NULL) {
        stub->scenario = scenario;
    }
    return stub;
}

// Whether a text is one of a session in the harness, by its length and by its place in the payload.
static bool is_session_text(const char *text, size_t length, size_t place) {
    if (strlen(text) != length) {
        return false;
    }
    for (size_t index = 0; index < length; index++) {
        const size_t letter =
            ((place + index) * PP_STUB_SESSION_TOKEN_STEP) % PP_STUB_SESSION_TOKEN_LETTERS;
        if (text[index] != (char)('A' + (int)letter)) {
            return false;
        }
    }
    return true;
}

// Says which text the library got, and never the text.
static void say_text(const char *what, const char *text, const char *of_the_test, size_t length,
                     size_t place) {
    struct pp_test_run run = {"stub", 0U, false};
    const char *whose = "another one";
    if (strcmp(text, of_the_test) == 0) {
        whose = "the one of the test";
    } else if (is_session_text(text, length, place)) {
        whose = "the one of the session";
    }
    pp_test_line(&run, "stub: sign-in with a %s: %s", what, whose);
}

// The caller's texts, not a copy, so that the end of the process can show whether they were
// overwritten.
static const char *callers_texts;
static size_t callers_length;

static DWORD WINAPI end_in_thread(void *parameter) {
    (void)parameter;
    ExitProcess(PP_STUB_OWN_CODE);
}

static DWORD WINAPI fault_in_thread(void *parameter) {
    (void)parameter;
    RaiseException(EXCEPTION_ACCESS_VIOLATION, 0U, 0U, NULL);
    return 0U;
}

// Ends the process inside the sign-in call, while the caller's buffer still holds the token.
static void end_during_sign_in(const struct pp_stub *stub) {
    if (plays(stub, "sign_in_exits") || plays(stub, "sign_in_exits_late")) {
        (void)end_in_thread(NULL);
    }
    if (plays(stub, "sign_in_faults")) {
        (void)fault_in_thread(NULL);
    }
    const bool exits = plays(stub, "sign_in_exits_in_thread");
    if (exits || plays(stub, "sign_in_faults_in_thread")) {
        (void)CreateThread(NULL, 0U, exits ? end_in_thread : fault_in_thread, NULL, 0U, NULL);
        block();
    }
}

// How long the caller has to overwrite its texts after the session's end, in milliseconds.
#define WIPE_TIME 2000U
#define WIPE_ROUND 10U

static bool texts_are_gone(void) {
    for (size_t index = 0; index < callers_length; index++) {
        if (((const volatile char *)callers_texts)[index] != '\0') {
            return false;
        }
    }
    return true;
}

// Ends the session inside the sign-in call, whose caller can do nothing until it returns.
static void end_session_during_sign_in(void) {
    pp_stub_end_session();
    bool gone = texts_are_gone();
    for (unsigned waited = 0U; !gone && waited < WIPE_TIME; waited += WIPE_ROUND) {
        Sleep(WIPE_ROUND);
        gone = texts_are_gone();
    }
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: the name and the token are gone during the call: %s",
                 pp_test_verdict(gone));
}

int pp_stub_sign_in(struct pp_stub *stub, const char *name, const char *token) {
    // The name begins behind the two lengths of the payload, and the token behind the name's zero.
    const size_t name_place = 2U * sizeof(uint32_t);
    callers_texts = name;
    callers_length = (size_t)(token - name) + strlen(token);
    say_text("name", name, PP_STUB_NAME, PP_STUB_SESSION_NAME_LENGTH, name_place);
    say_text("token", token, PP_STUB_TOKEN, PP_STUB_SESSION_TOKEN_LENGTH,
             name_place + PP_STUB_SESSION_NAME_LENGTH + 1U);
    if (plays(stub, "sign_in_blocks")) {
        block();
    }
    end_during_sign_in(stub);
    const bool blocks = plays(stub, "end_in_sign_in_blocks");
    const bool not_taken = plays(stub, "end_in_sign_in_not_taken");
    if (blocks || not_taken || plays(stub, "end_in_sign_in")) {
        end_session_during_sign_in();
    }
    if (blocks) {
        block();
    }
    if (not_taken || plays(stub, "sign_in_not_taken")) {
        return PP_STUB_NO;
    }
    stub->rounds = 0U;
    return PP_STUB_WAIT;
}

int pp_stub_sign_in_answer(struct pp_stub *stub) {
    if (plays(stub, "end_in_sign_in_answer")) {
        pp_stub_end_session();
        return PP_STUB_WAIT;
    }
    if (!due(stub, "sign_in_silent")) {
        return PP_STUB_WAIT;
    }
    if (plays(stub, "sign_in_refused")) {
        return PP_STUB_NO;
    }
    if (plays(stub, "sign_in_elsewhere")) {
        return PP_STUB_ELSEWHERE;
    }
    say("signed in");
    return PP_STUB_YES;
}

int pp_stub_license(struct pp_stub *stub, uint32_t app) {
    if (!stub->license_asked) {
        stub->license_asked = true;
        stub->rounds = 0U;
        say_app("license of app", app);
        if (plays(stub, "end_in_license") || plays(stub, "end_twice")) {
            pp_stub_end_session();
        }
    }
    if (!due(stub, "license_silent")) {
        return PP_STUB_WAIT;
    }
    if (plays(stub, "license_crashes")) {
        RaiseException(EXCEPTION_ACCESS_VIOLATION, 0U, 0U, NULL);
    }
    if (plays(stub, "license_unknown_answer")) {
        return PP_STUB_NONSENSE;
    }
    if (plays(stub, "end_in_sign_off_refused")) {
        return PP_STUB_NO;
    }
    return plays(stub, "license_refused") ? PP_STUB_NO : PP_STUB_YES;
}

int pp_stub_prepare(struct pp_stub *stub, uint32_t app) {
    say_app("prepare app", app);
    if (plays(stub, "end_in_prepare")) {
        pp_stub_end_session();
    }
    stub->rounds = 0U;
    return PP_STUB_WAIT;
}

int pp_stub_prepare_answer(struct pp_stub *stub) {
    if (!due(stub, "prepare_silent")) {
        return PP_STUB_WAIT;
    }
    if (plays(stub, "prepare_refused")) {
        return PP_STUB_NO;
    }
    say("prepared");
    if (plays(stub, "end_before_launch")) {
        // The last request before the launch succeeds, and the launch may not follow.
        pp_stub_end_session();
    }
    return PP_STUB_YES;
}

#ifndef PP_STUB_INCOMPLETE
// Whether Windows finds a library by its bare name, as a client that loads one at run time asks.
static const char *found(const wchar_t *name) {
    HMODULE library = LoadLibraryW(name);
    if (library == NULL) {
        return "not found";
    }
    (void)FreeLibrary(library);
    return "found";
}

// The stub starts no program: the launch is only recorded.
int pp_stub_launch(struct pp_stub *stub, uint32_t app) {
    say_app("launch app", app);
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: a library of the client's folder: %s", found(PP_STUB_BESIDE_NAME));
    pp_test_line(&run, "stub: a library of the program's folder: %s", found(PP_STUB_AWAY_NAME));
    if (plays(stub, "end_in_launch")) {
        // As when the session ends between the caller's last check and this call.
        pp_stub_end_session();
    }
    stub->rounds = 0U;
    return plays(stub, "launch_not_taken") ? PP_STUB_NO : PP_STUB_WAIT;
}
#endif

int pp_stub_title(struct pp_stub *stub) {
    if (stub->title_ran) {
        if (plays(stub, "end_in_title")) {
            // The title still runs for this library, which is asked again when nobody notices.
            if (!stub->end_said) {
                stub->end_said = true;
                pp_stub_end_session();
            }
            return PP_STUB_YES;
        }
        if (plays(stub, "end_by_harness")) {
            // Only the end of the session ends this title.
            return PP_STUB_YES;
        }
        if (!due(stub, "")) {
            return PP_STUB_YES;
        }
        say("the title has ended");
        return PP_STUB_ENDED;
    }
    if (!due(stub, "launch_silent")) {
        return PP_STUB_WAIT;
    }
    if (plays(stub, "launch_refused")) {
        return PP_STUB_NO;
    }
    stub->title_ran = true;
    say("the title runs");
    return PP_STUB_YES;
}

void pp_stub_serve(struct pp_stub *stub) {
    if (!stub->served) {
        stub->served = true;
        say("first round of callbacks");
    }
    stub->rounds++;
}

void pp_stub_sign_off(struct pp_stub *stub) {
    say("sign-off");
    const bool blocks = plays(stub, "end_in_sign_off_blocks");
    if (blocks || plays(stub, "end_in_sign_off") || plays(stub, "end_in_sign_off_refused") ||
        plays(stub, "end_twice")) {
        pp_stub_end_session();
    }
    if (blocks) {
        block();
    }
    if (plays(stub, "sign_off_blocks")) {
        block();
    }
}

int pp_stub_close(struct pp_stub *stub) {
    say("close");
    if (plays(stub, "end_in_close_blocks")) {
        pp_stub_end_session();
        block();
    }
    if (plays(stub, "end_at_limit")) {
        // Comes back at about the caller's limit, where its two threads both want to end the
        // process.
        pp_stub_end_session();
        Sleep(END_LIMIT);
    }
    if (plays(stub, "close_blocks")) {
        block();
    }
    const int answer = plays(stub, "close_refused") ? PP_STUB_NO : PP_STUB_YES;
    free(stub);
    return answer;
}

// The modes of try.h. The object holds the address of the table and nothing else.
static uintptr_t table[PP_STUB_ENTRIES];
static const uintptr_t *object;

static uint64_t other_entry(void) {
    say("another entry of the table is called");
    return 0U;
}

// Writes until nobody takes it any more, and then hangs in the write, which keeps every other write
// to the same output waiting too.
static DWORD WINAPI fill_output(void *parameter) {
    (void)parameter;
    static const char text[] = "................................";
    HANDLE output = GetStdHandle(STD_OUTPUT_HANDLE);
    DWORD written = 0;
    while (WriteFile(output, text, sizeof text - 1U, &written, NULL) != FALSE) {
    }
    return 0U;
}

// How long the filling thread gets before this library answers, in milliseconds.
#define FILL_TIME 1000U

// The faults of a scenario in the last call of the modes of try.h.
static void fault_in_close(const struct pp_stub_scenario *scenario) {
    if (pp_stub_scenario_is(scenario, "close_faults")) {
        RaiseException(EXCEPTION_ACCESS_VIOLATION, 0U, 0U, NULL);
    }
    if (pp_stub_scenario_is(scenario, "close_calls_nothing")) {
        pp_stub_call_nothing();
    }
    if (pp_stub_scenario_is(scenario, "close_overflows")) {
        pp_stub_overflow();
    }
    if (pp_stub_scenario_is(scenario, "close_faults_handled")) {
        pp_stub_fault_often();
    }
}

// The upper bytes of the answer are noise, as Windows allows for an answer of one byte.
static uint64_t end_entry(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    const uint64_t noise = 0xA5A5A5A5A5A5A500U;
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    const bool zeros = (first | second | third) == 0U;
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: close, on the object: %s, with zeros: %s",
                 pp_test_verdict(self == (const void *)&object), pp_test_verdict(zeros));
    if (pp_stub_session_is_open()) {
        // A client whose pipe is open does not end.
        say("the pipe is open");
        return pp_stub_scenario_is(&scenario, "close_open_yes") ? noise + 1U : noise;
    }
    if (pp_stub_scenario_is(&scenario, "close_blocks")) {
        block();
    }
    fault_in_close(&scenario);
    if (pp_stub_scenario_is(&scenario, "output_filled")) {
        (void)fill_output(NULL);
    }
    if (pp_stub_scenario_is(&scenario, "output_filled_aside")) {
        // The caller goes on and gets stuck in its own next line.
        HANDLE thread = CreateThread(NULL, 0U, fill_output, NULL, 0U, NULL);
        Sleep(FILL_TIME);
        if (thread != NULL) {
            (void)CloseHandle(thread);
        }
    }
    return pp_stub_scenario_is(&scenario, "close_refused") ? noise : noise + 1U;
}

#ifndef PP_STUB_INCOMPLETE
void pp_stub_message_done(uint64_t pipe, uint64_t second, uint64_t third, uint64_t fourth) {
    if (pp_stub_session_is_open()) {
        pp_stub_session_message_done(pipe, second, third, fourth);
        return;
    }
    say("a function that is only looked for is called");
}
#endif

uint64_t pp_stub_message(uint64_t pipe, void *block, uint64_t third, uint64_t fourth) {
    if (pp_stub_session_is_open()) {
        return pp_stub_session_message(pipe, block, third, fourth);
    }
    say("a function that is only looked for is called");
    return 0U;
}

// Gives the object that the scenario wants. Its table lies inside this library, but in one.
static void *make_object(const struct pp_stub_scenario *scenario) {
    static uintptr_t *elsewhere;
    const char *image = (const char *)GetModuleHandleW(L"steamclient64.dll");
    const uintptr_t start = (uintptr_t)image;
    const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)image;
    const IMAGE_NT_HEADERS64 *headers = (const IMAGE_NT_HEADERS64 *)(image + dos->e_lfanew);
    for (size_t entry = 0; entry < PP_STUB_ENTRIES; entry++) {
        table[entry] = (uintptr_t)other_entry;
    }
    pp_stub_session_fill(table, (const void *)&object);
    table[PP_STUB_END_ENTRY] = (uintptr_t)end_entry;
    if (pp_stub_scenario_is(scenario, "close_jumps_nowhere")) {
        // The call of the last function itself goes nowhere, with the caller's address on top.
        table[PP_STUB_END_ENTRY] = (uintptr_t)pp_stub_jump_nowhere;
    }
    object = table;
    if (pp_stub_scenario_is(scenario, "object_unreadable")) {
        return VirtualAlloc(NULL, 1U, MEM_COMMIT | MEM_RESERVE, PAGE_NOACCESS);
    }
    if (pp_stub_scenario_is(scenario, "table_elsewhere")) {
        // The same table, on the heap: every entry is right, and only its place is wrong.
        elsewhere = malloc(sizeof table);
        if (elsewhere != NULL) {
            memcpy(elsewhere, table, sizeof table);
            object = elsewhere;
        }
    }
    // Another library, the last byte before this one, and the first byte after it.
    if (pp_stub_scenario_is(scenario, "entry_first_elsewhere")) {
        table[0] = (uintptr_t)GetTickCount64;
    } else if (pp_stub_scenario_is(scenario, "entry_middle_elsewhere")) {
        table[PP_STUB_END_ENTRY / 2] = start - 1U;
    } else if (pp_stub_scenario_is(scenario, "entry_last_elsewhere")) {
        table[PP_STUB_END_ENTRY] = start + headers->OptionalHeader.SizeOfImage;
    }
    // This library's data in the middle of the table, and behind a table that is one entry shorter.
    if (pp_stub_scenario_is(scenario, "entry_in_data")) {
        table[PP_STUB_END_ENTRY / 2] = (uintptr_t)&object;
    } else if (pp_stub_scenario_is(scenario, "table_short")) {
        table[PP_STUB_END_ENTRY] = (uintptr_t)table;
    }
    return (void *)&object;
}

void *pp_stub_interface(const char *name, uint32_t *failure) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    say(*failure == 0U ? "open" : "open with a failure code that is not 0");
    if (pp_stub_scenario_is(&scenario, "open_blocks")) {
        block();
    }
    if (strcmp(name, PP_STUB_OBJECT_NAME) != 0) {
        *failure = PP_STUB_FAILURE_NAME;
        return NULL;
    }
    if (pp_stub_scenario_is(&scenario, "open_refused") ||
        pp_stub_scenario_is(&scenario, "open_refused_detach_blocks")) {
        *failure = PP_STUB_FAILURE_NONE;
        return NULL;
    }
    return make_object(&scenario);
}

// What the library sees of the end. A run that the Dock host ends lets it see nothing at all.
static void detach(DWORD reason) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    if (pp_stub_scenario_is(&scenario, "detach_blocks") ||
        pp_stub_scenario_is(&scenario, "open_refused_detach_blocks")) {
        block();
    }
    if (pp_stub_scenario_is(&scenario, "detach_changes_code")) {
        (void)TerminateProcess(GetCurrentProcess(), PP_STUB_OWN_CODE);
    }
    if (reason == DLL_PROCESS_DETACH && callers_texts != NULL) {
        bool gone = true;
        for (size_t index = 0; index < callers_length; index++) {
            if (callers_texts[index] != '\0') {
                gone = false;
            }
        }
        struct pp_test_run run = {"stub", 0U, false};
        pp_test_line(&run, "stub: the name and the token are gone when the process ends: %s",
                     pp_test_verdict(gone));
        (void)pp_test_finish(&run, 0);
    }
}

// The C runtime calls it by name.
// NOLINTNEXTLINE(misc-use-internal-linkage)
BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved) {
    (void)instance;
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        // The first code of the library that runs: a refused library never prints it.
        say("loaded");
        const struct pp_stub_scenario scenario = pp_stub_scenario_read();
        if (pp_stub_scenario_is(&scenario, "load_blocks")) {
            // Under the loader's lock, where only TerminateProcess ends the process.
            block();
        }
        const bool blocks = pp_stub_scenario_is(&scenario, "end_in_load_blocks");
        if (blocks || pp_stub_scenario_is(&scenario, "end_in_load")) {
            pp_stub_end_session();
        }
        if (blocks) {
            block();
        }
        // Windows' loader catches the fault and only says that the load failed.
        if (pp_stub_scenario_is(&scenario, "load_faults")) {
            pp_stub_write_nowhere();
        }
        if (pp_stub_scenario_is(&scenario, "load_refused")) {
            return FALSE;
        }
    } else if (reason != DLL_THREAD_ATTACH) {
        detach(reason);
    }
    return TRUE;
}
