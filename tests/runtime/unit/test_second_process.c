// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The second process of a case (second_process.h), with a fake of the Wine fork's launch and query:
// the launches come one after another, each with a handle of its own and an empty output file; the
// first one that goes wrong ends them and is named with what went wrong; and after more launches
// than the fork's table holds, the first handle must be unknown.

#include <limits.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "expected.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "second_process.h"

// The program and its arguments, which the fake expects in every launch.
#define PP_FAKE_PROGRAM "C:\\paneport-tests\\second.exe"
#define PP_FAKE_ARGUMENTS "first\0second one\0"

// The descriptor that the fake expects for the error output. It only compares it.
#define PP_FAKE_ERROR_OUTPUT 2

// The line that a process prints unless the test names another.
#define PP_FAKE_OUTPUT "second: done\n"

// The fake fork. Each step of a wait moves the process that was launched last on: from starting to
// running, and from there to its end, before which it prints its output into the descriptor that
// the fake duplicated.
typedef struct fake_t {
    unsigned launched;
    uint32_t state;
    int output;
    unsigned waits;
    // What the test sets: how many processes the table holds; the launch, from 1, that differs from
    // the others, or 0; and its status, exit code and output, NULL for the usual one.
    unsigned slots;
    unsigned odd_launch;
    int32_t odd_status;
    uint32_t odd_exit_code;
    const char *odd_output;
    // The step, from 1, at which a wait ends, or 0.
    unsigned last_wait;
    // What the query returns for every process, and the state that it gives, or 0 for the true one.
    int32_t query_status;
    uint32_t query_state;
} fake_t;

static fake_t s_fake;

// Whether the process that was launched last is the one that differs.
static bool is_odd(void) { return s_fake.launched == s_fake.odd_launch; }

static int32_t fake_launch(const struct wine_paneport_launch *launch) {
    // A launch comes once the last process has ended.
    PP_CHECK(s_fake.launched == 0U || s_fake.state == WINE_PANEPORT_PROCESS_EXITED);
    PP_CHECK_EQUAL(launch->struct_size, sizeof *launch);
    PP_CHECK_EQUAL(launch->process, PP_SECOND_PROCESS_HANDLE + (uint64_t)s_fake.launched);
    PP_CHECK_EQUAL(launch->stdin_fd, -1);
    PP_CHECK_EQUAL(launch->stderr_fd, PP_FAKE_ERROR_OUTPUT);
    PP_CHECK(launch->program_folder == NULL);
    PP_CHECK_TEXT(launch->program, PP_FAKE_PROGRAM);
    PP_CHECK(memcmp(launch->arguments, PP_FAKE_ARGUMENTS, sizeof PP_FAKE_ARGUMENTS) == 0);
    s_fake.launched++;
    if (is_odd() && s_fake.odd_status != PP_WINE_OK) {
        return s_fake.odd_status;
    }
    s_fake.state = WINE_PANEPORT_PROCESS_STARTING;
    s_fake.output = dup(launch->stdout_fd);
    PP_CHECK(s_fake.output >= 0);
    return PP_WINE_OK;
}

static int32_t fake_query(uint64_t process, struct wine_paneport_process_state *state) {
    PP_CHECK_EQUAL(state->struct_size, sizeof *state);
    if (s_fake.query_status != PP_WINE_OK) {
        return s_fake.query_status;
    }
    const uint64_t next = PP_SECOND_PROCESS_HANDLE + (uint64_t)s_fake.launched;
    if (process < PP_SECOND_PROCESS_HANDLE || process >= next || process + s_fake.slots < next) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    state->state = process + 1U < next ? WINE_PANEPORT_PROCESS_EXITED : s_fake.state;
    if (s_fake.query_state != 0U) {
        state->state = s_fake.query_state;
    }
    state->exit_code = 0U;
    if (state->state == WINE_PANEPORT_PROCESS_EXITED && is_odd()) {
        state->exit_code = s_fake.odd_exit_code;
    }
    return PP_WINE_OK;
}

static const char *fake_wait(void *context) {
    fake_t *fake = context;
    fake->waits++;
    if (fake->waits == fake->last_wait) {
        return "the case's time was over";
    }
    if (fake->state == WINE_PANEPORT_PROCESS_STARTING) {
        fake->state = WINE_PANEPORT_PROCESS_RUNNING;
        return NULL;
    }
    const char *text = PP_FAKE_OUTPUT;
    if (is_odd() && fake->odd_output != NULL) {
        text = fake->odd_output;
    }
    PP_CHECK_EQUAL(write(fake->output, text, strlen(text)), strlen(text));
    PP_CHECK_EQUAL(close(fake->output), 0);
    fake->state = WINE_PANEPORT_PROCESS_EXITED;
    return NULL;
}

static const pp_second_calls_t k_calls = {
    .launch = fake_launch,
    .query = fake_query,
    .wait = fake_wait,
    .context = &s_fake,
};

// A temporary folder for the output file, and the expected lines.
typedef struct setup_t {
    char folder[PATH_MAX];
    char output_path[PATH_MAX];
    pp_expected_t expected;
    pp_second_process_t second;
} setup_t;

static void set_up(setup_t *setup, const char *expected, unsigned launches) {
    memset(&s_fake, 0, sizeof s_fake);
    s_fake.slots = PP_SECOND_PROCESS_SLOTS;
    memset(setup, 0, sizeof *setup);
    PP_CHECK(snprintf(setup->folder, sizeof setup->folder, "/tmp/paneport-second-XXXXXX") > 0);
    PP_CHECK(mkdtemp(setup->folder) != NULL);
    const int length = snprintf(setup->output_path, sizeof setup->output_path, "%s/%s",
                                setup->folder, PP_SECOND_PROCESS_OUTPUT);
    PP_CHECK(length > 0 && (size_t)length < sizeof setup->output_path);
    char error[256];
    PP_CHECK(pp_expected_parse(expected, strlen(expected), &setup->expected, error, sizeof error));
    setup->second = (pp_second_process_t){
        .program = PP_FAKE_PROGRAM,
        .arguments = PP_FAKE_ARGUMENTS,
        .output_path = setup->output_path,
        .error_output = PP_FAKE_ERROR_OUTPUT,
        .exit_code = 0,
        .expected = &setup->expected,
        .launches = launches,
    };
}

static void tear_down(setup_t *setup) {
    (void)unlink(setup->output_path);
    PP_CHECK_EQUAL(rmdir(setup->folder), 0);
    pp_expected_free(&setup->expected);
}

// Runs the second process of the setup and checks that every launch passes.
static void check_passes(const setup_t *setup) {
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    if (!pp_second_process_run(&setup->second, &k_calls, error, sizeof error)) {
        (void)fprintf(stderr, "failed: %s\n", error);
        PP_CHECK(false);
    }
    PP_CHECK_EQUAL(s_fake.launched, setup->second.launches);
}

// The same for a run that must fail with a message that starts with start, after the launch with
// this number.
static void check_fails(const setup_t *setup, unsigned launched, const char *start) {
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    PP_CHECK(!pp_second_process_run(&setup->second, &k_calls, error, sizeof error));
    if (strncmp(error, start, strlen(start)) != 0) {
        (void)fprintf(stderr, "the message \"%s\" does not start with \"%s\"\n", error, start);
        PP_CHECK(false);
    }
    PP_CHECK_EQUAL(s_fake.launched, launched);
}

static void launches_in_turn(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    check_passes(&setup);
    tear_down(&setup);

    set_up(&setup, "= second: done\n", 3U);
    check_passes(&setup);
    // The two steps of each process, from its launch to its end.
    PP_CHECK_EQUAL(s_fake.waits, 6);
    tear_down(&setup);
}

// The file of the output is emptied for each launch: the second process here prints less than the
// first, whose text must not follow its own.
static void output_starts_empty(void) {
    setup_t setup;
    set_up(&setup, "~ second: (long )*done\n", 2U);
    s_fake.odd_launch = 1U;
    s_fake.odd_output = "second: long long long done\n";
    check_passes(&setup);
    tear_down(&setup);
}

static void wrong_exit_code_named(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 3U);
    s_fake.odd_launch = 2U;
    s_fake.odd_exit_code = 5U;
    check_fails(&setup, 2U, "the second process, launch 2 of 3: it exited with 5, not 0");
    tear_down(&setup);

    // A case may expect another code than 0.
    set_up(&setup, "= second: done\n", 1U);
    setup.second.exit_code = 7;
    s_fake.odd_launch = 1U;
    s_fake.odd_exit_code = 7U;
    check_passes(&setup);
    tear_down(&setup);
}

static void wrong_output_named(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    s_fake.odd_launch = 1U;
    s_fake.odd_output = "second: not done\n";
    check_fails(&setup, 1U, "the second process: ");
    tear_down(&setup);

    // Both are named when the exit code is wrong as well.
    set_up(&setup, "= second: done\n", 1U);
    s_fake.odd_launch = 1U;
    s_fake.odd_exit_code = 1U;
    s_fake.odd_output = "second: not done\n";
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    PP_CHECK(!pp_second_process_run(&setup.second, &k_calls, error, sizeof error));
    PP_CHECK(strstr(error, "it exited with 1, not 0; ") != NULL);
    PP_CHECK(strstr(error, "not done") != NULL);
    tear_down(&setup);
}

static void refused_launch_named(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 3U);
    s_fake.odd_launch = 2U;
    s_fake.odd_status = PP_WINE_E_BUSY;
    check_fails(&setup, 2U,
                "the second process, launch 2 of 3: the runtime's launch of it returned "
                "PP_WINE_E_BUSY (-8)");
    tear_down(&setup);
}

static void failed_query_named(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    s_fake.query_status = PP_WINE_E_INVALID_ARGUMENT;
    check_fails(&setup, 1U,
                "the second process: the runtime's query of it returned "
                "PP_WINE_E_INVALID_ARGUMENT (-1)");
    PP_CHECK_EQUAL(close(s_fake.output), 0);
    tear_down(&setup);

    set_up(&setup, "= second: done\n", 1U);
    s_fake.query_state = WINE_PANEPORT_PROCESS_EXITED + 1U;
    check_fails(&setup, 1U, "the second process: the runtime's query of it gave the state 4");
    PP_CHECK_EQUAL(close(s_fake.output), 0);
    tear_down(&setup);
}

static void end_of_the_wait_named(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    s_fake.last_wait = 1U;
    check_fails(&setup, 1U,
                "the second process: the case's time was over before it ended; it was starting");
    PP_CHECK_EQUAL(close(s_fake.output), 0);
    tear_down(&setup);

    set_up(&setup, "= second: done\n", 1U);
    s_fake.last_wait = 2U;
    check_fails(&setup, 1U,
                "the second process: the case's time was over before it ended; it was running");
    PP_CHECK_EQUAL(close(s_fake.output), 0);
    tear_down(&setup);
}

// More launches than the table holds must take a slot again, so the first handle is unknown after
// them. A fork with a larger table fails the run, since its case then shows nothing of that.
static void slot_given_out_again(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", PP_SECOND_PROCESS_SLOTS + 1U);
    check_passes(&setup);
    tear_down(&setup);

    set_up(&setup, "= second: done\n", PP_SECOND_PROCESS_SLOTS + 1U);
    s_fake.slots = PP_SECOND_PROCESS_SLOTS + 1U;
    check_fails(&setup, PP_SECOND_PROCESS_SLOTS + 1U,
                "the runtime's query of the first of 63 launches of the second process returned "
                "PP_WINE_OK (0) and not PP_WINE_E_INVALID_ARGUMENT");
    tear_down(&setup);

    // As many launches as the table holds leave the first handle known.
    set_up(&setup, "= second: done\n", PP_SECOND_PROCESS_SLOTS);
    check_passes(&setup);
    tear_down(&setup);
}

static void output_file_needs_its_folder(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    setup.second.output_path = "/tmp/paneport-second-missing/second-stdout.txt";
    check_fails(&setup, 0U, "the second process: the file for its output could not be opened: ");
    tear_down(&setup);
}

// The query must say of the case's program what its report to the host said. The fake's one process
// stands for the program here.
static void end_of_the_program_checked(void) {
    setup_t setup;
    set_up(&setup, "= second: done\n", 1U);
    s_fake.odd_launch = 1U;
    s_fake.odd_exit_code = 3U;
    setup.second.exit_code = 3;
    check_passes(&setup);
    char error[PP_SECOND_PROCESS_ERROR_SIZE] = "";
    PP_CHECK(
        pp_second_process_check_end(&k_calls, PP_SECOND_PROCESS_HANDLE, 3U, error, sizeof error));
    PP_CHECK(
        !pp_second_process_check_end(&k_calls, PP_SECOND_PROCESS_HANDLE, 0U, error, sizeof error));
    PP_CHECK_TEXT(error,
                  "the case's program: the runtime reported exit code 0, but its query says 3");
    s_fake.state = WINE_PANEPORT_PROCESS_RUNNING;
    PP_CHECK(
        !pp_second_process_check_end(&k_calls, PP_SECOND_PROCESS_HANDLE, 3U, error, sizeof error));
    PP_CHECK_TEXT(error, "the case's program: the runtime reported its end, but its query says "
                         "that it is running");
    PP_CHECK(!pp_second_process_check_end(&k_calls, 1U, 3U, error, sizeof error));
    PP_CHECK_TEXT(error, "the case's program: the runtime's query of it returned "
                         "PP_WINE_E_INVALID_ARGUMENT (-1)");
    tear_down(&setup);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"launches_in_turn", launches_in_turn},
        {"output_starts_empty", output_starts_empty},
        {"wrong_exit_code_named", wrong_exit_code_named},
        {"wrong_output_named", wrong_output_named},
        {"refused_launch_named", refused_launch_named},
        {"failed_query_named", failed_query_named},
        {"end_of_the_wait_named", end_of_the_wait_named},
        {"slot_given_out_again", slot_given_out_again},
        {"output_file_needs_its_folder", output_file_needs_its_folder},
        {"end_of_the_program_checked", end_of_the_program_checked},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
