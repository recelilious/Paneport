// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "check_group.h"

#include <stdarg.h>
#include <stdio.h>

#define UTF8_BUFFERS 4U
#define UTF8_SIZE 128

struct pp_group pp_group_begin(struct pp_test_run *run, const char *area, const char *name) {
    const struct pp_group group = {.run = run, .area = area, .name = name, .failed = 0U};
    return group;
}

bool pp_expect(struct pp_group *group, bool passed, const char *format, ...) {
    if (passed) {
        return true;
    }
    group->failed++;
    if (group->failed <= PP_GROUP_LINES) {
        char line[PP_TEST_LINE_MAX];
        va_list arguments;
        va_start(arguments, format);
        (void)vsnprintf(line, sizeof(line), format, arguments);
        va_end(arguments);
        (void)pp_test_check(group->run, false, line);
    }
    return false;
}

void pp_group_end(const struct pp_group *group) {
    if (group->failed > PP_GROUP_LINES) {
        pp_test_line(group->run, "%s: %u more failures of %s are not shown", group->area,
                     group->failed - PP_GROUP_LINES, group->name);
    }
    pp_test_line(group->run, "%s: %s %s", group->area, group->name,
                 pp_test_verdict(group->failed == 0U));
}

const char *pp_utf8(const WCHAR *text) {
    static char buffers[UTF8_BUFFERS][UTF8_SIZE];
    static unsigned next;
    char *buffer = buffers[next];
    next = (next + 1U) % UTF8_BUFFERS;
    if (WideCharToMultiByte(CP_UTF8, 0U, text, -1, buffer, UTF8_SIZE, NULL, NULL) == 0) {
        buffer[0] = '\0';
    }
    return buffer;
}

bool pp_runs_under_wine(void) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}
