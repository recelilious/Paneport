// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "third_unit.h"

#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>

#include "stub_token.h"
#include "third_round.h"
#include "token_id.h"
#include "try.h"

// The room for the middle part of a token and for the whole token, and where the ID comes into it.
#define MIDDLE_MAX 256U
#define TOKEN_MAX 512U
#define ID_PLACE '#'

// Writes a middle part with the ID in decimal digits at each of its places.
static void write_middle(char middle[MIDDLE_MAX], const char *form, uint64_t id) {
    size_t used = 0U;
    for (; *form != '\0' && used + 24U < MIDDLE_MAX; form++) {
        if (*form == ID_PLACE) {
            used +=
                (size_t)snprintf(middle + used, MIDDLE_MAX - used, "%llu", (unsigned long long)id);
        } else {
            middle[used] = *form;
            used++;
        }
    }
    middle[used] = '\0';
}

// Whether the token is read as this ID, and as 0 when it is refused.
static bool reads_as(const char *token, uint64_t wanted) {
    uint64_t id = 1U;
    const bool read = dock_token_id_read(token, &id);
    if (id != wanted) {
        return false;
    }
    const bool is_accepted = wanted != 0U;
    return read == is_accepted;
}

static void check_middle_parts(struct pp_test_run *run) {
    static const struct {
        const char *what;
        const char *form;
        bool accepted;
    } parts[] = {
        {"the ID alone", "{\"sub\":\"#\"}", true},
        {"the ID between others", "{\"iss\":\"steam\",\"sub\":\"#\",\"exp\":17,\"x\":null}", true},
        {"spaces", " { \"a\" : [ 1 , 2 ] , \"sub\" : \"#\" } \n", true},
        {"another sub inside an object", "{\"a\":{\"sub\":\"12\"},\"sub\":\"#\"}", true},
        {"brackets inside a text", "{\"a\":\"}],{\\\"\\\\\",\"sub\":\"#\"}", true},
        {"sub as a value", "{\"a\":\"sub\",\"b\":[\"sub\"],\"sub\":\"#\"}", true},
        {"a longer and a shorter name", "{\"subs\":\"1\",\"su\":\"2\",\"sub\":\"#\"}", true},
        {"no ID", "{\"iss\":\"steam\"}", false},
        {"the ID inside an object alone", "{\"a\":{\"sub\":\"#\"}}", false},
        {"the ID in a list", "[\"sub\",\"#\"]", false},
        {"the ID as a number", "{\"sub\":#}", false},
        {"the ID twice", "{\"sub\":\"#\",\"sub\":\"#\"}", false},
        {"an escape in the name", "{\"s\\u0075b\":\"#\"}", false},
        {"an empty ID", "{\"sub\":\"\"}", false},
        {"a digit more", "{\"sub\":\"#0\"}", false},
        {"21 digits", "{\"sub\":\"000000000000000000001\"}", false},
        {"a number above 64 bits", "{\"sub\":\"99999999999999999999\"}", false},
        {"a space before the digits", "{\"sub\":\" #\"}", false},
        {"a sign", "{\"sub\":\"+#\"}", false},
        {"a number of another kind", "{\"sub\":\"1234\"}", false},
        {"an empty object", "{}", false},
        {"no object", "\"#\"", false},
        {"text behind the object", "{\"sub\":\"#\"}x", false},
        {"a comma at the end", "{\"sub\":\"#\",}", false},
        {"an object without its end", "{\"sub\":\"#\"", false},
        {"a text without its end", "{\"sub\":\"#", false},
        {"a value without its end", "{\"sub\":\"#\",\"a\":{", false},
        {"a name without a value", "{\"a\":,\"sub\":\"#\"}", false},
        {"a list that ends too early", "{\"a\":],\"sub\":\"#\"}", false},
        {"an escape at the end", "{\"sub\":\"#\",\"a\":\"\\", false},
        {
            "objects that lie too deep",
            "{\"a\":[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[[]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]]],\"sub\":\"#"
            "\"}",
            false,
        },
    };
    char middle[MIDDLE_MAX];
    char token[TOKEN_MAX];
    for (size_t index = 0; index < sizeof parts / sizeof parts[0]; index++) {
        const uint64_t id = pp_stub_account_id();
        write_middle(middle, parts[index].form, id);
        pp_stub_token_of(token, middle);
        (void)pp_test_check(run, reads_as(token, parts[index].accepted ? id : 0U),
                            parts[index].what);
    }
    // The ends of the range, and what lies right beside it: another universe, another kind of
    // account, another instance, and no account.
    static const struct {
        uint32_t kind;
        uint32_t number;
        bool accepted;
    } ids[] = {
        {PP_STUB_ACCOUNT_KIND, 1U, true},
        {PP_STUB_ACCOUNT_KIND, UINT32_MAX, true},
        {PP_STUB_ACCOUNT_KIND, 0U, false},
        {PP_STUB_ACCOUNT_KIND + 1U, 1U, false},
        {PP_STUB_ACCOUNT_KIND - 1U, 1U, false},
        {PP_STUB_ACCOUNT_KIND + 0x100000U, 1U, false},
        {PP_STUB_ACCOUNT_KIND + 0x1000000U, 1U, false},
    };
    for (size_t index = 0; index < sizeof ids / sizeof ids[0]; index++) {
        const uint64_t id = ((uint64_t)ids[index].kind << 32U) | ids[index].number;
        write_middle(middle, "{\"sub\":\"#\"}", id);
        pp_stub_token_of(token, middle);
        (void)pp_test_check(run, reads_as(token, ids[index].accepted ? id : 0U),
                            "the kinds of accounts");
    }
}

// Every beginning of a token is refused, and so is one with another form.
static void check_forms(struct pp_test_run *run) {
    char token[TOKEN_MAX];
    pp_stub_account_token(token);
    const uint64_t id = pp_stub_account_id();
    const size_t last = (size_t)(strrchr(token, '.') - token);
    (void)pp_test_check(run, reads_as(token, id), "a whole token");
    for (size_t cut = 0; cut <= last + 1U; cut++) {
        char part[TOKEN_MAX] = "";
        memcpy(part, token, cut);
        (void)pp_test_check(run, reads_as(part, 0U), "a token that is cut off");
    }
    static const char *const ends[] = {".", ".a", "=", " ", "+", "/"};
    for (size_t index = 0; index < sizeof ends / sizeof ends[0]; index++) {
        char longer[TOKEN_MAX] = "";
        (void)snprintf(longer, sizeof longer, "%s%s", token, ends[index]);
        (void)pp_test_check(run, reads_as(longer, 0U), "a token with something behind it");
    }
    char other[TOKEN_MAX] = "";
    (void)snprintf(other, sizeof other, "%s", token);
    other[last - 1U] = '=';
    (void)pp_test_check(run, reads_as(other, 0U), "a middle part with padding");
    (void)pp_test_check(run, reads_as("a..b", 0U), "an empty middle part");
    (void)pp_test_check(run, reads_as("a.b.c", 0U), "three parts of one digit");
}

// The most arguments of a case, with the program's name.
#define ARGUMENTS_MAX 14

#define LIBRARY L"1:000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f"
#define REST L"--client", L"C:\\Client", L"--library", LIBRARY, L"--build", L"1700000001"
#define MODE L"--third-round"

static void check_third_arguments(struct pp_test_run *run) {
    static const struct {
        const char *what;
        const wchar_t *arguments[ARGUMENTS_MAX];
        bool accepted;
        enum dock_third_mode third;
        enum dock_third_wipe wipe;
    } cases[] = {
        {
            .what = "T6",
            .arguments = {MODE, L"sign-in", REST},
            .accepted = true,
            .third = DOCK_THIRD_SIGN_IN,
            .wipe = DOCK_WIPE_AFTER_ANSWER,
        },
        {
            "T6 at the end",
            {REST, MODE, L"sign-in"},
            true,
            DOCK_THIRD_SIGN_IN,
            DOCK_WIPE_AFTER_ANSWER,
        },
        {
            "T7 after U1",
            {MODE, L"licenses", L"--wipe", L"after-u1", REST},
            true,
            DOCK_THIRD_LICENSES,
            DOCK_WIPE_AFTER_U1,
        },
        {
            "T7 after the answer",
            {L"--wipe", L"after-answer", REST, MODE, L"licenses"},
            true,
            DOCK_THIRD_LICENSES,
            DOCK_WIPE_AFTER_ANSWER,
        },
        {
            .what = "no step",
            .arguments = {REST, MODE},
        },
        {
            .what = "a switch as the step",
            .arguments = {MODE, REST},
        },
        {
            .what = "another step",
            .arguments = {MODE, L"launch", REST},
        },
        {
            .what = "a step in capitals",
            .arguments = {MODE, L"Sign-In", REST},
        },
        {
            .what = "the mode twice",
            .arguments = {MODE, L"sign-in", REST, MODE, L"sign-in"},
        },
        {
            .what = "T7 without a way to overwrite",
            .arguments = {MODE, L"licenses", REST},
        },
        {
            .what = "T6 with one",
            .arguments = {MODE, L"sign-in", L"--wipe", L"after-answer", REST},
        },
        {
            .what = "another way",
            .arguments = {MODE, L"licenses", L"--wipe", L"never", REST},
        },
        {
            .what = "the way without a value",
            .arguments = {MODE, L"licenses", REST, L"--wipe"},
        },
        {
            .what = "the way twice",
            .arguments = {MODE, L"licenses", REST, L"--wipe", L"after-u1", L"--wipe", L"after-u1"},
        },
        {
            .what = "the second round too",
            .arguments = {MODE, L"sign-in", REST, L"--second-round"},
        },
        {
            .what = "the first round too",
            .arguments = {L"--try", MODE, L"sign-in", REST},
        },
        {
            .what = "the second round with a way",
            .arguments = {L"--second-round", L"--wipe", L"after-u1", REST},
        },
        {
            .what = "an app",
            .arguments = {MODE, L"sign-in", REST, L"--app", L"10"},
        },
        {
            .what = "no build",
            .arguments = {MODE, L"sign-in", L"--client", L"C:\\Client", L"--library", LIBRARY},
        },
    };
    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        wchar_t *argv[ARGUMENTS_MAX + 1] = {(wchar_t *)L"dockhost.exe"};
        int argc = 1;
        while (argc <= ARGUMENTS_MAX && cases[index].arguments[argc - 1] != NULL) {
            argv[argc] = (wchar_t *)cases[index].arguments[argc - 1];
            argc++;
        }
        struct dock_try_arguments arguments;
        const bool accepted = dock_try_read(argc, argv, &arguments);
        (void)pp_test_check(run, accepted == cases[index].accepted, cases[index].what);
        (void)pp_test_check(run, dock_try_wanted(argc, argv), "the run is one of a round");
        if (cases[index].accepted) {
            (void)pp_test_check(run, arguments.mode == DOCK_TRY_THIRD, "the mode");
            (void)pp_test_check(run, arguments.third == cases[index].third, "the step");
            (void)pp_test_check(run, arguments.wipe == cases[index].wipe, "the way to overwrite");
        }
    }
}

void pp_third_unit_check(struct pp_test_run *run) {
    unsigned before = run->failures;
    check_middle_parts(run);
    check_forms(run);
    pp_test_line(run, "dockhost_unit: the account's ID in a token: %s",
                 pp_test_verdict(run->failures == before));
    before = run->failures;
    check_third_arguments(run);
    pp_test_line(run, "dockhost_unit: arguments of the third round: %s",
                 pp_test_verdict(run->failures == before));
    pp_test_line(run,
                 "dockhost_unit: limits of the third round in seconds: after the sign-in %lu, "
                 "licenses %lu, sign-off %lu",
                 dock_product_limits.settle / 1000U, dock_product_limits.licenses / 1000U,
                 dock_product_limits.sign_off_try / 1000U);
}
