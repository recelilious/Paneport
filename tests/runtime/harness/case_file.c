// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "case_file.h"

#include "audio_capture.h"
#include "dxmt_log.h"
#include "expected.h"

#include <ctype.h>
#include <errno.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define PP_CASE_NAME_MAX 64U
#define PP_CASE_VARIABLE_MAX 64U

// The name of DXMT's option for the least time between two presents, which the cases of the frame
// rate cap set through DXMT_CONFIG (d3d11_swapchain.cpp and config.cpp of the DXMT fork).
#define PP_CASE_DXMT_CAP_KEY "d3d11.preferredMaxFrameRate"

// How many digits of a cap's value the reader takes: a cap is from 1 to 240, so a longer number
// is no cap, and a count of digits keeps the sum from overflowing.
#define PP_CASE_CAP_DIGITS_MAX 9U

// The state of one parse: where it is, on which line, and the first error.
typedef struct reader_t {
    const char *text;
    size_t length;
    size_t position;
    unsigned line;
    char *error;
    size_t error_size;
    bool failed;
} reader_t;

static void fail_at(reader_t *reader, const char *message) {
    if (!reader->failed) {
        (void)snprintf(reader->error, reader->error_size, "line %u: %s", reader->line, message);
        reader->failed = true;
    }
}

static void skip_space(reader_t *reader) {
    while (reader->position < reader->length) {
        char next = reader->text[reader->position];
        if (next == '\n') {
            reader->line++;
        } else if (next != ' ' && next != '\t' && next != '\r') {
            return;
        }
        reader->position++;
    }
}

static bool at(reader_t *reader, char expected) {
    skip_space(reader);
    if (reader->position >= reader->length) {
        return false;
    }
    return reader->text[reader->position] == expected;
}

static bool take(reader_t *reader, char expected, const char *message) {
    if (at(reader, expected)) {
        reader->position++;
        return true;
    }
    fail_at(reader, message);
    return false;
}

static char escaped(char letter) {
    switch (letter) {
    case '"':
    case '\\':
    case '/':
        return letter;
    case 'b':
        return '\b';
    case 'f':
        return '\f';
    case 'n':
        return '\n';
    case 'r':
        return '\r';
    case 't':
        return '\t';
    default:
        return '\0';
    }
}

// Reads a JSON string of ASCII characters, which the caller frees.
static char *read_string(reader_t *reader) {
    if (!take(reader, '"', "expected a string")) {
        return NULL;
    }
    char *value = malloc(reader->length - reader->position + 1U);
    if (value == NULL) {
        fail_at(reader, "out of memory");
        return NULL;
    }
    size_t used = 0;
    while (reader->position < reader->length) {
        char next = reader->text[reader->position];
        reader->position++;
        if (next == '"') {
            value[used] = '\0';
            return value;
        }
        if (next == '\\' && reader->position < reader->length) {
            char letter = reader->text[reader->position];
            reader->position++;
            next = escaped(letter);
            if (next == '\0') {
                fail_at(reader, letter == 'u' ? "strings are ASCII, without code point escapes"
                                              : "unknown escape in a string");
                break;
            }
        } else if ((unsigned char)next < 0x20U || (unsigned char)next >= 0x80U) {
            fail_at(reader, "strings hold printable ASCII characters only");
            break;
        }
        value[used] = next;
        used++;
    }
    fail_at(reader, "the string does not end");
    free(value);
    return NULL;
}

// Reads a JSON integer of at most nine digits, which is all a case needs.
static bool read_integer(reader_t *reader, long *value) {
    bool negative = at(reader, '-');
    if (negative) {
        reader->position++;
    }
    size_t start = reader->position;
    long result = 0;
    while (reader->position < reader->length && reader->text[reader->position] >= '0' &&
           reader->text[reader->position] <= '9') {
        if (reader->position - start >= 9U) {
            fail_at(reader, "the number is too long");
            return false;
        }
        result = (result * 10) + (reader->text[reader->position] - '0');
        reader->position++;
    }
    size_t digits = reader->position - start;
    if (digits == 0U || (digits > 1U && reader->text[start] == '0')) {
        fail_at(reader, "expected an integer");
        return false;
    }
    if (negative) {
        result = -result;
    }
    *value = result;
    return true;
}

// Reads the value of "arguments" into arguments, which the case frees; count counts them.
static bool read_arguments(reader_t *reader, char **arguments, size_t *count) {
    if (!take(reader, '[', "\"arguments\" must be an array of strings")) {
        return false;
    }
    if (at(reader, ']')) {
        reader->position++;
        return true;
    }
    for (;;) {
        if (*count == PP_CASE_MAX_ARGUMENTS) {
            fail_at(reader, "a program has at most 16 arguments");
            return false;
        }
        char *argument = read_string(reader);
        if (argument == NULL) {
            return false;
        }
        arguments[*count] = argument;
        (*count)++;
        if (at(reader, ']')) {
            reader->position++;
            return true;
        }
        if (!take(reader, ',', "expected , or ] in \"arguments\"")) {
            return false;
        }
    }
}

// Reads the value of a member that is an array of at least 1 and at most max strings, none empty,
// since an empty string is in every text and names no program: "error_contains",
// "blocked_programs" and "helper_programs". The strings go into items, which the case frees, and
// count counts them.
static bool read_text_list(reader_t *reader, const char *member, char **items, size_t *count,
                           size_t max) {
    char message[128];
    (void)snprintf(message, sizeof message, "\"%s\" must be an array of strings", member);
    if (!take(reader, '[', message)) {
        return false;
    }
    for (;;) {
        if (*count == max) {
            (void)snprintf(message, sizeof message, "\"%s\" has at most %zu strings", member, max);
            fail_at(reader, message);
            return false;
        }
        char *text = read_string(reader);
        if (text == NULL) {
            return false;
        }
        items[*count] = text;
        (*count)++;
        if (text[0] == '\0') {
            (void)snprintf(message, sizeof message, "a string of \"%s\" must not be empty", member);
            fail_at(reader, message);
            return false;
        }
        if (at(reader, ']')) {
            reader->position++;
            return true;
        }
        (void)snprintf(message, sizeof message, "expected , or ] in \"%s\"", member);
        if (!take(reader, ',', message)) {
            return false;
        }
    }
}

// The modes of the harness, by the name that "modes" gives them.
static const struct {
    const char *name;
    unsigned bit;
} k_modes[] = {
    {"single", PP_CASE_MODE_SINGLE},
    {"pool", PP_CASE_MODE_POOL},
    {"multi", PP_CASE_MODE_MULTI},
};

#define PP_MODE_COUNT (sizeof k_modes / sizeof k_modes[0])

// The bit of the mode with this name, or 0 when there is no such mode.
static unsigned mode_bit(const char *name) {
    for (size_t index = 0; index < PP_MODE_COUNT; index++) {
        if (strcmp(name, k_modes[index].name) == 0) {
            return k_modes[index].bit;
        }
    }
    return 0U;
}

// Reads the value of "modes": 1 to 3 distinct names of modes.
static bool read_modes(reader_t *reader, pp_case_t *result) {
    if (!take(reader, '[', "\"modes\" must be an array of strings")) {
        return false;
    }
    if (at(reader, ']')) {
        fail_at(reader, "\"modes\" must name at least one mode");
        return false;
    }
    for (size_t count = 0;; count++) {
        if (count == PP_MODE_COUNT) {
            fail_at(reader, "\"modes\" has at most 3 modes");
            return false;
        }
        char *name = read_string(reader);
        if (name == NULL) {
            return false;
        }
        const unsigned bit = mode_bit(name);
        free(name);
        if (bit == 0U) {
            fail_at(reader, "a mode of \"modes\" must be \"single\", \"pool\" or \"multi\"");
            return false;
        }
        if ((result->modes & bit) != 0U) {
            fail_at(reader, "a mode appears twice in \"modes\"");
            return false;
        }
        result->modes |= bit;
        if (at(reader, ']')) {
            reader->position++;
            return true;
        }
        if (!take(reader, ',', "expected , or ] in \"modes\"")) {
            return false;
        }
    }
}

bool pp_case_runs_in_mode(const pp_case_t *test, const char *mode) {
    if (test->modes == 0U) {
        return true;
    }
    return (test->modes & mode_bit(mode)) != 0U;
}

const char *pp_case_modes_text(unsigned modes) {
    switch (modes & (PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI)) {
    case PP_CASE_MODE_SINGLE:
        return "single";
    case PP_CASE_MODE_POOL:
        return "pool";
    case PP_CASE_MODE_MULTI:
        return "multi";
    case PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL:
        return "single and pool";
    case PP_CASE_MODE_SINGLE | PP_CASE_MODE_MULTI:
        return "single and multi";
    case PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI:
        return "pool and multi";
    case PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI:
        return "single, pool and multi";
    default:
        return "no";
    }
}

// The name of an environment variable that a case may set: capital letters, digits and
// underscores, not starting with a digit. WINEPREFIX, DXMT_LOG_PATH and PANEPORT_CHECK_LOCKS are
// the harness's own.
static bool is_variable_name(const char *name) {
    size_t length = strlen(name);
    if (length == 0U || length > PP_CASE_VARIABLE_MAX || isdigit((unsigned char)name[0]) != 0 ||
        strcmp(name, "WINEPREFIX") == 0 || strcmp(name, PP_DXMT_LOG_VARIABLE) == 0 ||
        strcmp(name, PP_LOCK_CHECK_VARIABLE) == 0) {
        return false;
    }
    for (size_t index = 0; index < length; index++) {
        char next = name[index];
        if ((next < 'A' || next > 'Z') && isdigit((unsigned char)next) == 0 && next != '_') {
            return false;
        }
    }
    return true;
}

// The value of the case's variable of this name, which the case keeps as "NAME=value", or NULL
// when the case does not set it.
static const char *variable_value(const pp_case_t *result, const char *name) {
    size_t length = strlen(name);
    for (size_t index = 0; index < result->variable_count; index++) {
        if (strncmp(result->variables[index], name, length) == 0 &&
            result->variables[index][length] == '=') {
            return &result->variables[index][length + 1U];
        }
    }
    return NULL;
}

// Whether one of the case's variables has this name.
static bool has_variable(const pp_case_t *result, const char *name) {
    return variable_value(result, name) != NULL;
}

// Reads one member of "environment" into the case as "NAME=value".
static bool read_variable(reader_t *reader, pp_case_t *result) {
    if (result->variable_count == PP_CASE_MAX_VARIABLES) {
        fail_at(reader, "a case sets at most 16 variables");
        return false;
    }
    char *name = read_string(reader);
    if (name == NULL) {
        return false;
    }
    char *value = NULL;
    bool read = false;
    if (!is_variable_name(name)) {
        fail_at(reader, "a variable's name is capital letters, digits and underscores, does not "
                        "start with a digit, and is not WINEPREFIX, DXMT_LOG_PATH or "
                        "PANEPORT_CHECK_LOCKS");
    } else if (has_variable(result, name)) {
        fail_at(reader, "a variable appears twice");
    } else if (take(reader, ':', "expected : after a variable's name")) {
        value = read_string(reader);
        read = value != NULL;
    }
    if (read) {
        size_t size = strlen(name) + strlen(value) + 2U;
        char *variable = malloc(size);
        if (variable == NULL) {
            fail_at(reader, "out of memory");
            read = false;
        } else {
            (void)snprintf(variable, size, "%s=%s", name, value);
            result->variables[result->variable_count] = variable;
            result->variable_count++;
        }
    }
    free(name);
    free(value);
    return read;
}

static bool read_environment(reader_t *reader, pp_case_t *result) {
    if (!take(reader, '{', "\"environment\" must be an object of strings")) {
        return false;
    }
    if (at(reader, '}')) {
        reader->position++;
        return true;
    }
    for (;;) {
        if (!read_variable(reader, result)) {
            return false;
        }
        if (at(reader, '}')) {
            reader->position++;
            return true;
        }
        if (!take(reader, ',', "expected , or } in \"environment\"")) {
            return false;
        }
    }
}

// A file name without a folder: letters, digits, dots, hyphens and underscores, not starting
// with a dot, ending in suffix.
static bool is_file_name(const char *name, const char *suffix) {
    size_t length = strlen(name);
    size_t suffix_length = strlen(suffix);
    if (length <= suffix_length || length > PP_CASE_NAME_MAX || name[0] == '.' ||
        strcmp(name + length - suffix_length, suffix) != 0) {
        return false;
    }
    for (size_t index = 0; index < length; index++) {
        char next = name[index];
        if (isalnum((unsigned char)next) == 0 && strchr("._-", next) == NULL) {
            return false;
        }
    }
    return true;
}

// The members that a case has seen, so that a repeated or a missing one is an error.
typedef struct seen_t {
    bool program;
    bool arguments;
    bool companions;
    bool companions_architecture;
    bool second_process;
    bool error_contains;
    bool children;
    bool blocked_programs;
    bool helper_programs;
    bool launch_as;
    bool launch_refused;
    bool left_behind;
    bool stop_at;
    bool dock_host;
    bool modes;
    bool environment;
    bool runs;
    bool timeout;
    bool exit_code;
    bool unhandled_exception;
    bool expected;
    bool expected_later;
    bool session;
    bool pool_mib;
    bool pool_check;
    bool pool_image_regions;
    bool display;
    bool resize;
    bool image;
    bool drawable;
    bool shader_cache;
    bool ends_itself;
    bool graphics_checks;
    bool memory;
    bool memory_tier;
    bool program_folder;
    bool working_folder;
    bool case_sensitive_volume;
    bool present_count;
    bool frame_rate_cap;
    bool audio;
    bool input;
    bool device_like;
    bool keep_prefix;
    bool dead_names_max;
    bool architecture;
    bool taken_addresses;
    bool steam_token;
} seen_t;

// The kinds of session case, by the value of their "session" member.
static const struct {
    const char *name;
    pp_case_kind_t kind;
} k_session_kinds[] = {
    {"start_stop", PP_CASE_START_STOP},
    {"second_start", PP_CASE_SECOND_START},
    {"jit_not_ready", PP_CASE_JIT_NOT_READY},
    {"dispatcher_check", PP_CASE_DISPATCHER_CHECK},
};

#define PP_SESSION_KIND_COUNT (sizeof k_session_kinds / sizeof k_session_kinds[0])

bool pp_case_needs_pool(const pp_case_t *test) {
    if (test->pool_mib != 0U || test->memory_tier != PP_CASE_TIER_OFF) {
        return true;
    }
    return test->pool_check != PP_POOL_CHECK_NONE;
}

bool pp_case_needs_session(const pp_case_t *test) {
    if (test->has_display || test->program_folder || test->audio != PP_CASE_AUDIO_NONE ||
        test->input != PP_CASE_INPUT_NONE || test->keep_prefix || test->steam_token ||
        test->has_second_process || pp_case_never_runs(test) || test->left_behind != 0U ||
        test->stop_at != NULL || test->dock_host || test->graphics_checks ||
        test->exit_code > 0xFFU) {
        return true;
    }
    return test->has_memory;
}

bool pp_case_checks_graphics(const pp_case_t *test) {
    return (test->has_image || test->graphics_checks) != 0;
}

bool pp_case_never_runs(const pp_case_t *test) {
    if (test->launch_refused != PP_CASE_REFUSED_NONE) {
        return true;
    }
    return test->taken != PP_CASE_TAKEN_NONE;
}

const char *pp_case_launch_name(const pp_case_t *test) {
    return test->launch_as == NULL ? test->program : test->launch_as;
}

unsigned pp_case_most_children(const pp_case_t *test) {
    const pp_case_children_t *children = &test->children;
    return children->ended_max != 0U ? children->ended_max : children->ended;
}

const char *pp_case_kind_name(pp_case_kind_t kind) {
    for (size_t index = 0; index < PP_SESSION_KIND_COUNT; index++) {
        if (k_session_kinds[index].kind == kind) {
            return k_session_kinds[index].name;
        }
    }
    return "program";
}

// Reads the value of "session" into the case's kind.
static void read_session(reader_t *reader, pp_case_t *result) {
    char *name = read_string(reader);
    if (name == NULL) {
        return;
    }
    bool known = false;
    for (size_t index = 0; index < PP_SESSION_KIND_COUNT && !known; index++) {
        if (strcmp(name, k_session_kinds[index].name) == 0) {
            result->kind = k_session_kinds[index].kind;
            known = true;
        }
    }
    if (!known) {
        fail_at(reader, "\"session\" must be start_stop, second_start, jit_not_ready or "
                        "dispatcher_check");
    }
    free(name);
}

// Marks a member as seen, and fails the parse when it was seen before.
static bool first_time(reader_t *reader, bool *flag) {
    if (*flag) {
        fail_at(reader, "a member appears twice");
        return false;
    }
    *flag = true;
    return true;
}

static void read_bounded(reader_t *reader, long low, long high, long *value, const char *message) {
    if (read_integer(reader, value) && (*value < low || *value > high)) {
        fail_at(reader, message);
    }
}

// Reads the value of "pool_check" into the case.
static void read_pool_check(reader_t *reader, pp_case_t *result) {
    char *name = read_string(reader);
    if (name == NULL) {
        return;
    }
    if (strcmp(name, "refusal") == 0) {
        result->pool_check = PP_POOL_CHECK_REFUSAL;
    } else if (strcmp(name, "evict") == 0) {
        result->pool_check = PP_POOL_CHECK_EVICT;
    } else if (strcmp(name, "images") == 0) {
        result->pool_check = PP_POOL_CHECK_IMAGES;
    } else {
        fail_at(reader, "\"pool_check\" must be refusal, evict or images");
    }
    free(name);
}

// Reads one of the integers of a display into place, when name is one of its members; a
// repeated or unknown member, or a value out of range, fails the parse.
static void read_display_integer(reader_t *reader, const char *name, pp_case_display_t *display,
                                 unsigned *seen) {
    const struct {
        const char *name;
        long high;
        unsigned *value;
    } members[] = {
        {"width", 4096, &display->width},
        {"height", 4096, &display->height},
        {"scale", 4, &display->scale},
        {"refresh_rate", 240, &display->refresh_rate},
    };
    for (size_t index = 0; index < sizeof members / sizeof members[0]; index++) {
        if (strcmp(name, members[index].name) != 0) {
            continue;
        }
        if ((*seen & (1U << index)) != 0U) {
            fail_at(reader, "a member appears twice");
            return;
        }
        *seen |= 1U << index;
        long number = 0;
        read_bounded(reader, 1, members[index].high, &number,
                     "a display's member is out of its range");
        *members[index].value = (unsigned)number;
        return;
    }
    fail_at(reader, "a display has width, height, scale and refresh_rate");
}

// Reads the value of "display" or "resize": an object with all four integers.
static void read_display(reader_t *reader, pp_case_display_t *display) {
    unsigned seen = 0U;
    if (!take(reader, '{', "a display is an object of integers")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        read_display_integer(reader, name, display, &seen);
        free(name);
        if (reader->failed) {
            return;
        }
        if (at(reader, '}')) {
            reader->position++;
            if (seen != 15U) {
                fail_at(reader, "a display needs width, height, scale and refresh_rate");
            }
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of a display");
    }
}

// Reads the value of "drawable": an object with width and height.
static void read_drawable(reader_t *reader, pp_case_t *result) {
    if (!take(reader, '{', "\"drawable\" is an object of width and height")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        unsigned *value = NULL;
        if (strcmp(name, "width") == 0) {
            value = &result->drawable_width;
        } else if (strcmp(name, "height") == 0) {
            value = &result->drawable_height;
        }
        free(name);
        if (value == NULL) {
            fail_at(reader, "\"drawable\" has width and height");
            return;
        }
        // A size that was read is at least 1, so 0 means that the member is new.
        if (*value != 0U) {
            fail_at(reader, "a member of \"drawable\" is there twice");
            return;
        }
        long number = 0;
        read_bounded(reader, 1, PP_CASE_MAX_DRAWABLE, &number,
                     "a size of \"drawable\" must be from 1 to 16384");
        if (reader->failed) {
            return;
        }
        *value = (unsigned)number;
        if (at(reader, '}')) {
            reader->position++;
            if (result->drawable_width == 0U || result->drawable_height == 0U) {
                fail_at(reader, "\"drawable\" needs width and height");
            }
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of \"drawable\"");
    }
}

// Reads the value of "memory": an object with available_mib and footprint_mib.
static void read_memory(reader_t *reader, pp_case_t *result) {
    bool available = false;
    bool footprint = false;
    if (!take(reader, '{', "\"memory\" is an object of available_mib and footprint_mib")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        long number = 0;
        if (strcmp(name, "available_mib") == 0 && first_time(reader, &available)) {
            read_bounded(reader, 1, 65536, &number, "\"available_mib\" must be from 1 to 65536");
            result->memory_available_mib = (unsigned)number;
        } else if (strcmp(name, "footprint_mib") == 0 && first_time(reader, &footprint)) {
            read_bounded(reader, 0, 65536, &number, "\"footprint_mib\" must be from 0 to 65536");
            result->memory_footprint_mib = (unsigned)number;
        } else if (!reader->failed) {
            fail_at(reader, "\"memory\" has available_mib and footprint_mib");
        }
        free(name);
        if (reader->failed) {
            return;
        }
        if (at(reader, '}')) {
            reader->position++;
            if (!available || !footprint) {
                fail_at(reader, "\"memory\" needs available_mib and footprint_mib");
            }
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of \"memory\"");
    }
}

// Reads the value of "memory_tier" into the case.
static void read_memory_tier(reader_t *reader, pp_case_t *result) {
    char *name = read_string(reader);
    if (name == NULL) {
        return;
    }
    if (strcmp(name, "on") == 0) {
        result->memory_tier = PP_CASE_TIER_ON;
    } else if (strcmp(name, "refuse") == 0) {
        result->memory_tier = PP_CASE_TIER_REFUSE;
    } else {
        fail_at(reader, "\"memory_tier\" must be on or refuse");
    }
    free(name);
}

// Reads an array of three integers from 0 to 255 into place.
static void read_channels(reader_t *reader, unsigned channels[3]) {
    if (!take(reader, '[', "a color is an array of three integers")) {
        return;
    }
    for (size_t index = 0; index < 3U && !reader->failed; index++) {
        long number = 0;
        read_bounded(reader, 0, 255, &number, "a color's channel must be from 0 to 255");
        channels[index] = (unsigned)number;
        if (!reader->failed) {
            (void)take(reader, index == 2U ? ']' : ',', "a color is an array of three integers");
        }
    }
}

// Reads the value of "image": an object with "center" and "corners", both colors.
static void read_image(reader_t *reader, pp_case_image_t *image) {
    unsigned seen = 0U;
    if (!take(reader, '{', "\"image\" is an object with center and corners")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        unsigned *channels = NULL;
        unsigned bit = 0U;
        if (strcmp(name, "center") == 0) {
            channels = image->center;
            bit = 1U;
        } else if (strcmp(name, "corners") == 0) {
            channels = image->corners;
            bit = 2U;
        }
        if (channels == NULL) {
            fail_at(reader, "an image has center and corners");
        } else if ((seen & bit) != 0U) {
            fail_at(reader, "a member appears twice");
        } else {
            seen |= bit;
            read_channels(reader, channels);
        }
        free(name);
        if (reader->failed) {
            return;
        }
        if (at(reader, '}')) {
            reader->position++;
            if (seen != 3U) {
                fail_at(reader, "an image needs center and corners");
            }
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of an image");
    }
}

// Reads true or false.
static bool read_boolean(reader_t *reader, bool *value) {
    skip_space(reader);
    const size_t left = reader->length - reader->position;
    const char *next = reader->text + reader->position;
    if (left >= 4U && strncmp(next, "true", 4U) == 0) {
        *value = true;
        reader->position += 4U;
    } else if (left >= 5U && strncmp(next, "false", 5U) == 0) {
        *value = false;
        reader->position += 5U;
    } else {
        fail_at(reader, "expected true or false");
        return false;
    }
    return true;
}

// Checks the numbers of a "children" that is read to its end.
static void check_children(reader_t *reader, const pp_case_children_t *children, bool has_max) {
    if (children->ended == 0U || children->started > children->ended ||
        children->helpers > children->ended) {
        fail_at(reader, "\"children\" needs ended, and neither started nor helpers is above it");
    } else if (has_max && children->ended_max <= children->ended) {
        fail_at(reader, "\"ended_max\" of \"children\" must be above ended");
    }
}

// Reads the value of "children": an object with ended and, optionally, ended_max, started, helpers
// and outlives_program.
static void read_children(reader_t *reader, pp_case_children_t *children) {
    bool ended = false;
    bool ended_max = false;
    bool helpers = false;
    bool outlives = false;
    if (!take(reader, '{',
              "\"children\" is an object of ended, ended_max, started, helpers and "
              "outlives_program")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        long number = 0;
        if (strcmp(name, "ended") == 0 && first_time(reader, &ended)) {
            read_bounded(reader, 1, PP_CASE_MAX_CHILDREN, &number,
                         "\"ended\" must be from 1 to 2000");
            children->ended = (unsigned)number;
        } else if (strcmp(name, "ended_max") == 0 && first_time(reader, &ended_max)) {
            read_bounded(reader, 1, PP_CASE_MAX_CHILDREN, &number,
                         "\"ended_max\" must be from 1 to 2000");
            children->ended_max = (unsigned)number;
        } else if (strcmp(name, "started") == 0 && first_time(reader, &children->has_started)) {
            read_bounded(reader, 0, PP_CASE_MAX_CHILDREN, &number,
                         "\"started\" must be from 0 to 2000");
            children->started = (unsigned)number;
        } else if (strcmp(name, "helpers") == 0 && first_time(reader, &helpers)) {
            read_bounded(reader, 0, PP_CASE_MAX_CHILDREN, &number,
                         "\"helpers\" must be from 0 to 2000");
            children->helpers = (unsigned)number;
        } else if (strcmp(name, "outlives_program") == 0 && first_time(reader, &outlives)) {
            (void)read_boolean(reader, &children->outlives_program);
        } else if (!reader->failed) {
            fail_at(reader,
                    "\"children\" has ended, ended_max, started, helpers and outlives_program");
        }
        free(name);
        if (reader->failed) {
            return;
        }
        if (at(reader, '}')) {
            reader->position++;
            check_children(reader, children, ended_max);
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of \"children\"");
    }
}

// Reads a member of pool mode or of memory, when name is one: pool_mib, pool_check,
// pool_image_regions, memory or memory_tier. Returns whether it was one; a failure shows in
// reader->failed.
static bool read_pool_member(reader_t *reader, const char *name, pp_case_t *result, seen_t *seen) {
    long number = 0;
    if (strcmp(name, "pool_mib") == 0) {
        if (first_time(reader, &seen->pool_mib)) {
            read_bounded(reader, PP_CASE_MIN_POOL_MIB, PP_CASE_MAX_POOL_MIB, &number,
                         "\"pool_mib\" must be from 256 to 896");
            result->pool_mib = (unsigned)number;
        }
    } else if (strcmp(name, "pool_check") == 0) {
        if (first_time(reader, &seen->pool_check)) {
            read_pool_check(reader, result);
        }
    } else if (strcmp(name, "pool_image_regions") == 0) {
        if (first_time(reader, &seen->pool_image_regions)) {
            read_bounded(reader, 1, PP_CASE_MAX_IMAGE_REGIONS, &number,
                         "\"pool_image_regions\" must be 1 or 2");
            result->pool_image_regions = (unsigned)number;
        }
    } else if (strcmp(name, "memory") == 0) {
        if (first_time(reader, &seen->memory)) {
            result->has_memory = true;
            read_memory(reader, result);
        }
    } else if (strcmp(name, "memory_tier") == 0) {
        if (first_time(reader, &seen->memory_tier)) {
            read_memory_tier(reader, result);
        }
    } else {
        return false;
    }
    return true;
}

// Reads the value of "audio".
static void read_audio(reader_t *reader, pp_case_t *result) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "pattern") == 0) {
        result->audio = PP_CASE_AUDIO_PATTERN;
    } else if (strcmp(value, "tone") == 0) {
        result->audio = PP_CASE_AUDIO_TONE;
    } else if (strcmp(value, "interrupted") == 0) {
        result->audio = PP_CASE_AUDIO_INTERRUPTED;
    } else if (strcmp(value, "late") == 0) {
        result->audio = PP_CASE_AUDIO_LATE;
    } else if (strcmp(value, "never") == 0) {
        result->audio = PP_CASE_AUDIO_NEVER;
    } else if (strcmp(value, "left") == 0) {
        result->audio = PP_CASE_AUDIO_LEFT;
    } else if (strcmp(value, "children") == 0) {
        result->audio = PP_CASE_AUDIO_CHILDREN;
    } else if (strcmp(value, "unchecked") == 0) {
        result->audio = PP_CASE_AUDIO_UNCHECKED;
    } else {
        fail_at(reader, "\"audio\" must be \"pattern\", \"tone\", \"interrupted\", \"late\", "
                        "\"never\", \"left\", \"children\" or \"unchecked\"");
    }
    free(value);
}

// Reads the value of "input".
static void read_input(reader_t *reader, pp_case_t *result) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "sequence") == 0) {
        result->input = PP_CASE_INPUT_SEQUENCE;
    } else if (strcmp(value, "pads") == 0) {
        result->input = PP_CASE_INPUT_PADS;
    } else if (strcmp(value, "smoke") == 0) {
        result->input = PP_CASE_INPUT_SMOKE;
    } else if (strcmp(value, "gaming_input") == 0) {
        result->input = PP_CASE_INPUT_GAMING;
    } else if (strcmp(value, "direct_input") == 0) {
        result->input = PP_CASE_INPUT_DIRECT;
    } else if (strcmp(value, "one_pad") == 0) {
        result->input = PP_CASE_INPUT_ONE_PAD;
    } else if (strcmp(value, "joysticks") == 0) {
        result->input = PP_CASE_INPUT_JOYSTICKS;
    } else if (strcmp(value, "drain") == 0) {
        result->input = PP_CASE_INPUT_DRAIN;
    } else if (strcmp(value, "text") == 0) {
        result->input = PP_CASE_INPUT_TEXT;
    } else if (strcmp(value, "window") == 0) {
        result->input = PP_CASE_INPUT_WINDOW;
    } else if (strcmp(value, "screen_sizes") == 0) {
        result->input = PP_CASE_INPUT_SCREEN_SIZES;
    } else if (strcmp(value, "close") == 0) {
        result->input = PP_CASE_INPUT_CLOSE;
    } else if (strcmp(value, "gamecheck") == 0) {
        result->input = PP_CASE_INPUT_GAMECHECK;
    } else if (strcmp(value, "gamecheck_product") == 0) {
        result->input = PP_CASE_INPUT_GAMECHECK_PRODUCT;
    } else if (strcmp(value, "gamecheck_quit") == 0) {
        result->input = PP_CASE_INPUT_GAMECHECK_QUIT;
    } else {
        fail_at(reader, "\"input\" must be \"sequence\", \"pads\", \"smoke\", \"gaming_input\", "
                        "\"direct_input\", \"one_pad\", \"joysticks\", \"drain\", \"text\", "
                        "\"window\", \"screen_sizes\", \"close\", \"gamecheck\", "
                        "\"gamecheck_product\" or \"gamecheck_quit\"");
    }
    free(value);
}

// Reads the value of "device_like".
static void read_device_like(reader_t *reader, pp_case_t *result) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "captured") == 0) {
        result->device_like = PP_CASE_DEVICE_CAPTURED;
    } else if (strcmp(value, "dev_null") == 0) {
        result->device_like = PP_CASE_DEVICE_DEV_NULL;
    } else {
        fail_at(reader, "\"device_like\" must be \"captured\" or \"dev_null\"");
    }
    free(value);
}

// The members that a "second_process" has seen.
typedef struct second_seen_t {
    bool program;
    bool arguments;
    bool exit_code;
    bool expected;
    bool launches;
} second_seen_t;

// Reads one member of "second_process", whose name has been read; a failure shows in
// reader->failed.
static void read_second_member(reader_t *reader, const char *name, pp_case_second_t *second,
                               second_seen_t *seen) {
    long number = 0;
    if (strcmp(name, "program") == 0) {
        if (first_time(reader, &seen->program)) {
            second->program = read_string(reader);
        }
    } else if (strcmp(name, "arguments") == 0) {
        if (first_time(reader, &seen->arguments)) {
            (void)read_arguments(reader, second->arguments, &second->argument_count);
        }
    } else if (strcmp(name, "exit_code") == 0) {
        if (first_time(reader, &seen->exit_code)) {
            read_bounded(reader, 0, 255, &number, "\"exit_code\" must be from 0 to 255");
            second->exit_code = (int)number;
        }
    } else if (strcmp(name, "expected") == 0) {
        if (first_time(reader, &seen->expected)) {
            second->expected = read_string(reader);
        }
    } else if (strcmp(name, "launches") == 0) {
        if (first_time(reader, &seen->launches)) {
            read_bounded(reader, 1, PP_CASE_MAX_LAUNCHES, &number,
                         "\"launches\" must be from 1 to 200");
            second->launches = (unsigned)number;
        }
    } else {
        fail_at(reader, "\"second_process\" has program, arguments, exit_code, expected and "
                        "launches");
    }
}

// Reads the value of "second_process": an object with exit_code and expected at least.
static void read_second_process(reader_t *reader, pp_case_second_t *second) {
    second_seen_t seen = {false, false, false, false, false};
    second->launches = 1U;
    if (!take(reader, '{', "\"second_process\" is an object with exit_code and expected")) {
        return;
    }
    while (!reader->failed) {
        char *name = read_string(reader);
        if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
            free(name);
            return;
        }
        read_second_member(reader, name, second, &seen);
        free(name);
        if (reader->failed) {
            return;
        }
        if (at(reader, '}')) {
            reader->position++;
            if (!seen.exit_code || !seen.expected) {
                fail_at(reader, "\"second_process\" needs exit_code and expected");
            }
            return;
        }
        (void)take(reader, ',', "expected , or } after a member of \"second_process\"");
    }
}

// Reads the value of "architecture" or "companions_architecture" into *architecture; wrong is the
// member's failure for any other value.
static void read_architecture(reader_t *reader, pp_case_architecture_t *architecture,
                              const char *wrong) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "x86") == 0) {
        *architecture = PP_CASE_X86;
    } else if (strcmp(value, "x86_64") == 0) {
        *architecture = PP_CASE_X86_64;
    } else {
        fail_at(reader, wrong);
    }
    free(value);
}

// Reads the value of "taken_addresses", and with it the exit code of the start that they refuse.
static void read_taken(reader_t *reader, pp_case_t *result) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "image_base") == 0) {
        result->taken = PP_CASE_TAKEN_IMAGE_BASE;
        result->exit_code = PP_CASE_EXIT_NO_BASE;
    } else if (strcmp(value, "windows") == 0) {
        result->taken = PP_CASE_TAKEN_WINDOWS;
        result->exit_code = PP_CASE_EXIT_NO_WINDOW;
    } else {
        fail_at(reader, "\"taken_addresses\" must be \"image_base\" or \"windows\"");
    }
    free(value);
}

// Reads the value of "launch_refused", and with it the exit code of the program that never runs.
static void read_refusal(reader_t *reader, pp_case_t *result) {
    char *value = read_string(reader);
    if (value == NULL) {
        return;
    }
    if (strcmp(value, "launch") == 0) {
        result->launch_refused = PP_CASE_REFUSED_LAUNCH;
        result->exit_code = PP_CASE_EXIT_REFUSED;
    } else if (strcmp(value, "start") == 0) {
        result->launch_refused = PP_CASE_REFUSED_START;
        result->exit_code = PP_CASE_EXIT_DENIED;
    } else {
        fail_at(reader, "\"launch_refused\" must be \"launch\" or \"start\"");
    }
    free(value);
}

// Reads the string form of "exit_code", 0x and eight hexadecimal digits in capitals, into code.
// Returns false when the text is not of that form.
static bool parse_status(const char *text, uint32_t *code) {
    static const char k_digits[] = "0123456789ABCDEF";
    if (strlen(text) != 10U || strncmp(text, "0x", 2U) != 0) {
        return false;
    }
    uint32_t value = 0U;
    for (size_t index = 2U; index < 10U; index++) {
        const char *digit = strchr(k_digits, text[index]);
        if (digit == NULL) {
            return false;
        }
        value = (value << 4U) | (uint32_t)(digit - k_digits);
    }
    *code = value;
    return true;
}

// Reads the value of "exit_code" into the case. A value has one form only: a number up to 255, and
// above that the string, in which an NTSTATUS can be recognized.
static void read_exit_code(reader_t *reader, pp_case_t *result) {
    if (!at(reader, '"')) {
        long number = 0;
        read_bounded(reader, 0, 255, &number, "\"exit_code\" must be from 0 to 255");
        result->exit_code = (uint32_t)number;
        return;
    }
    char *text = read_string(reader);
    if (text == NULL) {
        return;
    }
    if (!parse_status(text, &result->exit_code)) {
        fail_at(reader, "\"exit_code\" is an integer from 0 to 255, or a string of 0x and 8 "
                        "hexadecimal digits in capitals");
    } else if (result->exit_code < 0x100U) {
        fail_at(reader, "an \"exit_code\" below 0x100 is written as an integer, not as a string");
    }
    free(text);
}

// Reads a member that says what runs, when name is one: program, arguments, companions,
// error_contains, exit_code, unhandled_exception, expected or expected_later. Returns whether it
// was one; a failure shows in reader->failed.
static bool read_command_member(reader_t *reader, const char *name, pp_case_t *result,
                                seen_t *seen) {
    if (strcmp(name, "program") == 0) {
        if (first_time(reader, &seen->program)) {
            result->program = read_string(reader);
        }
    } else if (strcmp(name, "arguments") == 0) {
        if (first_time(reader, &seen->arguments)) {
            (void)read_arguments(reader, result->arguments, &result->argument_count);
        }
    } else if (strcmp(name, "companions") == 0) {
        if (first_time(reader, &seen->companions)) {
            (void)read_text_list(reader, "companions", result->companions, &result->companion_count,
                                 PP_CASE_MAX_COMPANIONS);
        }
    } else if (strcmp(name, "error_contains") == 0) {
        if (first_time(reader, &seen->error_contains)) {
            (void)read_text_list(reader, "error_contains", result->error_contains,
                                 &result->error_contains_count, PP_CASE_MAX_ERROR_STRINGS);
        }
    } else if (strcmp(name, "exit_code") == 0) {
        if (first_time(reader, &seen->exit_code)) {
            read_exit_code(reader, result);
        }
    } else if (strcmp(name, "unhandled_exception") == 0) {
        if (first_time(reader, &seen->unhandled_exception)) {
            (void)read_boolean(reader, &result->unhandled_exception);
        }
    } else if (strcmp(name, "expected") == 0) {
        if (first_time(reader, &seen->expected)) {
            result->expected = read_string(reader);
        }
    } else if (strcmp(name, "expected_later") == 0) {
        if (first_time(reader, &seen->expected_later)) {
            result->expected_later = read_string(reader);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that says how the program's addresses are, when name is one: architecture,
// companions_architecture or taken_addresses. Returns whether it was one; a failure shows in
// reader->failed.
static bool read_address_member(reader_t *reader, const char *name, pp_case_t *result,
                                seen_t *seen) {
    if (strcmp(name, "architecture") == 0) {
        if (first_time(reader, &seen->architecture)) {
            read_architecture(reader, &result->architecture,
                              "\"architecture\" must be \"x86\" or \"x86_64\"");
        }
    } else if (strcmp(name, "companions_architecture") == 0) {
        if (first_time(reader, &seen->companions_architecture)) {
            read_architecture(reader, &result->companions_architecture,
                              "\"companions_architecture\" must be \"x86\" or \"x86_64\"");
        }
    } else if (strcmp(name, "taken_addresses") == 0) {
        if (first_time(reader, &seen->taken_addresses)) {
            read_taken(reader, result);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that says how the program is launched, when name is one: launch_as or
// launch_refused. Returns whether it was one; a failure shows in reader->failed.
static bool read_launch_member(reader_t *reader, const char *name, pp_case_t *result,
                               seen_t *seen) {
    if (strcmp(name, "launch_as") == 0) {
        if (first_time(reader, &seen->launch_as)) {
            result->launch_as = read_string(reader);
        }
    } else if (strcmp(name, "launch_refused") == 0) {
        if (first_time(reader, &seen->launch_refused)) {
            read_refusal(reader, result);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that says how the session ends, when name is one: left_behind, stop_at or
// dock_host. Returns whether it was one; a failure shows in reader->failed.
static bool read_end_member(reader_t *reader, const char *name, pp_case_t *result, seen_t *seen) {
    long number = 0;
    if (strcmp(name, "left_behind") == 0) {
        if (first_time(reader, &seen->left_behind)) {
            read_bounded(reader, 1, PP_CASE_MAX_LEFT_BEHIND, &number,
                         "\"left_behind\" must be from 1 to 8");
            result->left_behind = (unsigned)number;
        }
    } else if (strcmp(name, "stop_at") == 0) {
        if (first_time(reader, &seen->stop_at)) {
            result->stop_at = read_string(reader);
        }
    } else if (strcmp(name, "dock_host") == 0) {
        if (first_time(reader, &seen->dock_host)) {
            (void)read_boolean(reader, &result->dock_host);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that describes what the program is given or does, when name is one: audio,
// input, device_like, steam_token or second_process. Returns whether it was one; a failure shows in
// reader->failed.
static bool read_environment_member(reader_t *reader, const char *name, pp_case_t *result,
                                    seen_t *seen) {
    if (strcmp(name, "audio") == 0) {
        if (first_time(reader, &seen->audio)) {
            read_audio(reader, result);
        }
    } else if (strcmp(name, "input") == 0) {
        if (first_time(reader, &seen->input)) {
            read_input(reader, result);
        }
    } else if (strcmp(name, "device_like") == 0) {
        if (first_time(reader, &seen->device_like)) {
            read_device_like(reader, result);
        }
    } else if (strcmp(name, "steam_token") == 0) {
        if (first_time(reader, &seen->steam_token)) {
            (void)read_boolean(reader, &result->steam_token);
        }
    } else if (strcmp(name, "second_process") == 0) {
        if (first_time(reader, &seen->second_process)) {
            result->has_second_process = true;
            read_second_process(reader, &result->second_process);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that describes the program, when name is one: program, arguments,
// error_contains, exit_code, unhandled_exception, expected, expected_later, launch_as,
// launch_refused, left_behind, stop_at, dock_host, program_folder, working_folder,
// case_sensitive_volume, audio, input, device_like, steam_token, second_process, architecture or
// taken_addresses. Returns whether it was one; a failure shows in reader->failed.
static bool read_program_member(reader_t *reader, const char *name, pp_case_t *result,
                                seen_t *seen) {
    if (read_command_member(reader, name, result, seen) ||
        read_launch_member(reader, name, result, seen) ||
        read_end_member(reader, name, result, seen) ||
        read_environment_member(reader, name, result, seen) ||
        read_address_member(reader, name, result, seen)) {
        return true;
    }
    if (strcmp(name, "program_folder") == 0) {
        if (first_time(reader, &seen->program_folder)) {
            (void)read_boolean(reader, &result->program_folder);
        }
    } else if (strcmp(name, "working_folder") == 0) {
        if (first_time(reader, &seen->working_folder)) {
            result->working_folder = read_string(reader);
        }
    } else if (strcmp(name, "case_sensitive_volume") == 0) {
        if (first_time(reader, &seen->case_sensitive_volume)) {
            (void)read_boolean(reader, &result->case_sensitive_volume);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that describes the runs, when name is one: session, environment, runs,
// keep_prefix, timeout_seconds or dead_names_max. Returns whether it was one; a failure shows in
// reader->failed.
static bool read_run_member(reader_t *reader, const char *name, pp_case_t *result, seen_t *seen) {
    long number = 0;
    if (strcmp(name, "session") == 0) {
        if (first_time(reader, &seen->session)) {
            read_session(reader, result);
        }
    } else if (strcmp(name, "environment") == 0) {
        if (first_time(reader, &seen->environment)) {
            (void)read_environment(reader, result);
        }
    } else if (strcmp(name, "runs") == 0) {
        if (first_time(reader, &seen->runs)) {
            read_bounded(reader, 1, PP_CASE_MAX_RUNS, &number, "\"runs\" must be from 1 to 100");
            result->runs = (unsigned)number;
        }
    } else if (strcmp(name, "keep_prefix") == 0) {
        if (first_time(reader, &seen->keep_prefix)) {
            (void)read_boolean(reader, &result->keep_prefix);
        }
    } else if (strcmp(name, "timeout_seconds") == 0) {
        if (first_time(reader, &seen->timeout)) {
            read_bounded(reader, 1, 3600, &number, "\"timeout_seconds\" must be from 1 to 3600");
            result->timeout_seconds = (unsigned)number;
        }
    } else if (strcmp(name, "dead_names_max") == 0) {
        if (first_time(reader, &seen->dead_names_max)) {
            read_bounded(reader, 0, PP_CASE_MAX_DEAD_NAMES, &number,
                         "\"dead_names_max\" must be from 0 to 1000000");
            result->has_dead_names_max = true;
            result->dead_names_max = (unsigned)number;
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that says where the case runs, or what the session makes of the processes and
// what the case expects of them, when name is one: modes, children, blocked_programs or
// helper_programs. Returns whether it was one; a failure shows in reader->failed.
static bool read_place_member(reader_t *reader, const char *name, pp_case_t *result, seen_t *seen) {
    if (strcmp(name, "modes") == 0) {
        if (first_time(reader, &seen->modes)) {
            (void)read_modes(reader, result);
        }
    } else if (strcmp(name, "children") == 0) {
        if (first_time(reader, &seen->children)) {
            read_children(reader, &result->children);
        }
    } else if (strcmp(name, "blocked_programs") == 0) {
        if (first_time(reader, &seen->blocked_programs)) {
            (void)read_text_list(reader, "blocked_programs", result->blocked_programs,
                                 &result->blocked_program_count, PP_CASE_MAX_BLOCKED);
        }
    } else if (strcmp(name, "helper_programs") == 0) {
        if (first_time(reader, &seen->helper_programs)) {
            (void)read_text_list(reader, "helper_programs", result->helper_programs,
                                 &result->helper_program_count, PP_CASE_MAX_HELPERS);
        }
    } else {
        return false;
    }
    return true;
}

// Reads a member that is true or false, which a case gives once.
static void read_flag(reader_t *reader, bool *seen, bool *value) {
    if (first_time(reader, seen)) {
        (void)read_boolean(reader, value);
    }
}

// Reads a member of a display case, when name is one: display, resize, image, drawable,
// shader_cache, ends_itself, graphics_checks, present_count or frame_rate_cap. Returns whether it
// was one; a failure shows in reader->failed.
static bool read_display_member(reader_t *reader, const char *name, pp_case_t *result,
                                seen_t *seen) {
    long number = 0;
    if (strcmp(name, "display") == 0) {
        if (first_time(reader, &seen->display)) {
            result->has_display = true;
            read_display(reader, &result->display);
        }
    } else if (strcmp(name, "resize") == 0) {
        if (first_time(reader, &seen->resize)) {
            result->has_resize = true;
            read_display(reader, &result->resize);
        }
    } else if (strcmp(name, "image") == 0) {
        if (first_time(reader, &seen->image)) {
            result->has_image = true;
            read_image(reader, &result->image);
        }
    } else if (strcmp(name, "drawable") == 0) {
        if (first_time(reader, &seen->drawable)) {
            read_drawable(reader, result);
        }
    } else if (strcmp(name, "shader_cache") == 0) {
        read_flag(reader, &seen->shader_cache, &result->shader_cache);
    } else if (strcmp(name, "ends_itself") == 0) {
        read_flag(reader, &seen->ends_itself, &result->ends_itself);
    } else if (strcmp(name, "graphics_checks") == 0) {
        read_flag(reader, &seen->graphics_checks, &result->graphics_checks);
    } else if (strcmp(name, "present_count") == 0) {
        read_flag(reader, &seen->present_count, &result->present_count);
    } else if (strcmp(name, "frame_rate_cap") == 0) {
        if (first_time(reader, &seen->frame_rate_cap)) {
            read_bounded(reader, 1, PP_CASE_MAX_FRAME_RATE_CAP, &number,
                         "\"frame_rate_cap\" must be from 1 to 240");
            result->frame_rate_cap = (unsigned)number;
        }
    } else {
        return false;
    }
    return true;
}

// Reads one member; a failure shows in reader->failed.
static void read_member(reader_t *reader, pp_case_t *result, seen_t *seen) {
    char *name = read_string(reader);
    if (name == NULL || !take(reader, ':', "expected : after a member's name")) {
        free(name);
        return;
    }
    if (!read_program_member(reader, name, result, seen) &&
        !read_run_member(reader, name, result, seen) &&
        !read_pool_member(reader, name, result, seen) &&
        !read_place_member(reader, name, result, seen) &&
        !read_display_member(reader, name, result, seen)) {
        fail_at(reader,
                "unknown member; a case has program, arguments, companions, "
                "companions_architecture, launch_as, "
                "launch_refused, left_behind, stop_at, dock_host, second_process, error_contains, "
                "environment, runs, timeout_seconds, exit_code, unhandled_exception, expected, "
                "expected_later, session, pool_mib, pool_check, pool_image_regions, display, "
                "resize, image, drawable, shader_cache, ends_itself, graphics_checks, "
                "present_count, frame_rate_cap, program_folder, working_folder, "
                "case_sensitive_volume, memory, memory_tier, audio, input, device_like, "
                "keep_prefix, steam_token, architecture, taken_addresses, children, "
                "blocked_programs, helper_programs, modes and dead_names_max");
    }
    free(name);
}

// The smoke script needs the display and an image, and no resize.
static bool check_input_of_smoke(reader_t *reader, const seen_t *seen) {
    if (!seen->display) {
        fail_at(reader, "\"input\" as \"smoke\" needs \"display\"");
        return false;
    }
    if (seen->resize) {
        fail_at(reader, "\"input\" as \"smoke\" does not go with \"resize\"");
        return false;
    }
    if (!seen->image) {
        fail_at(reader, "\"input\" as \"smoke\" needs \"image\"");
        return false;
    }
    return true;
}

// The scripts of the check program need the display. The two for the program as it ships wait for
// its line about the sound too, so its sound has to play, into the capture back end.
static bool check_input_of_check_program(reader_t *reader, const pp_case_t *result,
                                         const seen_t *seen) {
    if (!seen->display) {
        fail_at(reader, "\"input\" for the check program needs \"display\"");
        return false;
    }
    if (result->input == PP_CASE_INPUT_GAMECHECK) {
        if (seen->resize || seen->image || seen->audio) {
            fail_at(reader, "\"input\" does not go with \"resize\", \"image\" or \"audio\"");
            return false;
        }
        return true;
    }
    if (seen->resize || seen->image || result->audio != PP_CASE_AUDIO_UNCHECKED) {
        fail_at(reader, "\"input\" as \"gamecheck_product\" or \"gamecheck_quit\" needs "
                        "\"audio\" as \"unchecked\", and does not go with \"resize\" or "
                        "\"image\"");
        return false;
    }
    return true;
}

// Whether the members beside "input" go with it. The whole script and the text need the monitor of
// a display; the script's gamepad states alone are for a program without a window, which loads no
// display driver. The smoke script needs the display and an image, because smoke.exe with --hold
// waits for the file that the image check makes, and goes with audio and a memory stub too,
// because smoke.exe makes all of them in one run; the others take none of them. The touches of a
// small window need the display, and say themselves what the layer shows.
static bool check_input(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (!seen->input) {
        return true;
    }
    if ((result->input == PP_CASE_INPUT_SEQUENCE || result->input == PP_CASE_INPUT_DRAIN) &&
        !seen->display) {
        fail_at(reader, "\"input\" as \"sequence\" or \"drain\" needs \"display\"");
        return false;
    }
    if (result->input == PP_CASE_INPUT_TEXT && !seen->display) {
        fail_at(reader, "\"input\" as \"text\" needs \"display\"");
        return false;
    }
    if ((result->input == PP_CASE_INPUT_WINDOW || result->input == PP_CASE_INPUT_SCREEN_SIZES ||
         result->input == PP_CASE_INPUT_CLOSE) &&
        !seen->display) {
        fail_at(reader, "\"input\" as \"window\", \"screen_sizes\" or \"close\" needs \"display\"");
        return false;
    }
    if (result->input == PP_CASE_INPUT_GAMECHECK ||
        result->input == PP_CASE_INPUT_GAMECHECK_PRODUCT ||
        result->input == PP_CASE_INPUT_GAMECHECK_QUIT) {
        return check_input_of_check_program(reader, result, seen);
    }
    if (result->input == PP_CASE_INPUT_SMOKE) {
        return check_input_of_smoke(reader, seen);
    }
    if (result->input == PP_CASE_INPUT_PADS && seen->display) {
        fail_at(reader, "\"input\" as \"pads\" does not go with \"display\"");
        return false;
    }
    if (result->input == PP_CASE_INPUT_GAMING && seen->display) {
        fail_at(reader, "\"input\" as \"gaming_input\" does not go with \"display\"");
        return false;
    }
    if ((result->input == PP_CASE_INPUT_DIRECT || result->input == PP_CASE_INPUT_ONE_PAD ||
         result->input == PP_CASE_INPUT_JOYSTICKS) &&
        seen->display) {
        fail_at(reader, "\"input\" for DirectInput does not go with \"display\"");
        return false;
    }
    if (seen->resize || seen->image || seen->audio) {
        fail_at(reader, "\"input\" does not go with \"resize\", \"image\" or \"audio\"");
        return false;
    }
    return true;
}

// DXMT's isWhitespace (src/util/config/config.cpp of the fork): a space, a tab or a carriage
// return. isspace() also takes a line feed, a vertical tab and a form feed, which DXMT does not.
static bool is_dxmt_white(char letter) {
    switch (letter) {
    case ' ':
    case '\t':
    case '\r':
        return true;
    default:
        return false;
    }
}

// Moves past the white space at the start of a run of text, which ends at end.
static const char *skip_white(const char *text, const char *end) {
    while (text < end && is_dxmt_white(*text)) {
        text++;
    }
    return text;
}

// Reads one entry of a DXMT_CONFIG value, length bytes long, the way DXMT does: a key, then =,
// then a value that ends at the first white space. When the entry sets the cap, it stores the
// whole number that the entry gives in *cap, or UINT_MAX when the value is no whole number, and
// returns true.
static bool read_cap_entry(const char *entry, size_t length, unsigned *cap) {
    const size_t key_length = strlen(PP_CASE_DXMT_CAP_KEY);
    const char *end = entry + length;
    entry = skip_white(entry, end);
    if ((size_t)(end - entry) < key_length ||
        strncmp(entry, PP_CASE_DXMT_CAP_KEY, key_length) != 0) {
        return false;
    }
    entry = skip_white(entry + key_length, end);
    if (entry == end || *entry != '=') {
        return false;
    }
    entry = skip_white(entry + 1, end);
    unsigned value = 0U;
    size_t digits = 0U;
    while (entry < end && digits < PP_CASE_CAP_DIGITS_MAX && isdigit((unsigned char)*entry) != 0) {
        value = (value * 10U) + (unsigned)(*entry - '0');
        digits++;
        entry++;
    }
    *cap = UINT_MAX;
    if (digits > 0U && (entry == end || is_dxmt_white(*entry))) {
        *cap = value;
    }
    return true;
}

// The cap that a DXMT_CONFIG value sets, read as DXMT reads the variable (src/util/config/
// config.cpp of the fork): entries apart by semicolons, and the last entry of a name winning.
// Returns 0 when no entry sets the cap, and UINT_MAX when the last one is no whole number.
static unsigned dxmt_config_cap(const char *config) {
    unsigned cap = 0U;
    const char *entry = config;
    for (;;) {
        const char *semicolon = strchr(entry, ';');
        const size_t length = semicolon == NULL ? strlen(entry) : (size_t)(semicolon - entry);
        unsigned entry_cap = 0U;
        if (read_cap_entry(entry, length, &entry_cap)) {
            cap = entry_cap;
        }
        if (semicolon == NULL) {
            return cap;
        }
        entry = semicolon + 1;
    }
}

// Whether a DXMT_CONFIG value has an entry that starts with "[", which DXMT reads as a section
// line: the options after it apply only to the program that it names, so a cap there is not one
// that the case's program gets.
static bool dxmt_config_has_section(const char *config) {
    const char *entry = config;
    for (;;) {
        const char *semicolon = strchr(entry, ';');
        const char *end = semicolon == NULL ? entry + strlen(entry) : semicolon;
        const char *first = skip_white(entry, end);
        if (first < end && *first == '[') {
            return true;
        }
        if (semicolon == NULL) {
            return false;
        }
        entry = semicolon + 1;
    }
}

// Holds "frame_rate_cap" to the cap that the case's DXMT_CONFIG passes to DXMT, in both
// directions: the report of the cap's interval is for the cap that DXMT gets, so neither may
// change without the other, and a cap in the environment is never left unreported.
static void check_frame_rate_cap(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    const char *config = variable_value(result, "DXMT_CONFIG");
    const unsigned configured = config == NULL ? 0U : dxmt_config_cap(config);
    if (seen->frame_rate_cap && config != NULL && dxmt_config_has_section(config)) {
        fail_at(reader, "the DXMT_CONFIG of a case with \"frame_rate_cap\" holds no \"[section]\" "
                        "entry, because DXMT applies the options that follow it only to the named "
                        "program");
        return;
    }
    if (seen->frame_rate_cap && configured != result->frame_rate_cap) {
        fail_at(reader, "\"frame_rate_cap\" must be the whole number that the DXMT_CONFIG of "
                        "\"environment\" gives d3d11.preferredMaxFrameRate");
    } else if (!seen->frame_rate_cap && configured != 0U) {
        fail_at(reader, "a DXMT_CONFIG that sets d3d11.preferredMaxFrameRate needs "
                        "\"frame_rate_cap\" with the same number");
    }
}

// What a device-like case needs: the pool, a program folder, no variables of its own, and a second
// run, which is the one that finds the first run's prefix.
static bool check_device_like(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (!seen->device_like) {
        return true;
    }
    if (!result->program_folder || !seen->pool_mib || seen->environment) {
        fail_at(reader, "\"device_like\" needs \"program_folder\": true and \"pool_mib\", and no "
                        "\"environment\"");
        return false;
    }
    if (result->runs < 2U) {
        fail_at(reader,
                "\"device_like\" needs \"runs\" of 2 or more, so that a run reuses the prefix "
                "of the run before");
        return false;
    }
    if (seen->display || seen->audio || seen->input || seen->memory || seen->memory_tier) {
        fail_at(reader, "\"device_like\" is for a console program, without \"display\", \"audio\", "
                        "\"input\", \"memory\" or \"memory_tier\"");
        return false;
    }
    return true;
}

// Whether a session case, which runs no program, has a member that describes one: the members
// of the command and of the program's environment.
static bool has_program_member(const seen_t *seen) {
    if (seen->program || seen->arguments || seen->companions || seen->companions_architecture ||
        seen->second_process || seen->error_contains || seen->exit_code ||
        seen->unhandled_exception || seen->expected || seen->expected_later ||
        seen->program_folder || seen->working_folder || seen->case_sensitive_volume ||
        seen->audio || seen->input || seen->device_like || seen->keep_prefix || seen->steam_token ||
        seen->architecture || seen->taken_addresses || seen->children || seen->blocked_programs ||
        seen->helper_programs || seen->launch_as || seen->launch_refused || seen->left_behind ||
        seen->stop_at || seen->dock_host) {
        return true;
    }
    return false;
}

// Whether a session case has a member that describes what a program shows or keeps in memory.
static bool has_display_or_memory_member(const seen_t *seen) {
    if (seen->pool_check || seen->pool_image_regions || seen->display || seen->resize ||
        seen->image || seen->drawable || seen->shader_cache || seen->ends_itself ||
        seen->graphics_checks || seen->present_count || seen->frame_rate_cap || seen->memory ||
        seen->memory_tier) {
        return true;
    }
    return false;
}

// Checks a session case: it runs no program, and it needs timeout_seconds.
static void check_session(reader_t *reader, const seen_t *seen) {
    if (has_program_member(seen) || has_display_or_memory_member(seen)) {
        fail_at(reader,
                "a session case runs no program, so it has no program, arguments, companions, "
                "companions_architecture, "
                "launch_as, launch_refused, left_behind, stop_at, dock_host, second_process, "
                "error_contains, "
                "exit_code, unhandled_exception, expected, expected_later, "
                "pool_check, pool_image_regions, display, resize, image, drawable, shader_cache, "
                "ends_itself, graphics_checks, present_count, frame_rate_cap, program_folder, "
                "working_folder, "
                "case_sensitive_volume, memory, memory_tier, audio, input, device_like, "
                "keep_prefix, steam_token, architecture, taken_addresses, children, "
                "blocked_programs or "
                "helper_programs");
    } else if (!seen->timeout) {
        fail_at(reader, "a session case needs timeout_seconds");
    }
}

// What a working folder needs: the program folder that it is relative to, and a name. The host
// checks the rest.
static bool check_working_folder(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (!seen->working_folder) {
        return true;
    }
    if (!result->program_folder || result->working_folder[0] == '\0') {
        fail_at(reader, "\"working_folder\" needs \"program_folder\": true and must not be empty");
        return false;
    }
    return true;
}

// What a case with taken addresses needs: a program that never runs has no output, no exit code
// of its own and nothing to show, and only a 32-bit program needs a window.
static bool check_taken(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (!seen->taken_addresses) {
        return true;
    }
    if (seen->exit_code || seen->expected || seen->display || seen->audio || seen->input ||
        seen->device_like || seen->memory_tier || seen->pool_check || seen->second_process ||
        seen->children || seen->graphics_checks) {
        fail_at(reader, "\"taken_addresses\" is for a program that cannot start, without "
                        "exit_code, expected, display, audio, input, device_like, memory_tier, "
                        "pool_check, second_process, children or graphics_checks");
        return false;
    }
    if ((result->taken == PP_CASE_TAKEN_WINDOWS) != (result->architecture == PP_CASE_X86)) {
        fail_at(reader, "\"taken_addresses\" is \"windows\" for a program of \"architecture\" "
                        "\"x86\", and \"image_base\" for any other");
        return false;
    }
    return true;
}

// What a case with "launch_as" and "launch_refused" needs: a file name of another program, and
// nothing that a program which the session never runs could use or show.
static bool check_launch(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (seen->launch_as && !is_file_name(result->launch_as, ".exe")) {
        fail_at(reader, "\"launch_as\" must be a file name ending in .exe, without a folder");
        return false;
    }
    if (!seen->launch_refused) {
        return true;
    }
    if (seen->exit_code || seen->expected || seen->display || seen->audio || seen->input ||
        seen->device_like || seen->memory || seen->memory_tier || seen->pool_check ||
        seen->second_process || seen->steam_token || seen->children || seen->taken_addresses ||
        seen->graphics_checks) {
        fail_at(reader, "\"launch_refused\" is for a program that never runs, without exit_code, "
                        "expected, display, audio, input, device_like, memory, memory_tier, "
                        "pool_check, second_process, steam_token, children, taken_addresses or "
                        "graphics_checks");
        return false;
    }
    return true;
}

// What a case with "left_behind", "stop_at" and "dock_host" needs: a program that runs, and for
// the second a line and nothing else that the harness does while the program runs.
static bool check_end(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if ((seen->left_behind || seen->stop_at || result->dock_host) && pp_case_never_runs(result)) {
        fail_at(
            reader,
            "\"left_behind\", \"stop_at\" and \"dock_host\" are for a program that runs, without "
            "taken_addresses and launch_refused");
        return false;
    }
    if (seen->stop_at && (result->stop_at[0] == '\0' || seen->display || seen->audio ||
                          seen->input || seen->second_process)) {
        fail_at(reader, "\"stop_at\" is a line, for a case without display, audio, input and "
                        "second_process");
        return false;
    }
    return true;
}

// Checks that a case which keeps its prefix has a later run to keep it for. Returns whether it is
// fine.
static bool check_keep_prefix(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (result->keep_prefix && (result->runs < 2U || seen->device_like)) {
        fail_at(reader, "\"keep_prefix\" needs \"runs\" of 2 or more, and no \"device_like\", "
                        "which keeps the prefix by itself");
        return false;
    }
    return true;
}

// Checks the members that say how a run is judged: graphics_checks, unhandled_exception and
// expected_later. Returns whether they are fine.
static bool check_judging(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (seen->graphics_checks && seen->image) {
        fail_at(reader, "\"graphics_checks\" does not go with \"image\", which has these checks");
        return false;
    }
    // Wine turns its error output off there, and DXMT's log goes the same way, so neither a check
    // of the graphics layer nor one for Wine's report could see anything.
    if ((result->graphics_checks || result->unhandled_exception) &&
        result->device_like == PP_CASE_DEVICE_DEV_NULL) {
        fail_at(reader, "\"graphics_checks\" and \"unhandled_exception\" do not go with "
                        "\"device_like\" as \"dev_null\", whose error output is /dev/null");
        return false;
    }
    if (result->unhandled_exception && (!seen->exit_code || result->exit_code <= 0xFFU)) {
        fail_at(reader, "\"unhandled_exception\" needs an \"exit_code\" in the form of a string, "
                        "the code of the exception");
        return false;
    }
    // A case with "device_like" has "runs" of 2 or more (check_device_like).
    if (seen->expected_later && (!seen->device_like || result->runs < 2U)) {
        fail_at(reader, "\"expected_later\" needs \"runs\" of 2 or more and \"device_like\", "
                        "whose runs after the first find what it left");
        return false;
    }
    return true;
}

// Checks the members that need another one, or do not go with another one. Returns whether
// they are fine.
static bool check_needs(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (seen->ends_itself &&
        (!seen->display || seen->resize || seen->image || seen->input || seen->frame_rate_cap)) {
        fail_at(reader, "\"ends_itself\" needs \"display\", and none of \"resize\", \"image\", "
                        "\"input\" and \"frame_rate_cap\"");
        return false;
    }
    if (seen->resize && !seen->display) {
        fail_at(reader, "\"resize\" needs \"display\"");
        return false;
    }
    if (seen->error_contains && result->device_like == PP_CASE_DEVICE_DEV_NULL) {
        fail_at(reader, "\"error_contains\" does not go with \"device_like\" as \"dev_null\", "
                        "whose error output is /dev/null");
        return false;
    }
    if (seen->children && result->modes == PP_CASE_MODE_MULTI) {
        fail_at(reader, "\"children\" does not go with \"modes\" that names \"multi\" alone, which "
                        "does not see the session's processes");
        return false;
    }
    if (result->audio == PP_CASE_AUDIO_CHILDREN &&
        (!seen->children || result->children.ended_max != 0U)) {
        fail_at(reader, "\"audio\" as \"children\" needs \"children\" without ended_max, which "
                        "says how many streams there are");
        return false;
    }
    if ((seen->blocked_programs || seen->helper_programs) && !result->program_folder) {
        fail_at(reader, "\"blocked_programs\" and \"helper_programs\" need \"program_folder\": "
                        "true, the folder that their paths start from");
        return false;
    }
    if ((seen->image || seen->shader_cache) && !seen->display) {
        fail_at(reader, "\"image\" and \"shader_cache\" need \"display\"");
        return false;
    }
    if (seen->drawable && !seen->image && result->input != PP_CASE_INPUT_WINDOW) {
        fail_at(reader, "\"drawable\" needs \"image\", or \"input\" as \"window\"");
        return false;
    }
    if (seen->present_count && !seen->display) {
        fail_at(reader, "\"present_count\" needs \"display\"");
        return false;
    }
    if (seen->frame_rate_cap && !seen->display) {
        fail_at(reader, "\"frame_rate_cap\" needs \"display\"");
        return false;
    }
    return check_keep_prefix(reader, result, seen);
}

// Checks "modes" against what rules a mode out: multi mode has no session API, and the other modes
// have no pool of the case's size.
static bool check_modes(reader_t *reader, const pp_case_t *result) {
    if ((result->modes & PP_CASE_MODE_MULTI) != 0U &&
        (result->kind != PP_CASE_PROGRAM || pp_case_needs_session(result))) {
        fail_at(reader, "\"multi\" of \"modes\" skips session cases and any with display, memory, "
                        "program_folder, audio, input, keep_prefix, steam_token, a second process, "
                        "taken_addresses, launch_refused, graphics_checks, exit_code above 255, "
                        "left_behind, stop_at or dock_host");
        return false;
    }
    if ((result->modes & (PP_CASE_MODE_SINGLE | PP_CASE_MODE_MULTI)) != 0U &&
        pp_case_needs_pool(result)) {
        fail_at(reader, "\"modes\" names \"single\" or \"multi\", which skip a case with pool_mib, "
                        "pool_check or memory_tier, a case of pool mode only");
        return false;
    }
    return true;
}

// Checks the file names of "companions": each is a name like the program's, or that of a library,
// none is the program's, also not that of "launch_as", and none appears twice.
static void check_companions(reader_t *reader, const pp_case_t *result) {
    for (size_t index = 0; index < result->companion_count; index++) {
        const char *name = result->companions[index];
        if (!is_file_name(name, ".exe") && !is_file_name(name, ".dll")) {
            fail_at(reader, "a name of \"companions\" must be a file name ending in .exe or .dll, "
                            "without a folder");
            return;
        }
        if (strcmp(name, result->program) == 0 || strcmp(name, pp_case_launch_name(result)) == 0) {
            fail_at(reader, "a name of \"companions\" must not be the \"program\" or its "
                            "\"launch_as\"");
            return;
        }
        for (size_t other = 0; other < index; other++) {
            if (strcmp(name, result->companions[other]) == 0) {
                fail_at(reader, "a name appears twice in \"companions\"");
                return;
            }
        }
    }
}

// Checks "second_process": its file names, its arguments, of which none may be empty, because an
// empty string ends the list that the launch takes, and that the case has no member whose checks
// are made for one program in the session. Returns whether it is fine.
static bool check_second_process(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    const pp_case_second_t *second = &result->second_process;
    if (!seen->second_process) {
        return true;
    }
    // A case with "device_like" has "program_folder" too.
    if (seen->display || seen->input || seen->audio || seen->memory_tier ||
        result->program_folder) {
        fail_at(reader, "\"second_process\" does not go with \"display\", \"input\", \"audio\", "
                        "\"memory_tier\", \"device_like\" or \"program_folder\"");
        return false;
    }
    if (second->program != NULL && !is_file_name(second->program, ".exe")) {
        fail_at(reader, "the \"program\" of \"second_process\" must be a file name ending in "
                        ".exe, without a folder");
        return false;
    }
    if (!is_file_name(second->expected, ".txt")) {
        fail_at(reader, "the \"expected\" of \"second_process\" must be a file name ending in "
                        ".txt, without a folder");
        return false;
    }
    for (size_t index = 0; index < second->argument_count; index++) {
        if (second->arguments[index][0] == '\0') {
            fail_at(reader, "an argument of \"second_process\" must not be empty");
            return false;
        }
    }
    return true;
}

static void check_complete(reader_t *reader, const pp_case_t *result, const seen_t *seen) {
    if (seen->session) {
        check_session(reader, seen);
        if (!reader->failed) {
            (void)check_modes(reader, result);
        }
        return;
    }
    if (!check_modes(reader, result) || !check_needs(reader, result, seen) ||
        !check_judging(reader, result, seen)) {
        return;
    }
    check_frame_rate_cap(reader, result, seen);
    if (reader->failed) {
        return;
    }
    if (seen->image && seen->resize) {
        fail_at(reader, "\"image\" and \"resize\" do not go together");
        return;
    }
    if (!check_input(reader, result, seen) || !check_device_like(reader, result, seen) ||
        !check_second_process(reader, result, seen) ||
        !check_working_folder(reader, result, seen) || !check_taken(reader, result, seen) ||
        !check_launch(reader, result, seen) || !check_end(reader, result, seen)) {
        return;
    }
    // Two image regions leave at least one region of generated code, so the pool has three.
    if (result->pool_image_regions > 1U && seen->pool_mib &&
        result->pool_mib <= PP_CASE_MIN_POOL_MIB) {
        fail_at(reader, "\"pool_image_regions\" of 2 needs a \"pool_mib\" above 256, a pool of "
                        "three regions or more");
        return;
    }
    const bool idle = pp_case_never_runs(result);
    if (!seen->program || !seen->timeout || (!idle && (!seen->exit_code || !seen->expected))) {
        fail_at(reader, "a case needs program, timeout_seconds, exit_code and expected");
    } else if (!is_file_name(result->program, ".exe")) {
        fail_at(reader, "\"program\" must be a file name ending in .exe, without a folder");
    } else if (!idle && !is_file_name(result->expected, ".txt")) {
        fail_at(reader, "\"expected\" must be a file name ending in .txt, without a folder");
    } else if (seen->expected_later && !is_file_name(result->expected_later, ".txt")) {
        fail_at(reader, "\"expected_later\" must be a file name ending in .txt, without a folder");
    } else if (seen->companions_architecture && !seen->companions) {
        fail_at(reader, "\"companions_architecture\" needs \"companions\"");
    } else {
        check_companions(reader, result);
    }
}

// Without "companions_architecture" the companions come from the build of the program.
static void default_companions_architecture(pp_case_t *result, const seen_t *seen) {
    if (!seen->companions_architecture) {
        result->companions_architecture = result->architecture;
    }
}

bool pp_case_parse(const char *text, size_t length, pp_case_t *result, char *error,
                   size_t error_size) {
    memset(result, 0, sizeof *result);
    reader_t reader = {text, length, 0U, 1U, error, error_size, false};
    result->runs = 1U;
    result->kind = PP_CASE_PROGRAM;
    result->pool_image_regions = 1U;
    seen_t seen;
    memset(&seen, 0, sizeof seen);
    if (take(&reader, '{', "a case is a JSON object")) {
        if (at(&reader, '}')) {
            reader.position++;
        } else {
            for (;;) {
                read_member(&reader, result, &seen);
                if (reader.failed) {
                    break;
                }
                if (at(&reader, '}')) {
                    reader.position++;
                    break;
                }
                if (!take(&reader, ',', "expected , or } after a member")) {
                    break;
                }
            }
        }
    }
    if (!reader.failed) {
        skip_space(&reader);
        if (reader.position != reader.length) {
            fail_at(&reader, "text follows the case's object");
        }
    }
    if (!reader.failed) {
        default_companions_architecture(result, &seen);
        check_complete(&reader, result, &seen);
    }
    if (reader.failed) {
        pp_case_free(result);
        return false;
    }
    return true;
}

// Whether an entry of an environment of that name length is the variable.
static bool names(const char *entry, size_t length, const char *variable) {
    if (length != strlen(variable)) {
        return false;
    }
    return strncmp(entry, variable, length) == 0;
}

// Whether an entry of an environment names a variable that the app does not set and that a
// device-like case therefore leaves out of its child's environment.
static bool dropped_for_device(const char *entry, const pp_case_t *test) {
    if (test->device_like == PP_CASE_DEVICE_OFF) {
        return false;
    }
    const char *equals = strchr(entry, '=');
    const size_t length = equals == NULL ? strlen(entry) : (size_t)(equals - entry);
    if (names(entry, length, "WINEDEBUG")) {
        return true;
    }
    return names(entry, length, "WINEDLLOVERRIDES");
}

// Whether an entry of an environment, "NAME=value", names WINEPREFIX, the audio driver's capture
// file or a variable that the case sets, which the environment of the case's runs does not
// inherit: multi mode puts the case's values in their place, single mode hands them to the
// session, and only the harness itself names a capture file, for a case with audio.
static bool replaced(const char *entry, const pp_case_t *test) {
    const char *equals = strchr(entry, '=');
    size_t length = equals == NULL ? strlen(entry) : (size_t)(equals - entry);
    if (names(entry, length, "WINEPREFIX") || names(entry, length, PP_AUDIO_CAPTURE_VARIABLE)) {
        return true;
    }
    for (size_t index = 0; index < test->variable_count; index++) {
        if (strncmp(test->variables[index], entry, length) == 0 &&
            test->variables[index][length] == '=') {
            return true;
        }
    }
    return false;
}

char **pp_case_environment(const pp_case_t *test, char *const base[], const char *prefix,
                           char **owned) {
    size_t count = 0;
    while (base[count] != NULL && count < PP_CASE_MAX_ENVIRONMENT) {
        count++;
    }
    char **result = (char **)calloc(count + test->variable_count + 2U, sizeof *result);
    size_t size = strlen("WINEPREFIX=") + strlen(prefix) + 1U;
    *owned = malloc(size);
    if (result == NULL || *owned == NULL) {
        free((void *)result);
        free(*owned);
        *owned = NULL;
        return NULL;
    }
    (void)snprintf(*owned, size, "WINEPREFIX=%s", prefix);
    size_t used = 0;
    for (size_t index = 0; index < count; index++) {
        if (!replaced(base[index], test)) {
            result[used] = base[index];
            used++;
        }
    }
    for (size_t index = 0; index < test->variable_count; index++) {
        result[used] = test->variables[index];
        used++;
    }
    result[used] = *owned;
    return result;
}

// Whether two entries of an environment, "NAME=value", have the same name.
static bool same_name(const char *entry, const char *other) {
    const size_t length = strcspn(other, "=");
    if (strncmp(entry, other, length) != 0) {
        return false;
    }
    return entry[length] == '=';
}

// Whether one of the entries of added, which a NULL ends, has the name of entry.
static bool is_among(const char *entry, char *const added[]) {
    for (size_t index = 0; added[index] != NULL; index++) {
        if (same_name(entry, added[index])) {
            return true;
        }
    }
    return false;
}

char **pp_case_inherited_environment(const pp_case_t *test, char *const base[],
                                     char *const added[]) {
    size_t count = 0;
    while (base[count] != NULL && count < PP_CASE_MAX_ENVIRONMENT) {
        count++;
    }
    size_t added_count = 0;
    while (added[added_count] != NULL) {
        added_count++;
    }
    char **result = (char **)calloc(count + added_count + 1U, sizeof *result);
    if (result == NULL) {
        return NULL;
    }
    size_t used = 0;
    for (size_t index = 0; index < count; index++) {
        if (!replaced(base[index], test) && !dropped_for_device(base[index], test) &&
            !is_among(base[index], added)) {
            result[used] = base[index];
            used++;
        }
    }
    for (size_t index = 0; index < added_count; index++) {
        result[used] = added[index];
        used++;
    }
    return result;
}

char *pp_read_file(const char *path, size_t limit, size_t *length, char *error, size_t error_size) {
    FILE *file = fopen(path, "rb");
    if (file == NULL) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "cannot open %s: %s", path, reason);
        return NULL;
    }
    char *text = malloc(limit + 1U);
    size_t read = text == NULL ? 0U : fread(text, 1U, limit + 1U, file);
    bool failed = text == NULL;
    if (ferror(file) != 0) {
        failed = true;
    }
    (void)fclose(file);
    if (failed) {
        (void)snprintf(error, error_size, "cannot read %s", path);
        free(text);
        return NULL;
    }
    if (read > limit) {
        (void)snprintf(error, error_size, "%s is too long", path);
        free(text);
        return NULL;
    }
    text[read] = '\0';
    *length = read;
    return text;
}

bool pp_case_read(const char *path, pp_case_t *result, char *error, size_t error_size) {
    size_t length = 0;
    char *text = pp_read_file(path, PP_CASE_MAX_SIZE, &length, error, error_size);
    if (text == NULL) {
        memset(result, 0, sizeof *result);
        return false;
    }
    bool parsed = pp_case_parse(text, length, result, error, error_size);
    free(text);
    return parsed;
}

void pp_case_free(pp_case_t *value) {
    free(value->program);
    free(value->launch_as);
    free(value->stop_at);
    for (size_t index = 0; index < value->argument_count; index++) {
        free(value->arguments[index]);
    }
    for (size_t index = 0; index < value->companion_count; index++) {
        free(value->companions[index]);
    }
    free(value->second_process.program);
    for (size_t index = 0; index < value->second_process.argument_count; index++) {
        free(value->second_process.arguments[index]);
    }
    free(value->second_process.expected);
    for (size_t index = 0; index < value->error_contains_count; index++) {
        free(value->error_contains[index]);
    }
    for (size_t index = 0; index < value->blocked_program_count; index++) {
        free(value->blocked_programs[index]);
    }
    for (size_t index = 0; index < value->helper_program_count; index++) {
        free(value->helper_programs[index]);
    }
    for (size_t index = 0; index < value->variable_count; index++) {
        free(value->variables[index]);
    }
    free(value->working_folder);
    free(value->expected);
    free(value->expected_later);
    memset(value, 0, sizeof *value);
}
