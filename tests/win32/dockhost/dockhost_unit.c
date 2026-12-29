// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// dockhost_unit.exe: the parts of the Dock host that decide something without a client: its
// SHA-256, its arguments, its limits, its watch, the guard of an object, the empty table of the
// program that ships, and the port to the token. With the argument "third" it runs the checks of
// third_unit.c instead.

#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include "arguments.h"
#include "library.h"
#include "object_check.h"
#include "payload.h"
#include "records.h"
#include "report.h"
#include "sha256.h"
#include "steps.h"
#include "test_output.h"
#include "third_unit.h"
#include "token.h"
#include "try.h"
#include "watch.h"

// The most arguments of a case, with the program's name.
#define ARGUMENTS_MAX 9

static bool is_false(bool value) {
    if (value) {
        return false;
    }
    return true;
}

// Whether the digest of count copies of text, added part bytes at a time, reads as hex.
static bool hashes_to(const char *text, size_t count, size_t part, const char *hex) {
    struct dock_sha256 hash;
    dock_sha256_start(&hash);
    const size_t length = strlen(text);
    for (size_t copy = 0; copy < count; copy++) {
        for (size_t offset = 0; offset < length; offset += part) {
            size_t size = length - offset;
            if (size > part) {
                size = part;
            }
            dock_sha256_add(&hash, (const uint8_t *)text + offset, size);
        }
    }
    uint8_t digest[DOCK_SHA256_SIZE];
    dock_sha256_finish(&hash, digest);
    static const char digits[] = "0123456789abcdef";
    for (size_t index = 0; index < DOCK_SHA256_SIZE; index++) {
        if (hex[2U * index] != digits[digest[index] >> 4U] ||
            hex[(2U * index) + 1U] != digits[digest[index] & 15U]) {
            return false;
        }
    }
    return hex[(size_t)2U * DOCK_SHA256_SIZE] == '\0';
}

// The example messages of NIST for FIPS 180-4, the empty message and a million times "a".
static void check_sha256(struct pp_test_run *run) {
    const unsigned before = run->failures;
    static const char two_blocks[] = "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq";
    static const char two_blocks_hash[] =
        "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1";
    (void)pp_test_check(
        run,
        hashes_to("", 1U, 1U, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
        "the empty message");
    (void)pp_test_check(
        run,
        hashes_to("abc", 1U, 3U,
                  "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),
        "\"abc\"");
    for (size_t part = 1U; part <= sizeof two_blocks; part++) {
        (void)pp_test_check(run, hashes_to(two_blocks, 1U, part, two_blocks_hash),
                            "the message of two blocks, in parts");
    }
    (void)pp_test_check(
        run,
        hashes_to("aaaaaaaaaa", 100000U, 10U,
                  "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0"),
        "a million times \"a\"");
    pp_test_line(run, "dockhost_unit: SHA-256: %s", pp_test_verdict(run->failures == before));
}

struct argument_case {
    const char *what;
    const wchar_t *arguments[ARGUMENTS_MAX];
    bool accepted;
};

#define FOLDER L"C:\\Client"
#define MODE L"--second-round"
// A hash without its first digit, which is 0: the bytes 0x07, 0x0f, 0x17 and so on up to 0xff.
#define HASH_REST L"70f171f272f373f474f575f676f777f878f979fa7afb7bfc7cfd7dfe7eff7ff"

static const wchar_t library[] = L"1:0" HASH_REST;
static const wchar_t largest_library[] = L"18446744073709551615:0" HASH_REST;

// Makes an argument vector of a case and returns its length.
static int fill(wchar_t *argv[ARGUMENTS_MAX + 1], const wchar_t *const arguments[ARGUMENTS_MAX]) {
    argv[0] = (wchar_t *)L"dockhost.exe";
    int argc = 1;
    while (argc <= ARGUMENTS_MAX && arguments[argc - 1] != NULL) {
        argv[argc] = (wchar_t *)arguments[argc - 1];
        argc++;
    }
    return argc;
}

static void check_arguments(struct pp_test_run *run) {
    static const struct argument_case cases[] = {
        {"the two that are needed", {L"--app", L"10", L"--client", FOLDER}, true},
        {"any order", {L"--prepare", L"--client", FOLDER, L"--app", L"10"}, true},
        {"the largest app ID", {L"--app", L"4294967295", L"--client", FOLDER}, true},
        {
            "a folder with spaces and dots",
            {L"--app", L"1", L"--client", L"c:\\Program Files (x86)\\a.b\\..c"},
            true,
        },
        {"a backslash at the folder's end", {L"--app", L"1", L"--client", FOLDER L"\\"}, true},
        {"no argument", {NULL}, false},
        {"no app", {L"--client", FOLDER}, false},
        {"no folder", {L"--app", L"10"}, false},
        {"an app without a value", {L"--client", FOLDER, L"--app"}, false},
        {"a folder without a value", {L"--app", L"10", L"--client"}, false},
        {"the app twice", {L"--app", L"10", L"--app", L"10", L"--client", FOLDER}, false},
        {"the folder twice", {L"--app", L"1", L"--client", FOLDER, L"--client", FOLDER}, false},
        {
            "--prepare twice",
            {L"--app", L"1", L"--client", FOLDER, L"--prepare", L"--prepare"},
            false,
        },
        {"an unknown switch", {L"--app", L"1", L"--client", FOLDER, L"--verbose"}, false},
        {
            "the mode of the device test build",
            {L"--app", L"1", L"--client", FOLDER, L"--try"},
            false,
        },
        {"the mode alone", {L"--try", L"--client", FOLDER}, false},
        {"an unknown name", {L"--app", L"1", L"--client", FOLDER, L"--limit", L"1"}, false},
        {"another case", {L"--APP", L"1", L"--client", FOLDER}, false},
        {"a value that stands alone", {L"--app", L"1", L"--client", FOLDER, L"x"}, false},
        {"an empty argument", {L"--app", L"1", L"--client", FOLDER, L""}, false},
        {"the app 0", {L"--app", L"0", L"--client", FOLDER}, false},
        {"a leading zero", {L"--app", L"010", L"--client", FOLDER}, false},
        {"an empty app", {L"--app", L"", L"--client", FOLDER}, false},
        {"a sign", {L"--app", L"+1", L"--client", FOLDER}, false},
        {"a negative app", {L"--app", L"-1", L"--client", FOLDER}, false},
        {"a space", {L"--app", L"1 ", L"--client", FOLDER}, false},
        {"a hexadecimal app", {L"--app", L"0x10", L"--client", FOLDER}, false},
        {"an app above 32 bits", {L"--app", L"4294967296", L"--client", FOLDER}, false},
        {"an app above 64 bits", {L"--app", L"18446744073709551617", L"--client", FOLDER}, false},
        {"an empty folder", {L"--app", L"1", L"--client", L""}, false},
        {"a relative folder", {L"--app", L"1", L"--client", L"Client"}, false},
        {"a folder of the current drive", {L"--app", L"1", L"--client", L"\\Client"}, false},
        {"a folder relative to a drive", {L"--app", L"1", L"--client", L"C:Client"}, false},
        {"a network folder", {L"--app", L"1", L"--client", L"\\\\host"}, false},
        {"a device path", {L"--app", L"1", L"--client", L"\\\\?\\C:\\Client"}, false},
        {"a forward slash", {L"--app", L"1", L"--client", L"C:/Client"}, false},
        {"a part \"..\"", {L"--app", L"1", L"--client", L"C:\\a\\..\\Client"}, false},
        {"a part \".\" at the end", {L"--app", L"1", L"--client", L"C:\\a\\."}, false},
        {"a stream name", {L"--app", L"1", L"--client", L"C:\\a:b"}, false},
        {"a control character", {L"--app", L"1", L"--client", L"C:\\a\nb"}, false},
    };
    const unsigned before = run->failures;
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        wchar_t *argv[ARGUMENTS_MAX + 1];
        const int argc = fill(argv, cases[index].arguments);
        struct dock_arguments arguments;
        (void)pp_test_check(run,
                            dock_arguments_read(argc, argv, &arguments) == cases[index].accepted,
                            cases[index].what);
    }

    wchar_t folder[DOCK_CLIENT_FOLDER_MAX + 2U];
    wmemset(folder, L'a', DOCK_CLIENT_FOLDER_MAX + 1U);
    wmemcpy(folder, L"C:\\", 3U);
    folder[DOCK_CLIENT_FOLDER_MAX + 1U] = L'\0';
    wchar_t *argv[] = {
        (wchar_t *)L"",      (wchar_t *)L"--client",   folder,
        (wchar_t *)L"--app", (wchar_t *)L"4294967295",
    };
    struct dock_arguments arguments;
    (void)pp_test_check(run, is_false(dock_arguments_read(5, argv, &arguments)),
                        "a folder that is too long");
    folder[DOCK_CLIENT_FOLDER_MAX] = L'\0';
    (void)pp_test_check(run, dock_arguments_read(5, argv, &arguments), "the longest folder");
    (void)pp_test_check(run, arguments.app == UINT32_MAX, "the app ID is what was given");
    (void)pp_test_check(run, arguments.client_folder == folder, "the folder is what was given");
    (void)pp_test_check(run, is_false(arguments.prepare), "no preparation unless it is asked for");
    pp_test_line(run, "dockhost_unit: arguments: %s", pp_test_verdict(run->failures == before));
}

// The malformed values of --library, each as what stands before a hash without its first digit, and
// whether that hash follows.
static void check_library_values(struct pp_test_run *run) {
    static const struct {
        const char *what;
        const wchar_t *start;
        bool hash;
    } cases[] = {
        {"an empty library", L"", false},
        {"a size alone", L"1", false},
        {"no hash", L"1:", false},
        {"a hash that is too short", L"1:0123456789abcdef", false},
        {"no size", L":0", true},
        {"no colon", L"0", true},
        {"the size 0", L"0:0", true},
        {"a size with a leading zero", L"01:0", true},
        {"a negative size", L"-1:0", true},
        {"a size above 64 bits", L"18446744073709551616:0", true},
        {"a hash that is too long", L"1:00", true},
        {"a hash without a digit", L"1:", true},
        {"a hash in capitals", L"1:A", true},
        {"a hash with another letter", L"1:g", true},
        {"a space", L"1: ", true},
    };
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        wchar_t value[MAX_PATH] = L"";
        wcscat(value, cases[index].start);
        if (cases[index].hash) {
            wcscat(value, HASH_REST);
        }
        wchar_t *argv[] = {
            (wchar_t *)L"",    (wchar_t *)L"--try",     (wchar_t *)L"--client",
            (wchar_t *)FOLDER, (wchar_t *)L"--library", value,
        };
        struct dock_try_arguments arguments;
        (void)pp_test_check(run, is_false(dock_try_read(6, argv, &arguments)), cases[index].what);
    }
}

// The arguments of the mode that only device test builds have.
static void check_try_arguments(struct pp_test_run *run) {
    static const struct argument_case cases[] = {
        {"the three that are needed", {L"--try", L"--client", FOLDER, L"--library", library}, true},
        {"another order", {L"--library", library, L"--client", FOLDER, L"--try"}, true},
        {"no folder", {L"--try", L"--library", library}, false},
        {"no library", {L"--try", L"--client", FOLDER}, false},
        {"a library without a value", {L"--try", L"--client", FOLDER, L"--library"}, false},
        {"no --try", {L"--client", FOLDER, L"--library", library}, false},
        {"--try twice", {L"--try", L"--try", L"--client", FOLDER, L"--library", library}, false},
        {
            "the folder twice",
            {L"--try", L"--library", library, L"--client", FOLDER, L"--client", FOLDER},
            false,
        },
        {
            "the library twice",
            {L"--try", L"--client", FOLDER, L"--library", library, L"--library", library},
            false,
        },
        {"a relative folder", {L"--try", L"--library", library, L"--client", L"Client"}, false},
        {"--try as the folder", {L"--library", library, L"--client", L"--try"}, false},
        {"an app", {L"--try", L"--client", FOLDER, L"--library", library, L"--app", L"10"}, false},
        {
            "the preparation",
            {L"--try", L"--client", FOLDER, L"--library", library, L"--prepare"},
            false,
        },
        {"an unknown switch", {L"--try", L"--client", FOLDER, L"--library", library, L"-v"}, false},
    };
    const unsigned before = run->failures;
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        wchar_t *argv[ARGUMENTS_MAX + 1];
        const int argc = fill(argv, cases[index].arguments);
        struct dock_try_arguments arguments;
        (void)pp_test_check(run, dock_try_read(argc, argv, &arguments) == cases[index].accepted,
                            cases[index].what);
    }
    check_library_values(run);

    // The largest size, and a hash whose bytes all differ.
    wchar_t *argv[] = {
        (wchar_t *)L"",    (wchar_t *)L"--try",     (wchar_t *)L"--client",
        (wchar_t *)FOLDER, (wchar_t *)L"--library", (wchar_t *)largest_library,
    };
    struct dock_try_arguments arguments;
    (void)pp_test_check(run, dock_try_read(6, argv, &arguments), "the largest size");
    (void)pp_test_check(run, arguments.size == UINT64_MAX, "the size is what was given");
    for (size_t index = 0; index < DOCK_SHA256_SIZE; index++) {
        (void)pp_test_check(run, arguments.sha256[index] == (index * 8U) + 7U,
                            "the hash is what was given");
    }
    pp_test_line(run, "dockhost_unit: arguments of the first round: %s",
                 pp_test_verdict(run->failures == before));
}

// The arguments of the second round, which are those of the first one and the build's number.
static void check_second_round_arguments(struct pp_test_run *run) {
    static const struct argument_case cases[] = {
        {
            "the four that are needed",
            {MODE, L"--client", FOLDER, L"--library", library, L"--build", L"1700000001"},
            true,
        },
        {
            "another order",
            {L"--build", L"1", L"--library", library, L"--client", FOLDER, MODE},
            true,
        },
        {"no build", {MODE, L"--client", FOLDER, L"--library", library}, false},
        {"no folder", {MODE, L"--library", library, L"--build", L"1"}, false},
        {"no library", {MODE, L"--client", FOLDER, L"--build", L"1"}, false},
        {
            "no mode",
            {L"--client", FOLDER, L"--library", library, L"--build", L"1"},
            false,
        },
        {
            "a build for the first round",
            {L"--try", L"--client", FOLDER, L"--library", library, L"--build", L"1"},
            false,
        },
        {
            "both modes",
            {MODE, L"--client", FOLDER, L"--library", library, L"--build", L"1", L"--try"},
            false,
        },
        {
            "the mode twice",
            {MODE, L"--client", FOLDER, L"--library", library, L"--build", L"1", MODE},
            false,
        },
        {
            "a build without a value",
            {MODE, L"--client", FOLDER, L"--library", library, L"--build"},
            false,
        },
    };
    static const struct {
        const wchar_t *text;
        uint64_t number;
    } builds[] = {
        {L"1", 1U},
        {L"18446744073709551615", UINT64_MAX},
        // These are none.
        {L"18446744073709551616", 0U},
        {L"0", 0U},
        {L"01", 0U},
        {L"-1", 0U},
        {L"1 ", 0U},
        {L"1a", 0U},
        {L"", 0U},
    };
    const unsigned before = run->failures;
    struct dock_try_arguments arguments;
    wchar_t *argv[ARGUMENTS_MAX + 1];
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        const int argc = fill(argv, cases[index].arguments);
        (void)pp_test_check(run, dock_try_read(argc, argv, &arguments) == cases[index].accepted,
                            cases[index].what);
        if (cases[index].accepted) {
            (void)pp_test_check(run, arguments.mode == DOCK_TRY_SECOND,
                                "the mode is the second round");
        }
    }
    for (size_t index = 0; index < sizeof builds / sizeof builds[0]; index++) {
        const wchar_t *const texts[ARGUMENTS_MAX] = {
            MODE, L"--client", FOLDER, L"--library", library, L"--build", builds[index].text,
        };
        const int argc = fill(argv, texts);
        const bool accepted = dock_try_read(argc, argv, &arguments);
        const bool is_number = builds[index].number != 0U;
        (void)pp_test_check(run, accepted == is_number, "a build's number");
        if (accepted) {
            (void)pp_test_check(run, arguments.build == builds[index].number,
                                "the build is what was given");
        }
    }
    pp_test_line(run, "dockhost_unit: arguments of the second round: %s",
                 pp_test_verdict(run->failures == before));
}

// The limits of docs/design/dock-host.md section 4.3.
static void check_limits(struct pp_test_run *run) {
    const struct dock_limits *limits = &dock_product_limits;
    pp_test_line(run,
                 "dockhost_unit: limits in seconds: library %lu, sign-in %lu, license %lu, "
                 "prepare %lu, launch %lu, sign-off %lu, a call of a round %lu, "
                 "end of a round %lu, second round %lu, wait %lu",
                 limits->library / 1000U, limits->sign_in / 1000U, limits->license / 1000U,
                 limits->prepare / 1000U, limits->launch / 1000U, limits->sign_off / 1000U,
                 limits->try_round / 1000U, limits->try_end / 1000U, limits->second_round / 1000U,
                 limits->try_wait / 1000U);
}

// Long enough that no limit of this check runs out.
#define WATCH_LONG 600000U
#define WATCH_LONGER 900000U
// How often the checks of the watch look for what its thread does, a millisecond or more apart.
#define WATCH_ROUNDS 5000U
// A nap that the clock of GetTickCount64 notices, in milliseconds.
#define WATCH_NAP 50U

// The limit and the code of a session's end stand, whatever the steps ask for after it.
// A code that was decided before the session ended stands, and so does its limit.
static void check_decided_code(struct pp_test_run *run) {
    static struct dock_watch watch;
    static struct dock_token token;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, event != NULL, "the event of the decided code") ||
        !pp_test_check(run, dock_watch_start(&watch, &token, NULL), "its watch starts")) {
        return;
    }
    dock_watch_follow(&watch, event, WATCH_LONG);
    (void)pp_test_check(
        run, dock_watch_leave(&watch, WATCH_LONGER, DOCK_EXIT_NO_LICENSE) == DOCK_EXIT_NO_LICENSE,
        "the decided code");
    const ULONGLONG deadline = watch.deadline;
    (void)SetEvent(event);
    (void)pp_test_check(run, dock_watch_pause(&watch, WATCH_LONG), "the session ends after it");
    (void)pp_test_check(run, watch.code == DOCK_EXIT_NO_LICENSE, "the decided code stands");
    (void)pp_test_check(run, watch.deadline == deadline, "its limit stands");
}

// The session ends in the moment in which the limit of a step is over: the watch must not end the
// process with the code of the step, which would end this program too.
static void check_end_at_a_limit(struct pp_test_run *run) {
    static struct dock_watch watch;
    static struct dock_token token;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, event != NULL, "the event at a limit") ||
        !pp_test_check(run, dock_watch_start(&watch, &token, NULL), "its watch starts")) {
        return;
    }
    dock_watch_follow(&watch, event, WATCH_LONG);
    // With the lock held the thread gets no further than its wait, which "wake" ends first.
    AcquireSRWLockExclusive(&watch.lock);
    watch.code = DOCK_EXIT_LICENSE_TIMEOUT;
    watch.deadline = 0U;
    watch.armed = true;
    (void)SetEvent(watch.wake);
    (void)SetEvent(event);
    ReleaseSRWLockExclusive(&watch.lock);
    bool ending = false;
    for (unsigned round = 0U; round < WATCH_ROUNDS && !ending; round++) {
        Sleep(1U);
        AcquireSRWLockExclusive(&watch.lock);
        ending = watch.ending;
        ReleaseSRWLockExclusive(&watch.lock);
    }
    (void)pp_test_check(run, ending, "the watch sees the end at a limit");
    (void)pp_test_check(run, watch.code == DOCK_EXIT_OK, "the code of an end at a limit");
}

// An event that cannot be waited for is dropped. The thread would else never sleep again.
static void check_unusable_event(struct pp_test_run *run) {
    static struct dock_watch watch;
    static struct dock_token token;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    HANDLE unusable = NULL;
    if (!pp_test_check(run,
                       DuplicateHandle(GetCurrentProcess(), event, GetCurrentProcess(), &unusable,
                                       EVENT_MODIFY_STATE, FALSE, 0U) != 0,
                       "the unusable event") ||
        !pp_test_check(run, dock_watch_start(&watch, &token, NULL), "its watch starts")) {
        return;
    }
    dock_watch_follow(&watch, unusable, WATCH_LONG);
    bool dropped = false;
    for (unsigned round = 0U; round < WATCH_ROUNDS && !dropped; round++) {
        Sleep(1U);
        AcquireSRWLockExclusive(&watch.lock);
        dropped = watch.session_end == NULL;
        ReleaseSRWLockExclusive(&watch.lock);
    }
    (void)pp_test_check(run, dropped, "an unusable event is dropped");
}

static void check_watch(struct pp_test_run *run) {
    static struct dock_watch watch;
    static struct dock_token token;
    const unsigned before = run->failures;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, event != NULL, "the event") ||
        !pp_test_check(run, dock_watch_start(&watch, &token, NULL), "the watch starts")) {
        return;
    }
    dock_watch_follow(&watch, event, WATCH_LONG);
    dock_watch_arm(&watch, WATCH_LONGER, DOCK_EXIT_LICENSE_TIMEOUT);
    (void)pp_test_check(run, is_false(dock_watch_pause(&watch, 1U)), "the session goes on");
    (void)pp_test_check(run, dock_watch_since_end(&watch) == 0U, "no time since an end");
    token.bytes[0] = 'x';
    (void)SetEvent(event);
    (void)pp_test_check(run, dock_watch_pause(&watch, WATCH_LONG), "the session ends");
    (void)pp_test_check(run, token.bytes[0] == '\0', "the token is gone when the pause is over");
    const ULONGLONG deadline = watch.deadline;
    (void)pp_test_check(run, deadline <= GetTickCount64() + WATCH_LONG, "the limit of the end");
    dock_watch_arm(&watch, WATCH_LONGER, DOCK_EXIT_LICENSE_TIMEOUT);
    dock_watch_disarm(&watch);
    (void)SetEvent(event);
    (void)pp_test_check(run, dock_watch_pause(&watch, WATCH_LONG), "the session still ends");
    (void)pp_test_check(
        run, dock_watch_leave(&watch, WATCH_LONGER, DOCK_EXIT_NO_LICENSE) == DOCK_EXIT_OK,
        "the code of the end");
    (void)pp_test_check(run, watch.armed, "the limit is not taken away");
    (void)pp_test_check(run, watch.deadline == deadline, "the limit is not moved");
    // The end is one limit before the deadline, and the time since then goes on.
    Sleep(WATCH_NAP);
    const ULONGLONG passed = GetTickCount64() + WATCH_LONG - deadline;
    const DWORD since_end = dock_watch_since_end(&watch);
    (void)pp_test_check(run, passed != 0U, "some time after the end");
    (void)pp_test_check(run, since_end >= passed, "the time since the end");
    (void)pp_test_check(run, since_end <= GetTickCount64() + WATCH_LONG - deadline,
                        "no more time than that since the end");
    check_decided_code(run);
    check_end_at_a_limit(run);
    check_unusable_event(run);
    pp_test_line(run, "dockhost_unit: the watch at the session's end: %s",
                 pp_test_verdict(run->failures == before));
}

// Whether a file can be opened with an access right, by somebody who shares everything.
static bool opens_with(const wchar_t *path, DWORD access) {
    HANDLE file = CreateFileW(path, access, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                              NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    (void)CloseHandle(file);
    return true;
}

// The program that ships refuses every library: here this program itself, under the library's name.
static void check_product_table(struct pp_test_run *run) {
    const unsigned before = run->failures;
    (void)pp_test_check(run, dock_product_records.count == 0U, "the product's table is empty");
    wchar_t folder[MAX_PATH] = L"";
    wchar_t source[MAX_PATH] = L"";
    const DWORD length = GetModuleFileNameW(NULL, folder, MAX_PATH);
    (void)pp_test_check(run, length < DOCK_CLIENT_FOLDER_MAX, "the program's path fits");
    wmemcpy(source, folder, MAX_PATH);
    // "...\dockhost_unit.exe" becomes the folder "...\dockhost_unit".
    folder[length - 4U] = L'\0';
    struct dock_library library;
    (void)pp_test_check(
        run, dock_library_open(folder, &dock_product_records, &library) == DOCK_EXIT_CLIENT_MISSING,
        "a folder that is not there");
    dock_library_close(&library);
    (void)pp_test_check(run, CreateDirectoryW(folder, NULL) != FALSE, "the folder is made");
    (void)pp_test_check(
        run, dock_library_open(folder, &dock_product_records, &library) == DOCK_EXIT_CLIENT_MISSING,
        "a folder without the library");
    dock_library_close(&library);
    wchar_t path[MAX_PATH] = L"";
    wmemcpy(path, folder, wcslen(folder));
    wcscat(path, L"\\" DOCK_LIBRARY_NAME);
    (void)pp_test_check(run, CopyFileW(source, path, TRUE) != FALSE, "the file is made");
    (void)pp_test_check(
        run, dock_library_open(folder, &dock_product_records, &library) == DOCK_EXIT_CLIENT_UNKNOWN,
        "the product knows no library");
    (void)pp_test_check(run, library.module == NULL, "the unknown library is not loaded");
    // Nothing is loaded, so these are refused because of how the Dock host opened the file.
    (void)pp_test_check(run, is_false(opens_with(path, GENERIC_WRITE)),
                        "nobody can write the file that is checked");
    (void)pp_test_check(run, is_false(opens_with(path, DELETE)),
                        "nobody can delete the file that is checked");
    dock_library_close(&library);
    (void)pp_test_check(run, opens_with(path, GENERIC_WRITE), "a closed file can be written");
    (void)pp_test_check(run, opens_with(path, DELETE), "a closed file can be deleted");
    pp_test_line(run, "dockhost_unit: the product's table: %s",
                 pp_test_verdict(run->failures == before));
}

// Windows' ntdll has no such export, and Wine's has a token only when the host has one, which no
// case gives it. Either way the buffer is zero afterwards.
static void check_token_port(struct pp_test_run *run) {
    const unsigned before = run->failures;
    struct dock_token token;
    memset(&token, 0x55, sizeof token);
    (void)pp_test_check(run, dock_token_take_from_ntdll(&token) != DOCK_TOKEN_TAKEN,
                        "no token without a host that has one");
    bool zero = token.length == 0U;
    for (size_t index = 0; index < sizeof token.bytes; index++) {
        if (token.bytes[index] != '\0') {
            zero = false;
        }
    }
    (void)pp_test_check(run, zero, "the token's buffer is zero");
    pp_test_line(run, "dockhost_unit: the token's port: %s",
                 pp_test_verdict(run->failures == before));
}

// Reads hexadecimal digits into the buffer of a token.
static void fill_payload(struct dock_token *payload, const char *hex) {
    dock_token_wipe(payload);
    for (; hex[0] != '\0'; hex += 2) {
        const char pair[] = {hex[0], hex[1], '\0'};
        payload->bytes[payload->length] = (char)strtoul(pair, NULL, 16);
        payload->length++;
    }
}

// Makes a payload of a name and a token of letters with these lengths.
static void make_payload(struct dock_token *payload, size_t name, size_t token) {
    dock_token_wipe(payload);
    memcpy(payload->bytes, &name, sizeof(uint32_t));
    memcpy(payload->bytes + sizeof(uint32_t), &token, sizeof(uint32_t));
    memset(payload->bytes + DOCK_PAYLOAD_HEADER, 'n', name);
    memset(payload->bytes + DOCK_PAYLOAD_HEADER + name + 1U, 't', token);
    payload->length = DOCK_PAYLOAD_OVERHEAD + name + token;
}

// The bytes that the app's tests build too (payload_vectors.h), and the limits.
static void check_payload(struct pp_test_run *run) {
#define LIMITS(name, payload) name, payload
#define PAYLOAD(what, name, token, bytes)
#define DAMAGED(what, bytes)
    static const size_t limits[] = {
#include "payload_vectors.h"
    };
#undef LIMITS
#undef PAYLOAD
#undef DAMAGED
#define LIMITS(name, payload)
#define PAYLOAD(what, name, token, bytes) {what, name, token, bytes},
#define DAMAGED(what, bytes) {what, NULL, NULL, bytes},
    static const struct {
        const char *what;
        const char *name;
        const char *token;
        const char *bytes;
    } cases[] = {
#include "payload_vectors.h"
    };
#undef LIMITS
#undef PAYLOAD
#undef DAMAGED
    const unsigned before = run->failures;
    (void)pp_test_check(run, limits[0] == DOCK_PAYLOAD_NAME_MAX, "the limit of the name");
    (void)pp_test_check(run, limits[1] == DOCK_TOKEN_CAPACITY, "the limit of the payload");
    static struct dock_token payload;
    struct dock_sign_in texts;
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        fill_payload(&payload, cases[index].bytes);
        const bool accepted = dock_payload_read(&payload, &texts);
        if (cases[index].name == NULL) {
            (void)pp_test_check(run, is_false(accepted), cases[index].what);
        } else if (pp_test_check(run, accepted, cases[index].what)) {
            (void)pp_test_check(run, strcmp(texts.name, cases[index].name) == 0, "the name");
            (void)pp_test_check(run, strcmp(texts.token, cases[index].token) == 0, "the token");
            (void)pp_test_check(run, texts.name == payload.bytes + DOCK_PAYLOAD_HEADER,
                                "the name lies in the buffer");
        }
    }
    const size_t name = DOCK_PAYLOAD_NAME_MAX;
    make_payload(&payload, name, 1U);
    (void)pp_test_check(run, dock_payload_read(&payload, &texts), "the longest name");
    make_payload(&payload, name + 1U, 1U);
    (void)pp_test_check(run, is_false(dock_payload_read(&payload, &texts)),
                        "a name that is too long");
    make_payload(&payload, 1U, DOCK_TOKEN_CAPACITY - DOCK_PAYLOAD_OVERHEAD - 1U);
    (void)pp_test_check(run, dock_payload_read(&payload, &texts), "the longest payload");
    payload.length++;
    (void)pp_test_check(run, is_false(dock_payload_read(&payload, &texts)),
                        "a payload longer than the host's");
    pp_test_line(run, "dockhost_unit: the name and the token: %s",
                 pp_test_verdict(run->failures == before));
}

// Four pages in the place of a loaded library: its header, code, data, and a last one that belongs
// to it and cannot be read. The object and its table of two entries lie in the data.
#define FAKE_PAGE ((size_t)4096U)
#define FAKE_SIZE (4U * FAKE_PAGE)
#define FAKE_ENTRIES 2U

struct fake {
    IMAGE_DOS_HEADER dos;
    IMAGE_NT_HEADERS64 headers;
    IMAGE_SECTION_HEADER sections[2];
};

struct fake_data {
    const uintptr_t *table;
    uintptr_t entries[FAKE_ENTRIES];
};

static void make_fake(char *image) {
    DWORD before = 0U;
    (void)VirtualProtect(image, FAKE_SIZE, PAGE_READWRITE, &before);
    memset(image, 0, FAKE_SIZE);
    struct fake *fake = (struct fake *)image;
    fake->dos.e_magic = IMAGE_DOS_SIGNATURE;
    fake->dos.e_lfanew = (LONG)offsetof(struct fake, headers);
    fake->headers.Signature = IMAGE_NT_SIGNATURE;
    fake->headers.FileHeader.NumberOfSections = 2U;
    fake->headers.FileHeader.SizeOfOptionalHeader = sizeof fake->headers.OptionalHeader;
    fake->headers.OptionalHeader.SizeOfImage = (DWORD)FAKE_SIZE;
    fake->sections[0].VirtualAddress = (DWORD)(2U * FAKE_PAGE);
    fake->sections[0].Misc.VirtualSize = (DWORD)FAKE_PAGE;
    fake->sections[0].Characteristics = IMAGE_SCN_MEM_READ | IMAGE_SCN_MEM_WRITE;
    fake->sections[1].VirtualAddress = (DWORD)FAKE_PAGE;
    fake->sections[1].Misc.VirtualSize = 0x100U;
    fake->sections[1].Characteristics = IMAGE_SCN_MEM_READ | IMAGE_SCN_MEM_EXECUTE;
    struct fake_data *data = (struct fake_data *)(image + (2U * FAKE_PAGE));
    data->table = data->entries;
    data->entries[0] = (uintptr_t)image + FAKE_PAGE;
    data->entries[1] = (uintptr_t)image + FAKE_PAGE + 0xFFU;
    (void)VirtualProtect(image + (3U * FAKE_PAGE), FAKE_PAGE, PAGE_NOACCESS, &before);
}

static bool fake_gives(char *image, enum dock_object_verdict verdict, unsigned entry) {
    const struct dock_object_check check =
        dock_object_check((HMODULE)(void *)image, image + (2U * FAKE_PAGE), FAKE_ENTRIES);
    if (check.verdict != verdict) {
        return false;
    }
    return check.entry == entry;
}

// The guard's rule for an entry, and a header whose sections are not where it may look. The memory
// is never executable, because only the header says what is code.
static void check_guard(struct pp_test_run *run) {
    const unsigned before = run->failures;
    char *image = VirtualAlloc(NULL, FAKE_SIZE, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    (void)pp_test_check(run, image != NULL, "memory for an image");
    if (image == NULL) {
        return;
    }
    struct fake *fake = (struct fake *)image;
    struct fake_data *data = (struct fake_data *)(image + (2U * FAKE_PAGE));
    make_fake(image);
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_PASSED, 0U), "two entries in the code");
    data->entries[1] = (uintptr_t)image + FAKE_PAGE + 0x100U;
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_ENTRY, 1U), "one right behind the code");
    data->entries[1] = (uintptr_t)data;
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_ENTRY, 1U), "one in the data");
    data->entries[1] = (uintptr_t)image;
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_ENTRY, 1U), "one in the header");
    make_fake(image);
    fake->headers.FileHeader.NumberOfSections = 0U;
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_ENTRY, 0U), "an image without sections");
    make_fake(image);
    fake->headers.FileHeader.NumberOfSections = UINT16_MAX;
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_TABLE, 0U),
                        "sections that reach beyond the image");
    // A table whose second section, the code, lies right behind the end of the image, in memory
    // that can be read. Who reads it there finds the entries in code.
    make_fake(image);
    const size_t place = (2U * FAKE_PAGE) + (FAKE_PAGE / 2U);
    memcpy(image + place, fake->sections, sizeof fake->sections);
    fake->headers.FileHeader.SizeOfOptionalHeader =
        (WORD)(place - offsetof(struct fake, headers.OptionalHeader));
    fake->headers.OptionalHeader.SizeOfImage = (DWORD)(place + sizeof fake->sections);
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_PASSED, 0U),
                        "sections that end with the image");
    fake->headers.OptionalHeader.SizeOfImage = (DWORD)(place + sizeof fake->sections[0]);
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_TABLE, 0U),
                        "a section behind the end of the image");
    make_fake(image);
    fake->headers.FileHeader.SizeOfOptionalHeader = (WORD)(3U * FAKE_PAGE);
    (void)pp_test_check(run, fake_gives(image, DOCK_OBJECT_TABLE, 0U),
                        "sections that cannot be read");
    (void)VirtualFree(image, 0U, MEM_RELEASE);
    pp_test_line(run, "dockhost_unit: the guard of an object: %s",
                 pp_test_verdict(run->failures == before));
}

// A run whose first watch does not start ends before dock_report_begin. Its report has to be whole
// all the same: the expected output holds every line. Nothing can be reported after it.
static void check_report_without_begin(void) { dock_report_end(DOCK_EXIT_INTERNAL); }

int main(int argc, char **argv) {
    struct pp_test_run run = {"dockhost_unit", 0U, false};
    if (argc == 2 && strcmp(argv[1], "third") == 0) {
        pp_third_unit_check(&run);
        return pp_test_finish(&run, 0);
    }
    check_sha256(&run);
    check_arguments(&run);
    check_try_arguments(&run);
    check_second_round_arguments(&run);
    check_limits(&run);
    check_watch(&run);
    check_product_table(&run);
    check_token_port(&run);
    check_payload(&run);
    check_guard(&run);
    check_report_without_begin();
    return pp_test_finish(&run, 0);
}
