// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "report.h"

#include <stdbool.h>
#include <stddef.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// How often dock_report_end looks whether the lock is free, in milliseconds.
#define LOCK_INTERVAL 10U

// The most decimal digits of a 64-bit number.
#define DIGITS_MAX 20U

// The first line, which names the form that the others have.
#define VERSION_LINE "version 1"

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
};

struct line {
    char text[DOCK_REPORT_LINE_MAX];
    size_t length;
};

// The main thread reports, and the watch writes the end when a limit is over.
static SRWLOCK lock = SRWLOCK_INIT;
static bool reported[DOCK_FACTS];
static bool has_version;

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
    if (second != NULL) {
        add(&line, " ");
        add(&line, second);
    }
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
        write_words(VERSION_LINE, NULL);
    }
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

void dock_report_refused_entry(unsigned entry) {
    struct line value = {.length = 0U};
    add(&value, "entry-");
    add_number(&value, entry);
    value.text[value.length] = '\0';
    dock_report_word(DOCK_FACT_GUARD, value.text);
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

void dock_report_module(const wchar_t *name) {
    char text[DOCK_REPORT_MODULE_NAME_MAX + 1U];
    size_t length = 0U;
    while (length < DOCK_REPORT_MODULE_NAME_MAX && is_plain(name[length])) {
        text[length] = (char)name[length];
        length++;
    }
    text[length] = '\0';
    AcquireSRWLockExclusive(&lock);
    write_words("module", length > 0U && name[length] == L'\0' ? text : "unknown");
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

void dock_report_end(enum dock_exit code) {
    if (!take_lock_in_time()) {
        return;
    }
    // A run whose first watch does not start ends before it reported anything.
    write_version();
    for (size_t fact = 0; fact < DOCK_FACTS; fact++) {
        write_fact((enum dock_fact)fact, "unknown");
    }
    struct line line = begin_line();
    add(&line, "exit ");
    add_number(&line, (uint64_t)code);
    write_line(&line);
    // The lock is never given back.
}
