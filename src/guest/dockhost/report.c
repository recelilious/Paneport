// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "report.h"

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// How often dock_report_end looks whether the lock is free, in milliseconds.
#define LOCK_INTERVAL 10U

// The most decimal digits of a 64-bit number.
#define DIGITS_MAX 20U

// The longest ID of the interface record.
#define ID_MAX 8U

static const char *const fact_names[DOCK_FACTS] = {
    [DOCK_FACT_LIBRARY_SIZE] = "library-size",
    [DOCK_FACT_LIBRARY_SHA256] = "library-sha256",
    [DOCK_FACT_EXPORT_X1] = "export-x1",
    [DOCK_FACT_EXPORT_X2] = "export-x2",
    [DOCK_FACT_EXPORT_X3] = "export-x3",
    [DOCK_FACT_OBJECT] = "object",
    [DOCK_FACT_FAILURE_CODE] = "failure-code",
    [DOCK_FACT_GUARD] = "guard",
    [DOCK_FACT_CLOSE_BYTE] = "close-byte",
    [DOCK_FACT_TIME_LIBRARY] = "time-library",
    [DOCK_FACT_TIME_EXPORTS] = "time-exports",
    [DOCK_FACT_TIME_OBJECT] = "time-object",
    [DOCK_FACT_TIME_CLOSE] = "time-close",
    [DOCK_FACT_TIME_WAIT] = "time-wait",
    [DOCK_FACT_THREADS_BEFORE] = "threads-before",
    [DOCK_FACT_THREADS_AFTER] = "threads-after",
    [DOCK_FACT_MODULES] = "modules",
    [DOCK_FACT_GUARD_X1] = "guard-x1",
    [DOCK_FACT_GUARD_C3] = "guard-c3",
    [DOCK_FACT_GUARD_C4] = "guard-c4",
    [DOCK_FACT_GUARD_C5] = "guard-c5",
    [DOCK_FACT_GUARD_C6] = "guard-c6",
    [DOCK_FACT_GUARD_C7] = "guard-c7",
    [DOCK_FACT_ANSWER_C2] = "answer-c2",
    [DOCK_FACT_ANSWER_C10] = "answer-c10",
    [DOCK_FACT_ANSWER_C11] = "answer-c11",
    [DOCK_FACT_ANSWER_C1_OPEN] = "answer-c1-open",
    [DOCK_FACT_ANSWER_C3] = "answer-c3",
    [DOCK_FACT_ANSWER_C4] = "answer-c4",
    [DOCK_FACT_ANSWER_C5] = "answer-c5",
    [DOCK_FACT_ANSWER_C6] = "answer-c6",
    [DOCK_FACT_ANSWER_C7] = "answer-c7",
    [DOCK_FACT_ANSWER_X2] = "answer-x2",
    [DOCK_FACT_ANSWER_B1] = "answer-b1",
    [DOCK_FACT_ANSWER_SIZES] = "answer-sizes",
    [DOCK_FACT_ANSWER_H4] = "answer-h4",
    [DOCK_FACT_ANSWER_H5] = "answer-h5",
    [DOCK_FACT_ANSWER_U3] = "answer-u3",
    [DOCK_FACT_ANSWER_U4] = "answer-u4",
    [DOCK_FACT_ANSWER_U15] = "answer-u15",
    [DOCK_FACT_ANSWER_U16] = "answer-u16",
    [DOCK_FACT_ANSWER_U20] = "answer-u20",
    [DOCK_FACT_ANSWER_U22] = "answer-u22",
    [DOCK_FACT_ANSWER_A2] = "answer-a2",
    [DOCK_FACT_ANSWER_A3] = "answer-a3",
    [DOCK_FACT_ANSWER_C13] = "answer-c13",
    [DOCK_FACT_ANSWER_C1_CLOSED] = "answer-c1-closed",
    [DOCK_FACT_VALUE_H5] = "value-h5",
    [DOCK_FACT_VALUE_U4] = "value-u4",
    [DOCK_FACT_VALUE_U5] = "value-u5",
    [DOCK_FACT_VALUE_U16] = "value-u16",
    [DOCK_FACT_VALUE_A2] = "value-a2",
    [DOCK_FACT_LENGTH_A3] = "length-a3",
    [DOCK_FACT_EVENTS] = "events",
    [DOCK_FACT_EVENTS_KNOWN] = "events-known",
    [DOCK_FACT_EVENTS_OWN_USER] = "events-own-user",
    [DOCK_FACT_EVENTS_E1] = "events-e1",
    [DOCK_FACT_EVENTS_E2] = "events-e2",
    [DOCK_FACT_EVENTS_E3] = "events-e3",
    [DOCK_FACT_SIZE_EVENT] = "size-event",
    [DOCK_FACT_ENDED_AT] = "ended-at",
    [DOCK_FACT_SHUTDOWN] = "shutdown",
    [DOCK_FACT_TIME_SESSION] = "time-session",
    [DOCK_FACT_TIME_INTERFACES] = "time-interfaces",
    [DOCK_FACT_TIME_EVENTS] = "time-events",
    [DOCK_FACT_TIME_ANSWERS] = "time-answers",
    [DOCK_FACT_TIME_SHUTDOWN] = "time-shutdown",
    [DOCK_FACT_MODE] = "mode",
    [DOCK_FACT_TOKEN] = "token",
    [DOCK_FACT_TOKEN_WIPED] = "token-wiped",
    [DOCK_FACT_EVENTS_DROPPED] = "events-dropped",
    [DOCK_FACT_ANSWER_X2_IN] = "answer-x2-in",
    [DOCK_FACT_ANSWER_B1_IN] = "answer-b1-in",
    [DOCK_FACT_ANSWER_SIZES_IN] = "answer-sizes-in",
    [DOCK_FACT_SIZE_EVENT_IN] = "size-event-in",
    [DOCK_FACT_ANSWER_U2] = "answer-u2",
    [DOCK_FACT_VALUE_U2] = "value-u2",
    [DOCK_FACT_REFUSAL] = "refusal",
    [DOCK_FACT_REFUSAL_RESULT] = "refusal-result",
    [DOCK_FACT_REFUSAL_RETRIES] = "refusal-retries",
    [DOCK_FACT_E5_SEEN] = "e5-seen",
    [DOCK_FACT_ANSWER_E5] = "answer-e5",
    [DOCK_FACT_VALUE_U6] = "value-u6",
    [DOCK_FACT_ANSWER_U3_IN] = "answer-u3-in",
    [DOCK_FACT_ANSWER_U4_IN] = "answer-u4-in",
    [DOCK_FACT_VALUE_U4_IN] = "value-u4-in",
    [DOCK_FACT_VALUE_U5_IN] = "value-u5-in",
    [DOCK_FACT_VALUE_U7] = "value-u7",
    [DOCK_FACT_VALUE_A13] = "value-a13",
    [DOCK_FACT_LATER_END] = "later-end",
    [DOCK_FACT_LICENSES_REST] = "licenses-rest",
    [DOCK_FACT_ANSWER_I2] = "answer-i2",
    [DOCK_FACT_ANSWER_U10_KNOWN] = "answer-u10-known",
    [DOCK_FACT_ANSWER_U10_OTHER] = "answer-u10-other",
    [DOCK_FACT_ANSWER_U11] = "answer-u11",
    [DOCK_FACT_ANSWER_U11_KNOWN] = "answer-u11-known",
    [DOCK_FACT_ANSWER_U10_LIST] = "answer-u10-list",
    [DOCK_FACT_ANSWER_A1] = "answer-a1",
    [DOCK_FACT_LAYOUT_A1] = "layout-a1",
    [DOCK_FACT_SIGN_OFF] = "sign-off",
    [DOCK_FACT_ANSWER_U3_OFF] = "answer-u3-off",
    [DOCK_FACT_ANSWER_U4_OFF] = "answer-u4-off",
    [DOCK_FACT_VALUE_U4_OFF] = "value-u4-off",
    [DOCK_FACT_TIME_TOKEN] = "time-token",
    [DOCK_FACT_TIME_SIGN_IN] = "time-sign-in",
    [DOCK_FACT_TIME_SIGNED_IN] = "time-signed-in",
    [DOCK_FACT_TIME_LICENSES] = "time-licenses",
    [DOCK_FACT_TIME_SIGN_OFF] = "time-sign-off",
};

// The facts of each version, in the order in which the end of a report names the missing ones.
static const enum dock_fact first_facts[] = {
    DOCK_FACT_LIBRARY_SIZE,  DOCK_FACT_LIBRARY_SHA256, DOCK_FACT_EXPORT_X1,
    DOCK_FACT_EXPORT_X2,     DOCK_FACT_EXPORT_X3,      DOCK_FACT_OBJECT,
    DOCK_FACT_FAILURE_CODE,  DOCK_FACT_GUARD,          DOCK_FACT_CLOSE_BYTE,
    DOCK_FACT_TIME_LIBRARY,  DOCK_FACT_TIME_EXPORTS,   DOCK_FACT_TIME_OBJECT,
    DOCK_FACT_TIME_CLOSE,    DOCK_FACT_TIME_WAIT,      DOCK_FACT_THREADS_BEFORE,
    DOCK_FACT_THREADS_AFTER, DOCK_FACT_MODULES,
};
static const enum dock_fact second_facts[] = {
    DOCK_FACT_LIBRARY_SIZE,     DOCK_FACT_LIBRARY_SHA256, DOCK_FACT_EXPORT_X1,
    DOCK_FACT_EXPORT_X2,        DOCK_FACT_EXPORT_X3,      DOCK_FACT_OBJECT,
    DOCK_FACT_FAILURE_CODE,     DOCK_FACT_GUARD_X1,       DOCK_FACT_GUARD_C3,
    DOCK_FACT_GUARD_C4,         DOCK_FACT_GUARD_C5,       DOCK_FACT_GUARD_C6,
    DOCK_FACT_GUARD_C7,         DOCK_FACT_ANSWER_C2,      DOCK_FACT_ANSWER_C10,
    DOCK_FACT_ANSWER_C11,       DOCK_FACT_ANSWER_C1_OPEN, DOCK_FACT_ANSWER_C3,
    DOCK_FACT_ANSWER_C4,        DOCK_FACT_ANSWER_C5,      DOCK_FACT_ANSWER_C6,
    DOCK_FACT_ANSWER_C7,        DOCK_FACT_ANSWER_X2,      DOCK_FACT_ANSWER_B1,
    DOCK_FACT_ANSWER_SIZES,     DOCK_FACT_ANSWER_H4,      DOCK_FACT_ANSWER_H5,
    DOCK_FACT_ANSWER_U3,        DOCK_FACT_ANSWER_U4,      DOCK_FACT_ANSWER_U15,
    DOCK_FACT_ANSWER_U16,       DOCK_FACT_ANSWER_U20,     DOCK_FACT_ANSWER_U22,
    DOCK_FACT_ANSWER_A2,        DOCK_FACT_ANSWER_A3,      DOCK_FACT_ANSWER_C13,
    DOCK_FACT_ANSWER_C1_CLOSED, DOCK_FACT_VALUE_H5,       DOCK_FACT_VALUE_U4,
    DOCK_FACT_VALUE_U5,         DOCK_FACT_VALUE_U16,      DOCK_FACT_VALUE_A2,
    DOCK_FACT_LENGTH_A3,        DOCK_FACT_EVENTS,         DOCK_FACT_EVENTS_KNOWN,
    DOCK_FACT_EVENTS_OWN_USER,  DOCK_FACT_EVENTS_E1,      DOCK_FACT_EVENTS_E2,
    DOCK_FACT_EVENTS_E3,        DOCK_FACT_SIZE_EVENT,     DOCK_FACT_ENDED_AT,
    DOCK_FACT_SHUTDOWN,         DOCK_FACT_TIME_LIBRARY,   DOCK_FACT_TIME_EXPORTS,
    DOCK_FACT_TIME_OBJECT,      DOCK_FACT_TIME_SESSION,   DOCK_FACT_TIME_INTERFACES,
    DOCK_FACT_TIME_EVENTS,      DOCK_FACT_TIME_ANSWERS,   DOCK_FACT_TIME_SHUTDOWN,
    DOCK_FACT_THREADS_BEFORE,   DOCK_FACT_THREADS_AFTER,  DOCK_FACT_MODULES,
};
static const enum dock_fact third_facts[] = {
    DOCK_FACT_MODE,
    DOCK_FACT_TOKEN,
    DOCK_FACT_TOKEN_WIPED,
    DOCK_FACT_LIBRARY_SIZE,
    DOCK_FACT_LIBRARY_SHA256,
    DOCK_FACT_EXPORT_X1,
    DOCK_FACT_EXPORT_X2,
    DOCK_FACT_EXPORT_X3,
    DOCK_FACT_OBJECT,
    DOCK_FACT_FAILURE_CODE,
    DOCK_FACT_GUARD_X1,
    DOCK_FACT_GUARD_C3,
    DOCK_FACT_GUARD_C4,
    DOCK_FACT_GUARD_C5,
    DOCK_FACT_GUARD_C6,
    DOCK_FACT_GUARD_C7,
    DOCK_FACT_ANSWER_C2,
    DOCK_FACT_ANSWER_C10,
    DOCK_FACT_ANSWER_C11,
    DOCK_FACT_ANSWER_C1_OPEN,
    DOCK_FACT_ANSWER_C3,
    DOCK_FACT_ANSWER_C4,
    DOCK_FACT_ANSWER_C5,
    DOCK_FACT_ANSWER_C6,
    DOCK_FACT_ANSWER_C7,
    DOCK_FACT_ANSWER_X2,
    DOCK_FACT_ANSWER_B1,
    DOCK_FACT_ANSWER_SIZES,
    DOCK_FACT_ANSWER_H4,
    DOCK_FACT_ANSWER_H5,
    DOCK_FACT_ANSWER_U3,
    DOCK_FACT_ANSWER_U4,
    DOCK_FACT_ANSWER_U15,
    DOCK_FACT_ANSWER_U16,
    DOCK_FACT_ANSWER_U20,
    DOCK_FACT_ANSWER_U22,
    DOCK_FACT_ANSWER_A2,
    DOCK_FACT_ANSWER_A3,
    DOCK_FACT_ANSWER_C13,
    DOCK_FACT_ANSWER_C1_CLOSED,
    DOCK_FACT_VALUE_H5,
    DOCK_FACT_VALUE_U4,
    DOCK_FACT_VALUE_U5,
    DOCK_FACT_VALUE_U16,
    DOCK_FACT_VALUE_A2,
    DOCK_FACT_LENGTH_A3,
    DOCK_FACT_EVENTS,
    DOCK_FACT_EVENTS_KNOWN,
    DOCK_FACT_EVENTS_OWN_USER,
    DOCK_FACT_EVENTS_E1,
    DOCK_FACT_EVENTS_E2,
    DOCK_FACT_EVENTS_E3,
    DOCK_FACT_SIZE_EVENT,
    DOCK_FACT_EVENTS_DROPPED,
    DOCK_FACT_ANSWER_X2_IN,
    DOCK_FACT_ANSWER_B1_IN,
    DOCK_FACT_ANSWER_SIZES_IN,
    DOCK_FACT_SIZE_EVENT_IN,
    DOCK_FACT_ANSWER_U2,
    DOCK_FACT_VALUE_U2,
    DOCK_FACT_REFUSAL,
    DOCK_FACT_REFUSAL_RESULT,
    DOCK_FACT_REFUSAL_RETRIES,
    DOCK_FACT_E5_SEEN,
    DOCK_FACT_ANSWER_E5,
    DOCK_FACT_VALUE_U6,
    DOCK_FACT_ANSWER_U3_IN,
    DOCK_FACT_ANSWER_U4_IN,
    DOCK_FACT_VALUE_U4_IN,
    DOCK_FACT_VALUE_U5_IN,
    DOCK_FACT_VALUE_U7,
    DOCK_FACT_VALUE_A13,
    DOCK_FACT_LATER_END,
    DOCK_FACT_LICENSES_REST,
    DOCK_FACT_ANSWER_I2,
    DOCK_FACT_ANSWER_U10_KNOWN,
    DOCK_FACT_ANSWER_U10_OTHER,
    DOCK_FACT_ANSWER_U11,
    DOCK_FACT_ANSWER_U11_KNOWN,
    DOCK_FACT_ANSWER_U10_LIST,
    DOCK_FACT_ANSWER_A1,
    DOCK_FACT_LAYOUT_A1,
    DOCK_FACT_SIGN_OFF,
    DOCK_FACT_ANSWER_U3_OFF,
    DOCK_FACT_ANSWER_U4_OFF,
    DOCK_FACT_VALUE_U4_OFF,
    DOCK_FACT_ENDED_AT,
    DOCK_FACT_SHUTDOWN,
    DOCK_FACT_TIME_TOKEN,
    DOCK_FACT_TIME_LIBRARY,
    DOCK_FACT_TIME_EXPORTS,
    DOCK_FACT_TIME_OBJECT,
    DOCK_FACT_TIME_SESSION,
    DOCK_FACT_TIME_INTERFACES,
    DOCK_FACT_TIME_EVENTS,
    DOCK_FACT_TIME_ANSWERS,
    DOCK_FACT_TIME_SIGN_IN,
    DOCK_FACT_TIME_SIGNED_IN,
    DOCK_FACT_TIME_LICENSES,
    DOCK_FACT_TIME_SIGN_OFF,
    DOCK_FACT_TIME_SHUTDOWN,
    DOCK_FACT_THREADS_BEFORE,
    DOCK_FACT_THREADS_AFTER,
    DOCK_FACT_MODULES,
};

struct form {
    // The first line with its mark, which names the form that the others have.
    const char *version;
    const enum dock_fact *facts;
    size_t count;
};

static const struct form forms[] = {
    [DOCK_REPORT_FIRST_ROUND] =
        {
            DOCK_REPORT_MARK "version 1",
            first_facts,
            sizeof first_facts / sizeof first_facts[0],
        },
    [DOCK_REPORT_SECOND_ROUND] =
        {
            DOCK_REPORT_MARK "version 2",
            second_facts,
            sizeof second_facts / sizeof second_facts[0],
        },
    [DOCK_REPORT_THIRD_ROUND] =
        {
            DOCK_REPORT_MARK "version 3",
            third_facts,
            sizeof third_facts / sizeof third_facts[0],
        },
};

struct line {
    char text[DOCK_REPORT_LINE_MAX];
    size_t length;
};

// The main thread reports, and the watch writes the end when a limit is over.
static SRWLOCK lock = SRWLOCK_INIT;
static bool reported[DOCK_FACTS];
static bool has_version;
static enum dock_report_version version = DOCK_REPORT_FIRST_ROUND;
// The faults that stand in the report, as their lines.
static struct line faults[DOCK_REPORT_FAULTS_MAX];
static unsigned fault_count;

static void add(struct line *line, const char *text) {
    // One byte stays free for the line feed.
    for (; *text != '\0' && line->length + 1U < sizeof line->text; text++) {
        line->text[line->length] = *text;
        line->length++;
    }
}

static void add_number(struct line *line, uint64_t number) {
    char digits[DIGITS_MAX + 1U];
    size_t start = DIGITS_MAX;
    digits[start] = '\0';
    do {
        start--;
        digits[start] = (char)('0' + (int)(number % 10U));
        number /= 10U;
    } while (number > 0U);
    add(line, digits + start);
}

static struct line begin_line(void) {
    struct line line = {.length = 0U};
    add(&line, DOCK_REPORT_MARK);
    return line;
}

// Called with the lock held, like everything below that begins with write_.
static void write_line(struct line *line) {
    line->text[line->length] = '\n';
    DWORD written = 0;
    // Nothing can be done about an output that takes no line.
    (void)WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), line->text, (DWORD)(line->length + 1U),
                    &written, NULL);
}

static void write_words(const char *first, const char *second) {
    struct line line = begin_line();
    add(&line, first);
    add(&line, " ");
    add(&line, second);
    write_line(&line);
}

static void write_fact(enum dock_fact fact, const char *value) {
    if (!reported[fact]) {
        reported[fact] = true;
        write_words(fact_names[fact], value);
    }
}

static void write_version(void) {
    if (!has_version) {
        has_version = true;
        struct line line = {.length = 0U};
        add(&line, forms[version].version);
        write_line(&line);
    }
}

void dock_report_choose(enum dock_report_version chosen) {
    AcquireSRWLockExclusive(&lock);
    version = chosen;
    ReleaseSRWLockExclusive(&lock);
}

void dock_report_begin(void) {
    AcquireSRWLockExclusive(&lock);
    write_version();
    ReleaseSRWLockExclusive(&lock);
}

void dock_report_step(const char *name) {
    AcquireSRWLockExclusive(&lock);
    write_words("step", name);
    ReleaseSRWLockExclusive(&lock);
}

// An ID of the interface record in lowercase.
struct id {
    char text[ID_MAX + 1U];
};

static struct id lowercase(const char *id) {
    struct id lower = {""};
    for (size_t length = 0U; id[length] != '\0' && length < ID_MAX; length++) {
        const char letter = id[length];
        lower.text[length] = (char)(letter >= 'A' && letter <= 'Z' ? letter - 'A' + 'a' : letter);
    }
    return lower;
}

void dock_report_call(const char *id) {
    const struct id lower = lowercase(id);
    AcquireSRWLockExclusive(&lock);
    write_words("call", lower.text);
    ReleaseSRWLockExclusive(&lock);
}

void dock_report_id(enum dock_fact fact, const char *id) {
    const struct id lower = lowercase(id);
    dock_report_word(fact, lower.text);
}

const char *dock_report_name(enum dock_fact fact) { return fact_names[fact]; }

int64_t dock_report_clock(void) {
    LARGE_INTEGER ticks = {.QuadPart = 0};
    LARGE_INTEGER frequency = {.QuadPart = 1};
    (void)QueryPerformanceCounter(&ticks);
    (void)QueryPerformanceFrequency(&frequency);
    return (ticks.QuadPart / frequency.QuadPart * 1000) +
           (ticks.QuadPart % frequency.QuadPart * 1000 / frequency.QuadPart);
}

void dock_report_time(enum dock_fact fact, int64_t began) {
    dock_report_number(fact, (uint64_t)(dock_report_clock() - began));
}

void dock_report_word(enum dock_fact fact, const char *word) {
    AcquireSRWLockExclusive(&lock);
    write_fact(fact, word);
    ReleaseSRWLockExclusive(&lock);
}

void dock_report_number(enum dock_fact fact, uint64_t number) {
    struct line value = {.length = 0U};
    add_number(&value, number);
    value.text[value.length] = '\0';
    dock_report_word(fact, value.text);
}

void dock_report_sha256(const uint8_t digest[DOCK_SHA256_SIZE]) {
    static const char digits[] = "0123456789abcdef";
    char text[(2U * DOCK_SHA256_SIZE) + 1U];
    for (size_t index = 0; index < DOCK_SHA256_SIZE; index++) {
        text[2U * index] = digits[digest[index] >> 4U];
        text[(2U * index) + 1U] = digits[digest[index] & 15U];
    }
    text[sizeof text - 1U] = '\0';
    dock_report_word(DOCK_FACT_LIBRARY_SHA256, text);
}

void dock_report_object(enum dock_fact fact, const struct dock_object_check *check) {
    struct line value = {.length = 0U};
    switch (check->verdict) {
    case DOCK_OBJECT_PASSED:
        add(&value, "passed");
        break;
    case DOCK_OBJECT_UNREADABLE:
        add(&value, "object");
        break;
    case DOCK_OBJECT_TABLE:
        add(&value, "table");
        break;
    case DOCK_OBJECT_ENTRY:
        add(&value, "entry-");
        add_number(&value, check->entry);
        break;
    }
    value.text[value.length] = '\0';
    dock_report_word(fact, value.text);
}

static bool is_plain(wchar_t unit) {
    if ((unit >= L'a' && unit <= L'z') || (unit >= L'A' && unit <= L'Z') ||
        (unit >= L'0' && unit <= L'9')) {
        return true;
    }
    switch (unit) {
    case L'.':
    case L'_':
    case L'+':
    case L'-':
        return true;
    default:
        return false;
    }
}

// A module's name as a line holds it.
struct name {
    char text[DOCK_REPORT_MODULE_NAME_MAX + 1U];
};

static struct name plain_name(const wchar_t *name) {
    struct name plain = {""};
    size_t length = 0U;
    while (length < DOCK_REPORT_MODULE_NAME_MAX && is_plain(name[length])) {
        plain.text[length] = (char)name[length];
        length++;
    }
    if (length == 0U || name[length] != L'\0') {
        return (struct name){"unknown"};
    }
    return plain;
}

void dock_report_module(const wchar_t *name) {
    const struct name plain = plain_name(name);
    AcquireSRWLockExclusive(&lock);
    write_words("module", plain.text);
    ReleaseSRWLockExclusive(&lock);
}

void dock_report_loader_error(uint32_t error) {
    struct line line = begin_line();
    add(&line, "loader-error ");
    add_number(&line, error);
    AcquireSRWLockExclusive(&lock);
    write_line(&line);
    ReleaseSRWLockExclusive(&lock);
}

// Takes the lock unless another thread holds it for too long.
static bool take_lock_in_time(void) {
    const ULONGLONG began = GetTickCount64();
    while (TryAcquireSRWLockExclusive(&lock) == FALSE) {
        if (GetTickCount64() - began >= DOCK_REPORT_END_WAIT) {
            return false;
        }
        Sleep(LOCK_INTERVAL);
    }
    return true;
}

// Whether the report has this fault already.
static bool has_fault(const struct line *line) {
    for (unsigned index = 0U; index < fault_count; index++) {
        if (faults[index].length == line->length &&
            memcmp(faults[index].text, line->text, line->length) == 0) {
            return true;
        }
    }
    return false;
}

bool dock_report_fault(uint32_t code, const char *access, const wchar_t *module, uint32_t offset) {
    const struct name plain = plain_name(module);
    struct line line = begin_line();
    add(&line, "fault ");
    add_number(&line, code);
    add(&line, " ");
    add(&line, access);
    add(&line, " ");
    add(&line, plain.text);
    add(&line, " ");
    add_number(&line, offset);
    // The fault can lie in a write of this thread's own line, and then the lock never comes free.
    if (!take_lock_in_time()) {
        return true;
    }
    if (fault_count < DOCK_REPORT_FAULTS_MAX && !has_fault(&line)) {
        faults[fault_count] = line;
        fault_count++;
        write_line(&line);
    }
    const bool more = fault_count < DOCK_REPORT_FAULTS_MAX;
    ReleaseSRWLockExclusive(&lock);
    return more;
}

void dock_report_end(enum dock_exit code) {
    if (!take_lock_in_time()) {
        return;
    }
    // A run whose first watch does not start ends before it reported anything.
    write_version();
    for (size_t index = 0; index < forms[version].count; index++) {
        write_fact(forms[version].facts[index], "unknown");
    }
    struct line line = begin_line();
    add(&line, "exit ");
    add_number(&line, (uint64_t)code);
    write_line(&line);
    // The lock is never given back.
}
