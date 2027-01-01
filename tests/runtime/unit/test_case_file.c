// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S4.2.5: the reader of the harness's case files.

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "case_file.h"
#include "pp_check.h"

static bool parse(const char *text, pp_case_t *result, char *error, size_t error_size) {
    return pp_case_parse(text, strlen(text), result, error, error_size);
}

// Checks that a text fails to parse with a message that holds part.
static void refused(const char *text, const char *part) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(!parse(text, &result, error, sizeof error));
    if (strstr(error, part) == NULL) {
        (void)fprintf(stderr, "the message \"%s\" does not hold \"%s\"\n", error, part);
        PP_CHECK(false);
    }
    PP_CHECK(result.program == NULL && result.expected == NULL && result.argument_count == 0U);
}

static void valid_case(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\n  \"program\": \"console.exe\",\n  \"arguments\": [\"3\", \"a b\"],\n"
                   "  \"timeout_seconds\": 120,\n  \"exit_code\": 3,\n"
                   "  \"expected\": \"console.txt\"\n}\n",
                   &result, error, sizeof error));
    PP_CHECK_TEXT(result.program, "console.exe");
    PP_CHECK_EQUAL(result.argument_count, 2);
    PP_CHECK_TEXT(result.arguments[0], "3");
    PP_CHECK_TEXT(result.arguments[1], "a b");
    PP_CHECK_EQUAL(result.timeout_seconds, 120);
    PP_CHECK_EQUAL(result.exit_code, 3);
    PP_CHECK_TEXT(result.expected, "console.txt");
    PP_CHECK_EQUAL(result.variable_count, 0);
    PP_CHECK_EQUAL(result.runs, 1);
    PP_CHECK_EQUAL(result.kind, PP_CASE_PROGRAM);
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(result.program == NULL);

    // The members of pool mode: the pool's size and the pool check, each of which makes the case
    // one of pool mode only.
    PP_CHECK(parse("{\"program\": \"pool.exe\", \"pool_mib\": 256, \"pool_check\": \"evict\", "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"pool_evict.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.pool_mib, 256);
    PP_CHECK_EQUAL(result.pool_check, PP_POOL_CHECK_EVICT);
    PP_CHECK(pp_case_needs_pool(&result));
    pp_case_free(&result);
    // The other two checks. That of the image part needs no pool_mib, and goes with children.
    PP_CHECK(parse("{\"program\": \"pool.exe\", \"pool_check\": \"refusal\", "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.pool_check, PP_POOL_CHECK_REFUSAL);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"pool.exe\", \"pool_check\": \"images\", \"modes\": [\"pool\"], "
                   "\"children\": {\"ended\": 10}, \"timeout_seconds\": 60, \"exit_code\": 0, "
                   "\"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.pool_check, PP_POOL_CHECK_IMAGES);
    PP_CHECK(pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"session\": \"start_stop\", \"pool_mib\": 896, \"timeout_seconds\": 60}",
                   &result, error, sizeof error));
    PP_CHECK(pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(!parse("{\"program\": \"pool.exe\", \"pool_mib\": 128, \"timeout_seconds\": 60, "
                    "\"exit_code\": 0, \"expected\": \"pool_evict.txt\"}",
                    &result, error, sizeof error));
    PP_CHECK(
        !parse("{\"program\": \"pool.exe\", \"pool_check\": \"other\", \"timeout_seconds\": 60, "
               "\"exit_code\": 0, \"expected\": \"pool_evict.txt\"}",
               &result, error, sizeof error));
    PP_CHECK(
        !parse("{\"session\": \"start_stop\", \"pool_check\": \"evict\", \"timeout_seconds\": 60}",
               &result, error, sizeof error));
}

// A session case names its kind and runs no program, so it has no program, arguments, exit code
// or expected output; it may set variables and repeat.
static void session_cases(void) {
    static const struct {
        const char *name;
        pp_case_kind_t kind;
    } k_kinds[] = {
        {"start_stop", PP_CASE_START_STOP},
        {"second_start", PP_CASE_SECOND_START},
        {"jit_not_ready", PP_CASE_JIT_NOT_READY},
        {"dispatcher_check", PP_CASE_DISPATCHER_CHECK},
    };
    for (size_t index = 0; index < sizeof k_kinds / sizeof k_kinds[0]; index++) {
        char text[256];
        (void)snprintf(text, sizeof text, "{\"session\": \"%s\", \"timeout_seconds\": 60}",
                       k_kinds[index].name);
        pp_case_t result;
        char error[256] = "";
        PP_CHECK(parse(text, &result, error, sizeof error));
        PP_CHECK_EQUAL(result.kind, k_kinds[index].kind);
        PP_CHECK_TEXT(pp_case_kind_name(result.kind), k_kinds[index].name);
        PP_CHECK(result.program == NULL && result.expected == NULL);
        PP_CHECK_EQUAL(result.runs, 1);
        PP_CHECK_EQUAL(result.timeout_seconds, 60);
        pp_case_free(&result);
    }
    PP_CHECK_TEXT(pp_case_kind_name(PP_CASE_PROGRAM), "program");
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"session\": \"start_stop\", \"runs\": 20, \"environment\": "
                   "{\"WINEDEBUG\": \"-all\"}, \"timeout_seconds\": 120}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.kind, PP_CASE_START_STOP);
    PP_CHECK_EQUAL(result.runs, 20);
    PP_CHECK_EQUAL(result.variable_count, 1);
    PP_CHECK_TEXT(result.variables[0], "WINEDEBUG=-all");
    pp_case_free(&result);
    PP_CHECK_EQUAL(result.kind, PP_CASE_PROGRAM);
}

static void session_cases_refused(void) {
    refused("{\"session\": \"restart\", \"timeout_seconds\": 5}", "\"session\" must be");
    refused("{\"session\": \"program\", \"timeout_seconds\": 5}", "\"session\" must be");
    refused("{\"session\": 1, \"timeout_seconds\": 5}", "string");
    refused("{\"session\": \"start_stop\", \"session\": \"start_stop\", \"timeout_seconds\": 5}",
            "twice");
    refused("{\"session\": \"start_stop\"}", "needs timeout_seconds");
    refused("{\"session\": \"start_stop\", \"program\": \"a.exe\", \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"session\": \"start_stop\", \"arguments\": [], \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"session\": \"start_stop\", \"exit_code\": 0, \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"session\": \"start_stop\", \"expected\": \"a.txt\", \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}", "needs");
}

static void environment_and_runs(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"seh.exe\", \"environment\": {\"FEX_MULTIBLOCK\": \"0\", "
                   "\"A_1\": \"x y\", \"EMPTY\": \"\"}, \"runs\": 5, \"timeout_seconds\": 9, "
                   "\"exit_code\": 0, \"expected\": \"seh.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.variable_count, 3);
    PP_CHECK_TEXT(result.variables[0], "FEX_MULTIBLOCK=0");
    PP_CHECK_TEXT(result.variables[1], "A_1=x y");
    PP_CHECK_TEXT(result.variables[2], "EMPTY=");
    PP_CHECK_EQUAL(result.runs, 5);
    pp_case_free(&result);
    PP_CHECK(result.variable_count == 0U && result.variables[0] == NULL);
    PP_CHECK(parse("{\"program\": \"seh.exe\", \"environment\": {}, \"runs\": 100, "
                   "\"timeout_seconds\": 9, \"exit_code\": 0, \"expected\": \"seh.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.variable_count, 0);
    PP_CHECK_EQUAL(result.runs, 100);
    pp_case_free(&result);
}

// Wraps one environment member and one runs member in an otherwise valid case.
static void refused_with(const char *environment, const char *runs, const char *part) {
    char text[512];
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"environment\": %s, \"runs\": %s, "
                   "\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   environment, runs);
    refused(text, part);
}

static void environment_and_runs_refused(void) {
    refused_with("{\"fex\": \"0\"}", "1", "capital letters");
    refused_with("{\"1A\": \"0\"}", "1", "capital letters");
    refused_with("{\"A-B\": \"0\"}", "1", "capital letters");
    refused_with("{\"\": \"0\"}", "1", "capital letters");
    refused_with("{\"WINEPREFIX\": \"/tmp\"}", "1", "WINEPREFIX");
    refused_with("{\"DXMT_LOG_PATH\": \"C:\\\\logs\"}", "1", "DXMT_LOG_PATH");
    refused_with("{\"PANEPORT_CHECK_LOCKS\": \"0\"}", "1", "PANEPORT_CHECK_LOCKS");
    refused_with("{\"A\": \"0\", \"A\": \"1\"}", "1", "twice");
    refused_with("{\"A\": 0}", "1", "string");
    refused_with("[\"A=0\"]", "1", "object");
    refused_with("{\"A\" \"0\"}", "1", "expected :");
    refused_with("{\"A\": \"0\" \"B\": \"1\"}", "1", "expected , or }");
    refused_with("{}", "0", "from 1 to 100");
    refused_with("{}", "101", "from 1 to 100");
    refused_with("{}", "\"2\"", "integer");
}

static void environment_of_the_runs(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"seh.exe\", \"environment\": {\"FEX_MULTIBLOCK\": \"0\"}, "
                   "\"timeout_seconds\": 9, \"exit_code\": 0, \"expected\": \"seh.txt\"}",
                   &result, error, sizeof error));
    char path[] = "PATH=/bin";
    // A name that starts the case's own, or that the case's starts, is another variable.
    char shorter[] = "FEX=1";
    char inherited[] = "FEX_MULTIBLOCK=1";
    char longer[] = "FEX_MULTIBLOCKS=1";
    char prefix[] = "WINEPREFIX=/old";
    char *const base[] = {path, shorter, inherited, longer, prefix, NULL};
    char *owned = NULL;
    char **environment = pp_case_environment(&result, base, "/new", &owned);
    PP_CHECK(environment != NULL);
    if (environment != NULL) {
        PP_CHECK_TEXT(environment[0], "PATH=/bin");
        PP_CHECK_TEXT(environment[1], "FEX=1");
        PP_CHECK_TEXT(environment[2], "FEX_MULTIBLOCKS=1");
        PP_CHECK_TEXT(environment[3], "FEX_MULTIBLOCK=0");
        PP_CHECK_TEXT(environment[4], "WINEPREFIX=/new");
        PP_CHECK(environment[5] == NULL);
        PP_CHECK(environment[4] == owned);
    }
    free((void *)environment);
    free(owned);
    pp_case_free(&result);
}

// The child of single mode inherits neither WINEPREFIX nor the case's variables, which reach the
// session through its configuration instead.
static void inherited_environment(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"seh.exe\", \"environment\": {\"FEX_MULTIBLOCK\": \"0\"}, "
                   "\"timeout_seconds\": 9, \"exit_code\": 0, \"expected\": \"seh.txt\"}",
                   &result, error, sizeof error));
    char path[] = "PATH=/bin";
    char shorter[] = "FEX=1";
    char inherited[] = "FEX_MULTIBLOCK=1";
    char longer[] = "FEX_MULTIBLOCKS=1";
    char prefix[] = "WINEPREFIX=/old";
    char debug[] = "WINEDEBUG=err+all";
    // A capture file of the caller's would make every case use the capture back end.
    char capture[] = "PANEPORT_AUDIO_CAPTURE=/old";
    char *const base[] = {path, shorter, inherited, longer, prefix, debug, capture, NULL};
    char *const nothing[] = {NULL};
    char **environment = pp_case_inherited_environment(&result, base, nothing);
    PP_CHECK(environment != NULL);
    if (environment != NULL) {
        PP_CHECK_TEXT(environment[0], "PATH=/bin");
        PP_CHECK_TEXT(environment[1], "FEX=1");
        PP_CHECK_TEXT(environment[2], "FEX_MULTIBLOCKS=1");
        PP_CHECK_TEXT(environment[3], "WINEDEBUG=err+all");
        PP_CHECK(environment[4] == NULL);
    }
    free((void *)environment);
    // Each entry that the harness adds takes the place of an inherited one of its name, and stays
    // when there is none.
    char replacing[] = "FEX=2";
    char another[] = "PANEPORT_CHECK_LOCKS=1";
    char debugging[] = "WINEDEBUG=-all";
    char *const added[] = {replacing, another, debugging, NULL};
    environment = pp_case_inherited_environment(&result, base, added);
    PP_CHECK(environment != NULL);
    if (environment != NULL) {
        PP_CHECK_TEXT(environment[0], "PATH=/bin");
        PP_CHECK_TEXT(environment[1], "FEX_MULTIBLOCKS=1");
        PP_CHECK_TEXT(environment[2], "FEX=2");
        PP_CHECK_TEXT(environment[3], "PANEPORT_CHECK_LOCKS=1");
        PP_CHECK_TEXT(environment[4], "WINEDEBUG=-all");
        PP_CHECK(environment[5] == NULL);
    }
    free((void *)environment);
    pp_case_free(&result);
}

static void arguments_are_optional(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"expected\": \"seh.txt\", \"exit_code\": 0, \"timeout_seconds\": 1, "
                   "\"program\": \"seh.exe\", \"arguments\": []}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.argument_count, 0);
    pp_case_free(&result);
    PP_CHECK(parse("{\"expected\": \"seh.txt\", \"exit_code\": 0, \"timeout_seconds\": 3600, "
                   "\"program\": \"seh.exe\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.timeout_seconds, 3600);
    pp_case_free(&result);
}

static void missing_or_repeated_member(void) {
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0}", "needs");
    refused("{}", "needs");
    refused("{\"program\": \"a.exe\", \"program\": \"b.exe\", \"timeout_seconds\": 5, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "twice");
}

static void unknown_member(void) {
    refused("{\"programm\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "unknown member");
}

static void wrong_type_or_range(void) {
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": \"0\", "
            "\"expected\": \"a.txt\"}",
            "integer");
    refused("{\"program\": 7, \"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
            "string");
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 0, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "from 1 to 3600");
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 256, "
            "\"expected\": \"a.txt\"}",
            "from 0 to 255");
    refused("{\"program\": \"a.exe\", \"arguments\": [1], \"timeout_seconds\": 5, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "string");
}

static void file_names_only(void) {
    refused("{\"program\": \"../a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "file name");
    refused("{\"program\": \"a\", \"timeout_seconds\": 5, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "file name");
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0, "
            "\"expected\": \"sub/a.txt\"}",
            "file name");
}

// S5.1.6: the display of a case, and the size that the harness resizes it to.
static void displays(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"window.exe\", \"display\": {\"width\": 874, \"height\": 402, "
                   "\"scale\": 3, \"refresh_rate\": 120}, \"resize\": {\"width\": 402, "
                   "\"height\": 874, \"scale\": 2, \"refresh_rate\": 60}, "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.has_display);
    PP_CHECK(result.has_resize);
    PP_CHECK_EQUAL(result.display.width, 874);
    PP_CHECK_EQUAL(result.display.height, 402);
    PP_CHECK_EQUAL(result.display.scale, 3);
    PP_CHECK_EQUAL(result.display.refresh_rate, 120);
    PP_CHECK_EQUAL(result.resize.width, 402);
    PP_CHECK_EQUAL(result.resize.scale, 2);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"window.exe\", \"display\": {\"width\": 874, \"height\": 402, "
                   "\"scale\": 3, \"refresh_rate\": 120}, \"timeout_seconds\": 60, "
                   "\"exit_code\": 7, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.has_display);
    PP_CHECK(!result.has_resize);
    pp_case_free(&result);
    refused("{\"program\": \"window.exe\", \"resize\": {\"width\": 874, \"height\": 402, "
            "\"scale\": 3, \"refresh_rate\": 120}, \"timeout_seconds\": 60, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "needs \"display\"");
    refused("{\"program\": \"window.exe\", \"display\": {\"width\": 874, \"height\": 402, "
            "\"scale\": 3}",
            "needs width");
    refused("{\"program\": \"window.exe\", \"display\": {\"width\": 874, \"width\": 874}", "twice");
    refused("{\"program\": \"window.exe\", \"display\": {\"depth\": 3}", "a display has");
    refused("{\"program\": \"window.exe\", \"display\": {\"scale\": 9}", "range");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"display\": {\"width\": 8, "
            "\"height\": 8, \"scale\": 1, \"refresh_rate\": 60}}",
            "runs no program");
}

// The members of the triangle cases: the image that the harness reads after the program ended,
// and the shader cache folder that the runs share.
static void images_and_shader_cache(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"d3d11_triangle.exe\", \"arguments\": [\"--frames\", \"1000\"], "
                   "\"runs\": 2, \"display\": {\"width\": 874, \"height\": 402, \"scale\": 3, "
                   "\"refresh_rate\": 120}, \"image\": {\"center\": [230, 120, 20], "
                   "\"corners\": [20, 40, 90]}, \"shader_cache\": true, \"timeout_seconds\": 300, "
                   "\"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.has_display);
    PP_CHECK(!result.has_resize);
    PP_CHECK(result.has_image);
    PP_CHECK_EQUAL(result.image.center[0], 230);
    PP_CHECK_EQUAL(result.image.center[1], 120);
    PP_CHECK_EQUAL(result.image.center[2], 20);
    PP_CHECK_EQUAL(result.image.corners[0], 20);
    PP_CHECK_EQUAL(result.image.corners[1], 40);
    PP_CHECK_EQUAL(result.image.corners[2], 90);
    PP_CHECK(result.shader_cache);
    pp_case_free(&result);
    // Both are optional, and the cache may be named and off.
    PP_CHECK(parse("{\"program\": \"a.exe\", \"display\": {\"width\": 8, \"height\": 8, "
                   "\"scale\": 1, \"refresh_rate\": 60}, \"shader_cache\": false, "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(!result.has_image);
    PP_CHECK(!result.shader_cache);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"timeout_seconds\": 60, \"exit_code\": 0, "
                   "\"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(!result.has_image);
    PP_CHECK(!result.shader_cache);
    pp_case_free(&result);
}

#define PP_TAIL_DISPLAY                                                                            \
    "\"display\": {\"width\": 8, \"height\": 8, \"scale\": 1, \"refresh_rate\": 60}, "             \
    "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}"

#define PP_IMAGE_MEMBER "\"image\": {\"center\": [1, 2, 3], \"corners\": [1, 2, 3]}, "

// S8.4.1: the size in pixels of the image that reaches the layer, for a case that upscales.
static void drawable_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"drawable\": {\"width\": 2622, \"height\": "
                   "1206}, " PP_IMAGE_MEMBER PP_TAIL_DISPLAY,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.drawable_width, 2622U);
    PP_CHECK_EQUAL(result.drawable_height, 1206U);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_IMAGE_MEMBER PP_TAIL_DISPLAY, &result, error,
                   sizeof error));
    PP_CHECK_EQUAL(result.drawable_width, 0U);
    PP_CHECK_EQUAL(result.drawable_height, 0U);
    pp_case_free(&result);
    refused(
        "{\"program\": \"a.exe\", \"drawable\": {\"width\": 8, \"height\": 8}, " PP_TAIL_DISPLAY,
        "needs \"image\"");
    refused(
        "{\"program\": \"a.exe\", \"drawable\": {\"width\": 8}, " PP_IMAGE_MEMBER PP_TAIL_DISPLAY,
        "needs width and height");
    refused("{\"program\": \"a.exe\", \"drawable\": {\"width\": 8, \"width\": 8}, " PP_IMAGE_MEMBER
                PP_TAIL_DISPLAY,
            "twice");
    refused("{\"program\": \"a.exe\", \"drawable\": {\"width\": 8, \"height\": 8, \"scale\": "
            "1}, " PP_IMAGE_MEMBER PP_TAIL_DISPLAY,
            "has width and height");
    refused("{\"program\": \"a.exe\", \"drawable\": {\"width\": 0, \"height\": 8}, " PP_IMAGE_MEMBER
                PP_TAIL_DISPLAY,
            "from 1 to 16384");
    refused("{\"program\": \"a.exe\", \"drawable\": [8, 8], " PP_IMAGE_MEMBER PP_TAIL_DISPLAY,
            "is an object");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, "
            "\"drawable\": {\"width\": 8, \"height\": 8}}",
            "runs no program");
}

static void images_and_shader_cache_refused(void) {
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 3], \"corners\": [1, 2, 3]}, "
            "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
            "need \"display\"");
    refused("{\"program\": \"a.exe\", \"shader_cache\": true, \"timeout_seconds\": 60, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "need \"display\"");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 3], \"corners\": [1, 2, 3]}, "
            "\"resize\": {\"width\": 8, \"height\": 8, \"scale\": 1, "
            "\"refresh_rate\": 60}, " PP_TAIL_DISPLAY,
            "do not go together");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"shader_cache\": true}",
            "runs no program");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 3]}, " PP_TAIL_DISPLAY,
            "needs center and corners");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 3], \"center\": [1, 2, "
            "3]}, " PP_TAIL_DISPLAY,
            "twice");
    refused("{\"program\": \"a.exe\", \"image\": {\"middle\": [1, 2, 3]}, " PP_TAIL_DISPLAY,
            "center and corners");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2], \"corners\": [1, 2, "
            "3]}, " PP_TAIL_DISPLAY,
            "array of three");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 256], \"corners\": [1, 2, "
            "3]}, " PP_TAIL_DISPLAY,
            "0 to 255");
    refused("{\"program\": \"a.exe\", \"image\": {\"center\": [1, 2, 3, 4], \"corners\": [1, 2, "
            "3]}, " PP_TAIL_DISPLAY,
            "array of three");
    refused("{\"program\": \"a.exe\", \"image\": [1, 2, 3], " PP_TAIL_DISPLAY, "object");
    refused("{\"program\": \"a.exe\", \"shader_cache\": 1, " PP_TAIL_DISPLAY, "true or false");
    refused(
        "{\"program\": \"a.exe\", \"shader_cache\": true, \"shader_cache\": true, " PP_TAIL_DISPLAY,
        "twice");
}

// S6.5.7: the case compares the host's presents with the program's frames, which needs a display.
static void present_count(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"present_count\": true, " PP_TAIL_DISPLAY, &result,
                   error, sizeof error));
    PP_CHECK(result.present_count);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_TAIL_DISPLAY, &result, error, sizeof error));
    PP_CHECK(!result.present_count);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"present_count\": true, \"timeout_seconds\": 60, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "needs \"display\"");
    refused("{\"program\": \"a.exe\", \"present_count\": 1, " PP_TAIL_DISPLAY, "true or false");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"present_count\": true}",
            "runs no program");
}

// The environment member of a case that gives DXMT this configuration.
#define PP_DXMT_ENVIRONMENT(config) "\"environment\": {\"DXMT_CONFIG\": \"" config "\"}, "

// S6.6.3: the case names the cap whose effect on the presents' times the harness checks, which
// needs a display, like the count of presents, and which is the cap that its DXMT_CONFIG gives.
static void frame_rate_cap(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"frame_rate_cap\": 30, " PP_DXMT_ENVIRONMENT(
                       "d3d11.preferredMaxFrameRate=30") PP_TAIL_DISPLAY,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.frame_rate_cap, 30U);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"frame_rate_cap\": 240, " PP_DXMT_ENVIRONMENT(
                       "d3d11.preferredMaxFrameRate=240") PP_TAIL_DISPLAY,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.frame_rate_cap, 240U);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_TAIL_DISPLAY, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.frame_rate_cap, 0U);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"frame_rate_cap\": 30, \"timeout_seconds\": 60, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "needs \"display\"");
    refused("{\"program\": \"a.exe\", \"frame_rate_cap\": 0, " PP_TAIL_DISPLAY, "from 1 to 240");
    refused("{\"program\": \"a.exe\", \"frame_rate_cap\": 241, " PP_TAIL_DISPLAY, "from 1 to 240");
    refused("{\"program\": \"a.exe\", \"frame_rate_cap\": \"30\", " PP_TAIL_DISPLAY,
            "expected an integer");
    refused(
        "{\"program\": \"a.exe\", \"frame_rate_cap\": 30, \"frame_rate_cap\": 30, " PP_TAIL_DISPLAY,
        "twice");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"frame_rate_cap\": 30}",
            "runs no program");
}

// The text of a program case with a display, this DXMT_CONFIG and this "frame_rate_cap" member,
// which is empty for none.
static void cap_case_text(char *text, size_t size, const char *config, const char *cap_member) {
    (void)snprintf(
        text, size,
        "{\"program\": \"a.exe\", %s\"environment\": {\"DXMT_CONFIG\": \"%s\"}, " PP_TAIL_DISPLAY,
        cap_member, config);
}

#define PP_CAP_MEMBER_30 "\"frame_rate_cap\": 30, "

// Checks that the reader takes a case of a cap and a DXMT_CONFIG that agree, or of no cap in
// either.
static void agrees(const char *config, const char *cap_member) {
    char text[512];
    cap_case_text(text, sizeof text, config, cap_member);
    pp_case_t result;
    char error[256] = "";
    if (!parse(text, &result, error, sizeof error)) {
        (void)fprintf(stderr, "\"%s\" was refused: %s\n", config, error);
        PP_CHECK(false);
        return;
    }
    pp_case_free(&result);
}

// Checks that the reader refuses a case of a cap and a DXMT_CONFIG that disagree.
static void disagrees(const char *config, const char *cap_member, const char *part) {
    char text[512];
    cap_case_text(text, sizeof text, config, cap_member);
    refused(text, part);
}

// The cap that "frame_rate_cap" names is the one that the case's DXMT_CONFIG gives DXMT, read as
// DXMT reads it: entries apart by semicolons, white space around them, and the last entry of a
// name winning. A case may neither name a cap that its environment does not set, nor set one
// that it does not name, so that the report of the cap's interval is always for the cap that
// DXMT got.
static void frame_rate_cap_follows_dxmt_config(void) {
    agrees("d3d11.preferredMaxFrameRate=30", PP_CAP_MEMBER_30);
    agrees("other.option=1;d3d11.preferredMaxFrameRate=30;more=2", PP_CAP_MEMBER_30);
    agrees("d3d11.preferredMaxFrameRate=60;d3d11.preferredMaxFrameRate=30", PP_CAP_MEMBER_30);
    agrees(" d3d11.preferredMaxFrameRate = 30 ;", PP_CAP_MEMBER_30);
    // A tab or a carriage return ends the value, as DXMT's isWhitespace takes it.
    agrees("d3d11.preferredMaxFrameRate=30\\t", PP_CAP_MEMBER_30);
    agrees("d3d11.preferredMaxFrameRate=30\\r", PP_CAP_MEMBER_30);
    // A section line in a case with no cap in it is not the cap's business.
    agrees("[x];other=1", "");
    // A DXMT_CONFIG without the cap needs no member, and neither does a case without one.
    agrees("other.option=1", "");
    agrees("d3d11.preferredMaxFrameRateX=30", "");
    agrees("", "");

    static const char k_part[] = "must be the whole number";
    disagrees("d3d11.preferredMaxFrameRate=60", PP_CAP_MEMBER_30, k_part);
    disagrees("other.option=1", PP_CAP_MEMBER_30, k_part);
    disagrees("", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRate=30;d3d11.preferredMaxFrameRate=40", PP_CAP_MEMBER_30,
              k_part);
    disagrees("d3d11.preferredMaxFrameRate=30x", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRate=", PP_CAP_MEMBER_30, k_part);
    // A line feed or a form feed is no white space to DXMT, so the value is not the number.
    disagrees("d3d11.preferredMaxFrameRate=30\\n", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRate=30\\f", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRate=-30", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRate=1234567890", PP_CAP_MEMBER_30, k_part);
    disagrees("d3d11.preferredMaxFrameRateX=30", PP_CAP_MEMBER_30, k_part);
    refused("{\"program\": \"a.exe\", " PP_CAP_MEMBER_30 PP_TAIL_DISPLAY, k_part);

    // DXMT applies the options after a section line only to the named program.
    static const char k_section[] = "holds no \"[section]\" entry";
    disagrees("[program.exe];d3d11.preferredMaxFrameRate=30", PP_CAP_MEMBER_30, k_section);
    disagrees("d3d11.preferredMaxFrameRate=30;[x]", PP_CAP_MEMBER_30, k_section);
    disagrees(" [x]", PP_CAP_MEMBER_30, k_section);

    disagrees("d3d11.preferredMaxFrameRate=30", "", "needs \"frame_rate_cap\"");
    disagrees("d3d11.preferredMaxFrameRate=abc", "", "needs \"frame_rate_cap\"");

    // A session case has no "frame_rate_cap" and no program to report, so its environment is its
    // own.
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"environment\": "
                   "{\"DXMT_CONFIG\": \"d3d11.preferredMaxFrameRate=30\"}}",
                   &result, error, sizeof error));
    pp_case_free(&result);
}

// A display case whose program paints nothing: the harness waits for its end alone.
static void ends_itself(void) {
    pp_case_t result;
    char error[256] = "";
    static const char k_display[] = "\"display\": {\"width\": 874, \"height\": 402, \"scale\": 3, "
                                    "\"refresh_rate\": 120}";
    static const char k_tail[] = "\"timeout_seconds\": 60, \"exit_code\": 0, "
                                 "\"expected\": \"a.txt\"}";
    char text[512];
    PP_CHECK(snprintf(text, sizeof text, "{\"program\": \"a.exe\", %s, \"ends_itself\": true, %s",
                      k_display, k_tail) > 0);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.ends_itself);
    pp_case_free(&result);
    PP_CHECK(snprintf(text, sizeof text, "{\"program\": \"a.exe\", %s, %s", k_display, k_tail) > 0);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(!result.ends_itself);
    pp_case_free(&result);
    PP_CHECK(snprintf(text, sizeof text, "{\"program\": \"a.exe\", \"ends_itself\": true, %s",
                      k_tail) > 0);
    refused(text, "\"ends_itself\" needs \"display\"");
    PP_CHECK(snprintf(text, sizeof text,
                      "{\"program\": \"a.exe\", %s, \"ends_itself\": true, \"image\": "
                      "{\"center\": [1, 2, 3], \"corners\": [1, 2, 3]}, %s",
                      k_display, k_tail) > 0);
    refused(text, "none of \"resize\", \"image\"");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"ends_itself\": true}",
            "runs no program");
}

// The member of the session configuration case: the program starts as a game does.
static void program_folder(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"program_folder\": true, \"timeout_seconds\": 60, "
                   "\"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.program_folder);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"timeout_seconds\": 60, \"exit_code\": 0, "
                   "\"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(!result.program_folder);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"program_folder\": 1, \"timeout_seconds\": 60, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "true or false");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"program_folder\": true}",
            "runs no program");
}

// A case may name the folder that its program starts in, which is relative to a program folder.
static void working_folder(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"program_folder\": true, \"working_folder\": \".\", "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_TEXT(result.working_folder, ".");
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"program_folder\": true, \"timeout_seconds\": 60, "
                   "\"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.working_folder == NULL);
    pp_case_free(&result);
    static const char *const k_heads[] = {
        "{\"program\": \"a.exe\", \"working_folder\": \".\"",
        "{\"program\": \"a.exe\", \"program_folder\": false, \"working_folder\": \".\"",
        "{\"program\": \"a.exe\", \"program_folder\": true, \"working_folder\": \"\"",
    };
    for (size_t index = 0; index < sizeof k_heads / sizeof k_heads[0]; index++) {
        char text[256];
        PP_CHECK(snprintf(text, sizeof text,
                          "%s, \"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                          k_heads[index]) > 0);
        refused(text, "needs \"program_folder\": true and must not be empty");
    }
    refused("{\"program\": \"a.exe\", \"program_folder\": true, \"working_folder\": true}",
            "expected a string");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"working_folder\": \".\"}",
            "runs no program");
}

// S6.6.1: the case mounts a case-sensitive volume for the program, and needs no session for it.
static void case_sensitive_volume(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"case_sensitive_volume\": true, "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(result.case_sensitive_volume);
    PP_CHECK(!pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"case_sensitive_volume\": false, "
                   "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(!result.case_sensitive_volume);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"timeout_seconds\": 60, \"exit_code\": 0, "
                   "\"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK(!result.case_sensitive_volume);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"case_sensitive_volume\": 1, \"timeout_seconds\": 60, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "true or false");
    refused("{\"program\": \"a.exe\", \"case_sensitive_volume\": true, "
            "\"case_sensitive_volume\": true, \"timeout_seconds\": 60, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"}",
            "twice");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, "
            "\"case_sensitive_volume\": true}",
            "runs no program");
}

#define PP_TAIL_PROGRAM "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"a.txt\"}"

// S6.2: what a case checks of the program's sound.
static void audio_member(void) {
    static const struct {
        const char *text;
        pp_case_audio_t audio;
    } kinds[] = {
        {
            "{\"program\": \"a.exe\", \"audio\": \"pattern\", " PP_TAIL_PROGRAM,
            PP_CASE_AUDIO_PATTERN,
        },
        {"{\"program\": \"a.exe\", \"audio\": \"tone\", " PP_TAIL_PROGRAM, PP_CASE_AUDIO_TONE},
        {
            "{\"program\": \"a.exe\", \"audio\": \"interrupted\", " PP_TAIL_PROGRAM,
            PP_CASE_AUDIO_INTERRUPTED,
        },
        {"{\"program\": \"a.exe\", \"audio\": \"late\", " PP_TAIL_PROGRAM, PP_CASE_AUDIO_LATE},
        {"{\"program\": \"a.exe\", \"audio\": \"never\", " PP_TAIL_PROGRAM, PP_CASE_AUDIO_NEVER},
        {
            "{\"program\": \"a.exe\", \"audio\": \"left\", " PP_TAIL_PROGRAM,
            PP_CASE_AUDIO_LEFT,
        },
        {
            "{\"program\": \"a.exe\", \"children\": {\"ended\": 3}, \"audio\": "
            "\"children\", " PP_TAIL_PROGRAM,
            PP_CASE_AUDIO_CHILDREN,
        },
        {"{\"program\": \"a.exe\", " PP_TAIL_PROGRAM, PP_CASE_AUDIO_NONE},
        {
            "{\"program\": \"a.exe\", \"audio\": \"unchecked\", " PP_TAIL_PROGRAM,
            PP_CASE_AUDIO_UNCHECKED,
        },
    };
    pp_case_t result;
    char error[256] = "";
    for (size_t index = 0; index < sizeof kinds / sizeof kinds[0]; index++) {
        PP_CHECK(parse(kinds[index].text, &result, error, sizeof error));
        PP_CHECK(result.audio == kinds[index].audio);
        PP_CHECK(pp_case_needs_session(&result) == (kinds[index].audio != PP_CASE_AUDIO_NONE));
        pp_case_free(&result);
    }
    refused("{\"program\": \"a.exe\", \"audio\": \"loud\", " PP_TAIL_PROGRAM, "\"audio\" must be");
    refused("{\"program\": \"a.exe\", \"audio\": true, " PP_TAIL_PROGRAM, "expected a string");
    // The number of streams that must have stopped is the number of children.
    refused("{\"program\": \"a.exe\", \"audio\": \"children\", " PP_TAIL_PROGRAM,
            "\"audio\" as \"children\" needs \"children\"");
    refused("{\"program\": \"a.exe\", \"audio\": \"children\", \"children\": {\"ended\": 1, "
            "\"ended_max\": 2}, " PP_TAIL_PROGRAM,
            "\"audio\" as \"children\" needs \"children\" without ended_max");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"audio\": \"tone\"}",
            "runs no program");
}

// S6.1.3 and S6.1.4: the scripted input of a case and the text need a display, the script's gamepad
// states alone must not have one, and none goes with another check of the layer or of the sound.
static void input_member(void) {
    pp_case_t result;
    char error[256] = "";
    static const char display[] =
        "\"display\": {\"width\": 512, \"height\": 256, \"scale\": 2, \"refresh_rate\": 60}, ";
    char text[512];
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"sequence\", %s" PP_TAIL_PROGRAM, display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_SEQUENCE);
    PP_CHECK(result.has_display);
    PP_CHECK(pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"input\": \"pads\", " PP_TAIL_PROGRAM, &result, error,
                   sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_PADS);
    PP_CHECK(!result.has_display);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_TAIL_PROGRAM, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_NONE);
    pp_case_free(&result);

    refused("{\"program\": \"a.exe\", \"input\": \"sequence\", " PP_TAIL_PROGRAM,
            "needs \"display\"");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"pads\", %s" PP_TAIL_PROGRAM, display);
    refused(text, "does not go with \"display\"");
    refused("{\"program\": \"a.exe\", \"input\": \"pads\", \"audio\": \"tone\", " PP_TAIL_PROGRAM,
            "does not go with");
    // The gamepad states for Windows.Gaming.Input go by the same rules.
    PP_CHECK(parse("{\"program\": \"a.exe\", \"input\": \"gaming_input\", " PP_TAIL_PROGRAM,
                   &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_GAMING);
    PP_CHECK(!result.has_display);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"gaming_input\", %s" PP_TAIL_PROGRAM,
                   display);
    refused(text, "does not go with \"display\"");
    refused("{\"program\": \"a.exe\", \"input\": \"gaming_input\", \"audio\": "
            "\"tone\", " PP_TAIL_PROGRAM,
            "does not go with");
    // So do those for DirectInput.
    static const struct {
        const char *name;
        pp_case_input_t input;
    } direct[] = {
        {"direct_input", PP_CASE_INPUT_DIRECT},
        {"one_pad", PP_CASE_INPUT_ONE_PAD},
        {"joysticks", PP_CASE_INPUT_JOYSTICKS},
    };
    for (size_t index = 0U; index < sizeof direct / sizeof direct[0]; index++) {
        (void)snprintf(text, sizeof text,
                       "{\"program\": \"a.exe\", \"input\": \"%s\", " PP_TAIL_PROGRAM,
                       direct[index].name);
        PP_CHECK(parse(text, &result, error, sizeof error));
        PP_CHECK(result.input == direct[index].input);
        PP_CHECK(!result.has_display);
        PP_CHECK(pp_case_needs_session(&result));
        pp_case_free(&result);
        (void)snprintf(text, sizeof text,
                       "{\"program\": \"a.exe\", \"input\": \"%s\", %s" PP_TAIL_PROGRAM,
                       direct[index].name, display);
        refused(text, "does not go with \"display\"");
    }
    refused("{\"program\": \"a.exe\", \"input\": \"keys\", " PP_TAIL_PROGRAM, "\"input\" must be");
    refused("{\"program\": \"a.exe\", \"input\": true, " PP_TAIL_PROGRAM, "expected a string");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"sequence\", \"input\": \"sequence\", "
                   "%s" PP_TAIL_PROGRAM,
                   display);
    refused(text, "twice");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"sequence\", %s\"resize\": {\"width\": 5, "
                   "\"height\": 6, \"scale\": 1, \"refresh_rate\": 60}, " PP_TAIL_PROGRAM,
                   display);
    refused(text, "does not go with");
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"sequence\", %s\"audio\": \"tone\", " PP_TAIL_PROGRAM,
        display);
    refused(text, "does not go with");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"input\": \"sequence\"}",
            "runs no program");

    // The text needs the display and goes with no other check, as the whole script.
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"text\", %s" PP_TAIL_PROGRAM, display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_TEXT);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"input\": \"text\", " PP_TAIL_PROGRAM, "needs \"display\"");
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"text\", %s\"audio\": \"tone\", " PP_TAIL_PROGRAM,
        display);
    refused(text, "does not go with");

    // The smoke script goes with the display, an image, audio and a memory stub, and not with a
    // resize, or without a display or an image.
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"smoke\", %s"
        "\"image\": {\"center\": [40, 200, 90], \"corners\": [20, 40, 90]}, "
        "\"audio\": \"tone\", "
        "\"memory\": {\"available_mib\": 5000, \"footprint_mib\": 1144}, " PP_TAIL_PROGRAM,
        display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_SMOKE);
    PP_CHECK(result.has_display);
    PP_CHECK(result.has_image);
    PP_CHECK(result.audio == PP_CASE_AUDIO_TONE);
    PP_CHECK(result.has_memory);
    PP_CHECK(pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"smoke\", %s"
        "\"image\": {\"center\": [40, 200, 90], \"corners\": [20, 40, 90]}, " PP_TAIL_PROGRAM,
        display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_SMOKE);
    pp_case_free(&result);
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"smoke\", %s" PP_TAIL_PROGRAM, display);
    refused(text, "needs \"image\"");
    refused("{\"program\": \"a.exe\", \"input\": \"smoke\", " PP_TAIL_PROGRAM, "needs \"display\"");

    // The script of the drain case goes with the display alone.
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"drain\", %s" PP_TAIL_PROGRAM, display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_DRAIN);
    PP_CHECK(result.has_display);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"input\": \"drain\", " PP_TAIL_PROGRAM, "needs \"display\"");
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"drain\", %s\"audio\": \"tone\", " PP_TAIL_PROGRAM,
        display);
    refused(text, "does not go with");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"smoke\", %s\"resize\": {\"width\": 5, "
                   "\"height\": 6, \"scale\": 1, \"refresh_rate\": 60}, " PP_TAIL_PROGRAM,
                   display);
    refused(text, "does not go with \"resize\"");
    refused(
        "{\"program\": \"a.exe\", \"input\": \"keys\", " PP_TAIL_PROGRAM,
        "\"direct_input\", \"one_pad\", \"joysticks\", \"drain\", \"text\", \"window\", "
        "\"screen_sizes\", \"close\", \"gamecheck\", \"gamecheck_product\" or \"gamecheck_quit\"");
    // The scripts of the check program need the display. Those for the program as it ships wait
    // for its line about the sound, so they need the capture back end and check nothing of it.
    static const struct {
        const char *name;
        pp_case_input_t input;
        const char *audio;
    } check[] = {
        {"gamecheck", PP_CASE_INPUT_GAMECHECK, ""},
        {"gamecheck_product", PP_CASE_INPUT_GAMECHECK_PRODUCT, "\"audio\": \"unchecked\", "},
        {"gamecheck_quit", PP_CASE_INPUT_GAMECHECK_QUIT, "\"audio\": \"unchecked\", "},
    };
    for (size_t index = 0U; index < sizeof check / sizeof check[0]; index++) {
        (void)snprintf(text, sizeof text,
                       "{\"program\": \"a.exe\", \"input\": \"%s\", %s%s" PP_TAIL_PROGRAM,
                       check[index].name, check[index].audio, display);
        PP_CHECK(parse(text, &result, error, sizeof error));
        PP_CHECK(result.input == check[index].input);
        PP_CHECK(pp_case_needs_session(&result));
        pp_case_free(&result);
        (void)snprintf(text, sizeof text,
                       "{\"program\": \"a.exe\", \"input\": \"%s\", %s" PP_TAIL_PROGRAM,
                       check[index].name, check[index].audio);
        refused(text, "needs \"display\"");
        (void)snprintf(text, sizeof text,
                       "{\"program\": \"a.exe\", \"input\": \"%s\", \"audio\": \"tone\", "
                       "%s" PP_TAIL_PROGRAM,
                       check[index].name, display);
        refused(text, check[index].audio[0] == '\0' ? "does not go with"
                                                    : "needs \"audio\" as \"unchecked\"");
    }
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"window\", %s\"drawable\": "
                   "{\"width\": 1024, \"height\": 512}, " PP_TAIL_PROGRAM,
                   display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_WINDOW);
    PP_CHECK_EQUAL(result.drawable_width, 1024U);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"input\": \"window\", " PP_TAIL_PROGRAM,
            "needs \"display\"");

    // The touches of screen_sizes.exe go with the display too.
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"screen_sizes\", %s" PP_TAIL_PROGRAM,
                   display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_SCREEN_SIZES);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"input\": \"screen_sizes\", " PP_TAIL_PROGRAM,
            "needs \"display\"");

    // The close of closing.exe goes with the display alone.
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"close\", %s" PP_TAIL_PROGRAM, display);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(result.input == PP_CASE_INPUT_CLOSE);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"input\": \"close\", " PP_TAIL_PROGRAM, "needs \"display\"");
    (void)snprintf(
        text, sizeof text,
        "{\"program\": \"a.exe\", \"input\": \"close\", %s\"audio\": \"tone\", " PP_TAIL_PROGRAM,
        display);
    refused(text, "does not go with");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"close\", %s\"resize\": {\"width\": 5, "
                   "\"height\": 6, \"scale\": 1, \"refresh_rate\": 60}, " PP_TAIL_PROGRAM,
                   display);
    refused(text, "does not go with");
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"a.exe\", \"input\": \"close\", %s\"image\": {\"center\": "
                   "[1, 2, 3], \"corners\": [4, 5, 6]}, " PP_TAIL_PROGRAM,
                   display);
    refused(text, "does not go with");
}

// S6.3.2 and S6.3.3: the memory stub of a case, and what it does with the memory tier.
static void memory_members(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"memory.exe\", \"memory\": {\"available_mib\": 5000, "
                   "\"footprint_mib\": 1144}, " PP_TAIL_PROGRAM,
                   &result, error, sizeof error));
    PP_CHECK(result.has_memory);
    PP_CHECK_EQUAL(result.memory_available_mib, 5000);
    PP_CHECK_EQUAL(result.memory_footprint_mib, 1144);
    PP_CHECK_EQUAL(result.memory_tier, PP_CASE_TIER_OFF);
    PP_CHECK(pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"tier.exe\", \"memory_tier\": \"on\", " PP_TAIL_PROGRAM, &result,
                   error, sizeof error));
    PP_CHECK(!result.has_memory);
    PP_CHECK_EQUAL(result.memory_tier, PP_CASE_TIER_ON);
    PP_CHECK(pp_case_needs_pool(&result));
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"tier.exe\", \"memory_tier\": \"refuse\", \"memory\": "
                   "{\"footprint_mib\": 0, \"available_mib\": 1}, " PP_TAIL_PROGRAM,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.memory_tier, PP_CASE_TIER_REFUSE);
    PP_CHECK_EQUAL(result.memory_available_mib, 1);
    PP_CHECK_EQUAL(result.memory_footprint_mib, 0);
    PP_CHECK(pp_case_needs_pool(&result));
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_TAIL_PROGRAM, &result, error, sizeof error));
    PP_CHECK(!result.has_memory);
    PP_CHECK_EQUAL(result.memory_tier, PP_CASE_TIER_OFF);
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);
}

static void memory_members_refused(void) {
    refused("{\"program\": \"a.exe\", \"memory\": {\"available_mib\": 0, "
            "\"footprint_mib\": 1}, " PP_TAIL_PROGRAM,
            "from 1 to 65536");
    refused("{\"program\": \"a.exe\", \"memory\": {\"available_mib\": 1, "
            "\"footprint_mib\": 65537}, " PP_TAIL_PROGRAM,
            "from 0 to 65536");
    refused("{\"program\": \"a.exe\", \"memory\": {\"available_mib\": 1}, " PP_TAIL_PROGRAM,
            "needs available_mib and footprint_mib");
    refused("{\"program\": \"a.exe\", \"memory\": {\"available_mib\": 1, "
            "\"available_mib\": 1}, " PP_TAIL_PROGRAM,
            "twice");
    refused("{\"program\": \"a.exe\", \"memory\": {\"limit_mib\": 1}, " PP_TAIL_PROGRAM,
            "has available_mib and footprint_mib");
    refused("{\"program\": \"a.exe\", \"memory\": [1, 2], " PP_TAIL_PROGRAM, "is an object");
    refused("{\"program\": \"a.exe\", \"memory\": {\"available_mib\": 1, \"footprint_mib\": 1}, "
            "\"memory\": {\"available_mib\": 1, \"footprint_mib\": 1}, " PP_TAIL_PROGRAM,
            "twice");
    refused("{\"program\": \"a.exe\", \"memory_tier\": \"off\", " PP_TAIL_PROGRAM,
            "must be on or refuse");
    refused("{\"program\": \"a.exe\", \"memory_tier\": true, " PP_TAIL_PROGRAM, "string");
    refused("{\"program\": \"a.exe\", \"memory_tier\": \"on\", \"memory_tier\": "
            "\"on\", " PP_TAIL_PROGRAM,
            "twice");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"memory\": "
            "{\"available_mib\": 1, \"footprint_mib\": 1}}",
            "runs no program");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"memory_tier\": \"on\"}",
            "runs no program");
}

static void malformed(void) {
    refused("[]", "object");
    refused("{\"program\": \"a.exe\",}", "string");
    refused("{\"program\": \"a.exe", "does not end");
    refused("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0, "
            "\"expected\": \"a.txt\"} x",
            "follows");
    refused("{\"program\": \"\\u0041.exe\"}", "code point");
    refused("{\"program\": \"\xc3\xa4.exe\"}", "ASCII");
    refused("{\"program\" \"a.exe\"}", "expected :");
    refused("{\"timeout_seconds\": 0123}", "integer");
}

#define PP_TWO_IMAGE_REGIONS "\"pool_image_regions\": 2, "

#define PP_DEVICE_HEAD "{\"program\": \"console.exe\", \"program_folder\": true, "
#define PP_DEVICE_TAIL "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"console.txt\"}"

// "device_like": the app's way of starting a program, in two variants, which needs the pool, a
// program folder, no variables of its own and a second run that reuses the prefix of the first.
// Its child's environment loses the two variables that run-harness.sh exports and the app does not
// set, and no other case's does.
static void device_like(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_DEVICE_HEAD
                   "\"device_like\": \"captured\", \"pool_mib\": 512, \"runs\": 2, " PP_DEVICE_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.device_like, PP_CASE_DEVICE_CAPTURED);
    PP_CHECK(pp_case_needs_pool(&result) && pp_case_needs_session(&result));
    char path[] = "PATH=/bin";
    char debug[] = "WINEDEBUG=err+all,fixme-all";
    char overrides[] = "WINEDLLOVERRIDES=mscoree,mshtml=d";
    char similar[] = "WINEDEBUGGER=1";
    char *const base[] = {path, debug, overrides, similar, NULL};
    char *const added[] = {NULL};
    char **environment = pp_case_inherited_environment(&result, base, added);
    PP_CHECK(environment != NULL);
    if (environment != NULL) {
        PP_CHECK_TEXT(environment[0], "PATH=/bin");
        PP_CHECK_TEXT(environment[1], "WINEDEBUGGER=1");
        PP_CHECK(environment[2] == NULL);
    }
    free((void *)environment);
    pp_case_free(&result);
    PP_CHECK(parse(PP_DEVICE_HEAD
                   "\"device_like\": \"dev_null\", \"pool_mib\": 512, \"runs\": 3, " PP_DEVICE_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.device_like, PP_CASE_DEVICE_DEV_NULL);
    pp_case_free(&result);
    // Another case keeps both variables.
    PP_CHECK(parse(PP_DEVICE_HEAD PP_DEVICE_TAIL, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.device_like, PP_CASE_DEVICE_OFF);
    environment = pp_case_inherited_environment(&result, base, added);
    PP_CHECK(environment != NULL);
    if (environment != NULL) {
        PP_CHECK_TEXT(environment[1], "WINEDEBUG=err+all,fixme-all");
        PP_CHECK_TEXT(environment[2], "WINEDLLOVERRIDES=mscoree,mshtml=d");
    }
    free((void *)environment);
    pp_case_free(&result);
    refused(PP_DEVICE_HEAD
            "\"device_like\": \"other\", \"pool_mib\": 512, \"runs\": 2, " PP_DEVICE_TAIL,
            "\"captured\" or \"dev_null\"");
    refused(PP_DEVICE_HEAD "\"device_like\": 1, \"pool_mib\": 512, \"runs\": 2, " PP_DEVICE_TAIL,
            "string");
    refused(PP_DEVICE_HEAD "\"device_like\": \"captured\", \"runs\": 2, " PP_DEVICE_TAIL,
            "needs \"program_folder\": true and \"pool_mib\"");
    refused("{\"program\": \"console.exe\", \"device_like\": \"captured\", \"pool_mib\": 512, "
            "\"runs\": 2, " PP_DEVICE_TAIL,
            "needs \"program_folder\": true and \"pool_mib\"");
    refused(PP_DEVICE_HEAD "\"device_like\": \"captured\", \"pool_mib\": 512, \"runs\": 2, "
                           "\"environment\": {\"LANG\": \"C\"}, " PP_DEVICE_TAIL,
            "no \"environment\"");
    refused(PP_DEVICE_HEAD "\"device_like\": \"captured\", \"pool_mib\": 512, " PP_DEVICE_TAIL,
            "\"runs\" of 2 or more");
    refused(PP_DEVICE_HEAD
            "\"device_like\": \"captured\", \"pool_mib\": 512, \"runs\": 2, "
            "\"memory\": {\"available_mib\": 5000, \"footprint_mib\": 1144}, " PP_DEVICE_TAIL,
            "console program");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"device_like\": \"captured\"}",
            "runs no program");
    refused(PP_DEVICE_HEAD "\"device_like\": \"captured\", \"device_like\": \"dev_null\", "
                           "\"pool_mib\": 512, \"runs\": 2, " PP_DEVICE_TAIL,
            "appears twice");
}

// "keep_prefix" keeps the prefix between the runs of a program, so it needs a second run and a
// session, and "device_like" has it already.
static void keep_prefix_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"console.exe\", \"keep_prefix\": true, \"runs\": 2, "
                   "\"environment\": {\"FEX_DISKCACHE\": \"1\"}, " PP_DEVICE_TAIL,
                   &result, error, sizeof error));
    PP_CHECK(result.keep_prefix);
    PP_CHECK(pp_case_needs_session(&result) && !pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"console.exe\", \"keep_prefix\": false, " PP_DEVICE_TAIL,
                   &result, error, sizeof error));
    PP_CHECK(!result.keep_prefix && !pp_case_needs_session(&result));
    pp_case_free(&result);
    refused("{\"program\": \"console.exe\", \"keep_prefix\": true, " PP_DEVICE_TAIL,
            "\"runs\" of 2 or more");
    refused(PP_DEVICE_HEAD "\"device_like\": \"captured\", \"pool_mib\": 512, \"runs\": 2, "
                           "\"keep_prefix\": true, " PP_DEVICE_TAIL,
            "no \"device_like\"");
    refused("{\"program\": \"console.exe\", \"keep_prefix\": 1, \"runs\": 2, " PP_DEVICE_TAIL,
            "true or false");
    refused("{\"program\": \"console.exe\", \"keep_prefix\": true, \"runs\": 2, "
            "\"modes\": [\"multi\"], " PP_DEVICE_TAIL,
            "keep_prefix");
    refused("{\"session\": \"start_stop\", \"runs\": 2, \"timeout_seconds\": 5, "
            "\"keep_prefix\": true}",
            "runs no program");
}

// "architecture": the x86-64 build unless the case asks for "x86", in every mode.
static void architecture_member(void) {
    static const struct {
        const char *text;
        pp_case_architecture_t architecture;
    } k_cases[] = {
        {"{\"program\": \"a.exe\", " PP_TAIL_PROGRAM, PP_CASE_X86_64},
        {"{\"program\": \"a.exe\", \"architecture\": \"x86_64\", " PP_TAIL_PROGRAM, PP_CASE_X86_64},
        {"{\"program\": \"a.exe\", \"architecture\": \"x86\", " PP_TAIL_PROGRAM, PP_CASE_X86},
    };
    for (size_t index = 0; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        pp_case_t result;
        char error[256] = "";
        PP_CHECK(parse(k_cases[index].text, &result, error, sizeof error));
        PP_CHECK_EQUAL(result.architecture, k_cases[index].architecture);
        PP_CHECK_EQUAL(result.taken, PP_CASE_TAKEN_NONE);
        PP_CHECK(!pp_case_needs_pool(&result) && !pp_case_needs_session(&result));
        pp_case_free(&result);
    }
    refused("{\"program\": \"a.exe\", \"architecture\": \"i686\", " PP_TAIL_PROGRAM,
            "must be \"x86\" or \"x86_64\"");
    refused("{\"program\": \"a.exe\", \"architecture\": 32, " PP_TAIL_PROGRAM, "string");
    refused("{\"program\": \"a.exe\", \"architecture\": \"x86\", \"architecture\": "
            "\"x86\", " PP_TAIL_PROGRAM,
            "appears twice");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"architecture\": \"x86\"}",
            "runs no program");
}

// "taken_addresses": the exit code is the status of the refused start, the case needs a session,
// and it names no exit code and no expected output.
static void taken_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", "
                   "\"timeout_seconds\": 60}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.taken, PP_CASE_TAKEN_IMAGE_BASE);
    PP_CHECK_EQUAL(result.exit_code, 0xC0000018U);
    PP_CHECK(result.expected == NULL);
    PP_CHECK(pp_case_needs_session(&result) && !pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"taken_addresses\": \"windows\", "
                   "\"architecture\": \"x86\", \"timeout_seconds\": 60}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.taken, PP_CASE_TAKEN_WINDOWS);
    PP_CHECK_EQUAL(result.exit_code, 0xC0000017U);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"all\", \"timeout_seconds\": 60}",
            "must be \"image_base\" or \"windows\"");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", " PP_TAIL_PROGRAM,
            "cannot start");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"windows\", \"timeout_seconds\": 60}",
            "for a program of \"architecture\"");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", "
            "\"architecture\": \"x86\", \"timeout_seconds\": 60}",
            "for a program of \"architecture\"");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", "
            "\"modes\": [\"multi\"], \"timeout_seconds\": 60}",
            "taken_addresses");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", "
            "\"second_process\": {\"exit_code\": 0, \"expected\": \"b.txt\"}, "
            "\"timeout_seconds\": 60}",
            "\"taken_addresses\" is for a program that cannot start");
    refused("{\"program\": \"a.exe\", \"taken_addresses\": \"image_base\", "
            "\"children\": {\"ended\": 1}, \"timeout_seconds\": 60}",
            "\"taken_addresses\" is for a program that cannot start");
    refused("{\"taken_addresses\": \"image_base\", \"timeout_seconds\": 60}", "needs program");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, "
            "\"taken_addresses\": \"image_base\"}",
            "runs no program");
}

#define PP_TOKEN_TAIL                                                                              \
    "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": \"steam_token.txt\"}"

// "steam_token": off when it is left out; it needs a session, so multi mode has none of it.
static void steam_token_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(
        parse("{\"program\": \"steam_token.exe\", " PP_TOKEN_TAIL, &result, error, sizeof error));
    PP_CHECK(!result.steam_token && !pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"steam_token.exe\", \"steam_token\": true, " PP_TOKEN_TAIL,
                   &result, error, sizeof error));
    PP_CHECK(result.steam_token && pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    refused("{\"program\": \"steam_token.exe\", \"steam_token\": 1, " PP_TOKEN_TAIL,
            "true or false");
    refused("{\"program\": \"steam_token.exe\", \"steam_token\": true, \"steam_token\": "
            "true, " PP_TOKEN_TAIL,
            "appears twice");
    refused("{\"program\": \"steam_token.exe\", \"steam_token\": true, \"modes\": "
            "[\"multi\"], " PP_TOKEN_TAIL,
            "steam_token");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"steam_token\": true}",
            "runs no program");
}

// "pool_image_regions": 1 when it is left out, 1 or 2 when given, and no reason for a case to run
// in pool mode only. Two image regions need a pool of three regions at least, and a session case
// has no images.
static void image_regions_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", " PP_TAIL_PROGRAM, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.pool_image_regions, 1U);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"pool_image_regions\": 1, " PP_TAIL_PROGRAM, &result,
                   error, sizeof error));
    PP_CHECK_EQUAL(result.pool_image_regions, 1U);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"pool_image_regions\": 2, " PP_TAIL_PROGRAM, &result,
                   error, sizeof error));
    PP_CHECK_EQUAL(result.pool_image_regions, 2U);
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    // A pool of 257 MiB has three regions, the first of 1 MiB.
    PP_CHECK(parse(
        "{\"program\": \"a.exe\", \"pool_image_regions\": 2, \"pool_mib\": 257, " PP_TAIL_PROGRAM,
        &result, error, sizeof error));
    PP_CHECK_EQUAL(result.pool_image_regions, 2U);
    PP_CHECK(pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse(
        "{\"program\": \"a.exe\", \"pool_image_regions\": 1, \"pool_mib\": 256, " PP_TAIL_PROGRAM,
        &result, error, sizeof error));
    pp_case_free(&result);
    refused(
        "{\"program\": \"a.exe\", \"pool_image_regions\": 2, \"pool_mib\": 256, " PP_TAIL_PROGRAM,
        "three regions or more");
    refused("{\"program\": \"a.exe\", \"pool_image_regions\": 0, " PP_TAIL_PROGRAM,
            "\"pool_image_regions\" must be 1 or 2");
    refused("{\"program\": \"a.exe\", \"pool_image_regions\": 3, " PP_TAIL_PROGRAM,
            "\"pool_image_regions\" must be 1 or 2");
    refused("{\"program\": \"a.exe\", \"pool_image_regions\": \"2\", " PP_TAIL_PROGRAM, "integer");
    refused("{\"program\": \"a.exe\", " PP_TWO_IMAGE_REGIONS PP_TWO_IMAGE_REGIONS PP_TAIL_PROGRAM,
            "twice");
    refused("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"pool_image_regions\": 2}",
            "runs no program");
}

static void error_names_the_line(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(!parse("{\n\"program\": \"a.exe\",\n\"color\": 1\n}", &result, error, sizeof error));
    PP_CHECK(strncmp(error, "line 3:", 7U) == 0);
}

// "error_contains" lists the strings that the error output must hold: one to twelve, none empty,
// for a program case, and not with the device-like start whose error output is /dev/null.
static void error_contains_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse("{\"program\": \"a.exe\", \"error_contains\": [\"[lib] call raised: \", \"b\"], "
                   "\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.error_contains_count, 2);
    PP_CHECK_TEXT(result.error_contains[0], "[lib] call raised: ");
    PP_CHECK_TEXT(result.error_contains[1], "b");
    pp_case_free(&result);
    PP_CHECK_EQUAL(result.error_contains_count, 0);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"exit_code\": 0, "
                   "\"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.error_contains_count, 0);
    pp_case_free(&result);
    PP_CHECK(parse("{\"program\": \"a.exe\", \"error_contains\": [\"1\", \"2\", \"3\", \"4\", "
                   "\"5\", \"6\", \"7\", \"8\", \"9\", \"10\", \"11\", \"12\"], "
                   "\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.error_contains_count, 12);
    PP_CHECK_TEXT(result.error_contains[11], "12");
    pp_case_free(&result);

    refused("{\"program\": \"a.exe\", \"error_contains\": [\"1\", \"2\", \"3\", \"4\", \"5\", "
            "\"6\", \"7\", \"8\", \"9\", \"10\", \"11\", \"12\", \"13\"], "
            "\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
            "at most 12");
    refused("{\"program\": \"a.exe\", \"error_contains\": [], \"timeout_seconds\": 5, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "expected a string");
    refused("{\"program\": \"a.exe\", \"error_contains\": [\"\"], \"timeout_seconds\": 5, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "must not be empty");
    refused("{\"program\": \"a.exe\", \"error_contains\": \"a\", \"timeout_seconds\": 5, "
            "\"exit_code\": 0, \"expected\": \"a.txt\"}",
            "array of strings");
    refused("{\"program\": \"a.exe\", \"error_contains\": [\"a\"], \"error_contains\": [\"b\"], "
            "\"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}",
            "twice");
    refused("{\"session\": \"start_stop\", \"error_contains\": [\"a\"], \"timeout_seconds\": 5}",
            "error_contains");
    refused(PP_DEVICE_HEAD "\"device_like\": \"dev_null\", \"pool_mib\": 512, \"runs\": 2, "
                           "\"error_contains\": [\"a\"], " PP_DEVICE_TAIL,
            "/dev/null");
}

// The start and the end of a program case's object, which the tests of "modes" and of the members
// about the session's processes take around the members that they try.
#define PP_MODES_HEAD "{\"program\": \"a.exe\", "
#define PP_MODES_TAIL ", \"timeout_seconds\": 5, \"exit_code\": 0, \"expected\": \"a.txt\"}"

static void modes_member(void) {
    pp_case_t result;
    char error[256] = "";
    // A case without "modes" runs in every mode that its other members allow.
    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.modes, 0);
    PP_CHECK(pp_case_runs_in_mode(&result, "single"));
    PP_CHECK(pp_case_runs_in_mode(&result, "pool"));
    PP_CHECK(pp_case_runs_in_mode(&result, "multi"));
    pp_case_free(&result);

    PP_CHECK(
        parse(PP_MODES_HEAD "\"modes\": [\"multi\"]" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.modes, PP_CASE_MODE_MULTI);
    PP_CHECK(!pp_case_runs_in_mode(&result, "single"));
    PP_CHECK(!pp_case_runs_in_mode(&result, "pool"));
    PP_CHECK(pp_case_runs_in_mode(&result, "multi"));
    PP_CHECK(!pp_case_runs_in_mode(&result, "other"));
    pp_case_free(&result);

    // The order of the names does not matter, and the list reads in the harness's order.
    PP_CHECK(parse(PP_MODES_HEAD "\"modes\": [\"pool\", \"single\"]" PP_MODES_TAIL, &result, error,
                   sizeof error));
    PP_CHECK_EQUAL(result.modes, PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL);
    PP_CHECK(pp_case_runs_in_mode(&result, "single"));
    PP_CHECK(pp_case_runs_in_mode(&result, "pool"));
    PP_CHECK(!pp_case_runs_in_mode(&result, "multi"));
    PP_CHECK_TEXT(pp_case_modes_text(result.modes), "single and pool");
    pp_case_free(&result);

    PP_CHECK(parse(PP_MODES_HEAD "\"modes\": [\"multi\", \"pool\", \"single\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.modes, PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI);
    PP_CHECK(pp_case_runs_in_mode(&result, "multi"));
    pp_case_free(&result);

    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_SINGLE), "single");
    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_POOL), "pool");
    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_MULTI), "multi");
    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_SINGLE | PP_CASE_MODE_MULTI), "single and multi");
    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI), "pool and multi");
    PP_CHECK_TEXT(pp_case_modes_text(PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL | PP_CASE_MODE_MULTI),
                  "single, pool and multi");

    // The list goes with what the case's other members allow.
    PP_CHECK(
        parse(PP_MODES_HEAD
              "\"modes\": [\"single\", \"pool\"], \"display\": "
              "{\"width\": 64, \"height\": 64, \"scale\": 1, \"refresh_rate\": 60}" PP_MODES_TAIL,
              &result, error, sizeof error));
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"modes\": [\"pool\"], \"pool_mib\": 512" PP_MODES_TAIL, &result,
                   error, sizeof error));
    PP_CHECK_EQUAL(result.modes, PP_CASE_MODE_POOL);
    pp_case_free(&result);
    PP_CHECK(parse("{\"session\": \"start_stop\", \"modes\": [\"single\", \"pool\"], "
                   "\"timeout_seconds\": 5}",
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.modes, PP_CASE_MODE_SINGLE | PP_CASE_MODE_POOL);
    pp_case_free(&result);
    PP_CHECK_EQUAL(result.modes, 0);
}

static void modes_refused(void) {
    refused(PP_MODES_HEAD "\"modes\": []" PP_MODES_TAIL, "at least one mode");
    refused(PP_MODES_HEAD "\"modes\": [\"fast\"]" PP_MODES_TAIL, "must be \"single\"");
    refused(PP_MODES_HEAD "\"modes\": [\"Single\"]" PP_MODES_TAIL, "must be \"single\"");
    refused(PP_MODES_HEAD "\"modes\": [\"\"]" PP_MODES_TAIL, "must be \"single\"");
    refused(PP_MODES_HEAD "\"modes\": [\"single\", \"single\"]" PP_MODES_TAIL, "appears twice");
    refused(PP_MODES_HEAD "\"modes\": [\"single\", \"pool\", \"pool\"]" PP_MODES_TAIL,
            "appears twice");
    refused(PP_MODES_HEAD "\"modes\": [1]" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"modes\": \"multi\"" PP_MODES_TAIL, "array of strings");
    refused(PP_MODES_HEAD "\"modes\": [\"single\", 2]" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"modes\": [\"single\", \"pool\", \"multi\", \"single\"]" PP_MODES_TAIL,
            "at most 3");
    refused(PP_MODES_HEAD "\"modes\": [\"single\" \"pool\"]" PP_MODES_TAIL, "expected , or ]");
    refused(PP_MODES_HEAD "\"modes\": [\"single\"], \"modes\": [\"pool\"]" PP_MODES_TAIL, "twice");
    // A mode that the case's other members rule out.
    refused("{\"session\": \"start_stop\", \"modes\": [\"multi\"], \"timeout_seconds\": 5}",
            "\"multi\"");
    refused("{\"session\": \"start_stop\", \"modes\": [\"single\", \"multi\"], "
            "\"timeout_seconds\": 5}",
            "\"multi\"");
    refused(PP_MODES_HEAD "\"modes\": [\"multi\"], \"program_folder\": true" PP_MODES_TAIL,
            "\"multi\"");
    refused(PP_MODES_HEAD "\"modes\": [\"pool\", \"multi\"], \"memory\": "
                          "{\"available_mib\": 1, \"footprint_mib\": 1}" PP_MODES_TAIL,
            "\"multi\"");
    refused(PP_MODES_HEAD "\"modes\": [\"single\"], \"pool_mib\": 512" PP_MODES_TAIL,
            "pool mode only");
    refused(PP_MODES_HEAD
            "\"modes\": [\"pool\", \"multi\"], \"pool_check\": \"evict\"" PP_MODES_TAIL,
            "pool mode only");
    refused("{\"session\": \"start_stop\", \"modes\": [\"single\"], \"pool_mib\": 512, "
            "\"timeout_seconds\": 5}",
            "pool mode only");
    refused(PP_MODES_HEAD
            "\"modes\": [\"single\", \"pool\"], \"memory_tier\": \"on\"" PP_MODES_TAIL,
            "pool mode only");
}

static void children_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"children\": {\"started\": 24, \"ended\": 25, "
                                 "\"outlives_program\": true}" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.children.ended, 25);
    PP_CHECK(result.children.has_started);
    PP_CHECK_EQUAL(result.children.started, 24);
    PP_CHECK(result.children.outlives_program);
    pp_case_free(&result);
    // The three optional members, and a case that names multi mode beside others.
    PP_CHECK(parse(PP_MODES_HEAD "\"children\": {\"ended\": 2000}, \"modes\": [\"multi\", "
                                 "\"single\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.children.ended, 2000);
    PP_CHECK(!result.children.has_started);
    PP_CHECK_EQUAL(result.children.helpers, 0);
    PP_CHECK(!result.children.outlives_program);
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"children\": {\"helpers\": 2, \"ended\": 2}" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.children.helpers, 2);
    PP_CHECK_EQUAL(result.children.ended_max, 0);
    PP_CHECK_EQUAL(pp_case_most_children(&result), 2);
    pp_case_free(&result);
    // A number that is luck: the least and the most.
    PP_CHECK(
        parse(PP_MODES_HEAD
              "\"children\": {\"ended_max\": 2000, \"started\": 5, \"ended\": 7}" PP_MODES_TAIL,
              &result, error, sizeof error));
    PP_CHECK_EQUAL(result.children.ended, 7);
    PP_CHECK_EQUAL(result.children.ended_max, 2000);
    PP_CHECK_EQUAL(result.children.started, 5);
    PP_CHECK_EQUAL(pp_case_most_children(&result), 2000);
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.children.ended, 0);
    PP_CHECK_EQUAL(pp_case_most_children(&result), 0);
    pp_case_free(&result);
}

static void children_refused(void) {
    refused(PP_MODES_HEAD "\"children\": 1" PP_MODES_TAIL, "is an object");
    refused(PP_MODES_HEAD "\"children\": {\"started\": 1}" PP_MODES_TAIL, "needs ended");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 0}" PP_MODES_TAIL, "from 1 to 2000");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 2001}" PP_MODES_TAIL, "from 1 to 2000");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"started\": 2}" PP_MODES_TAIL,
            "neither started nor helpers is above it");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"helpers\": 2}" PP_MODES_TAIL,
            "neither started nor helpers is above it");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"helpers\": -1}" PP_MODES_TAIL,
            "from 0 to 2000");
    refused(PP_MODES_HEAD "\"children\": {\"helpers\": 1, \"helpers\": 1}" PP_MODES_TAIL, "twice");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"ended\": 1}" PP_MODES_TAIL, "twice");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"other\": 1}" PP_MODES_TAIL,
            "has ended, ended_max, started, helpers and outlives_program");
    refused(PP_MODES_HEAD "\"children\": {\"ended_max\": 1}" PP_MODES_TAIL, "needs ended");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"ended_max\": 1}" PP_MODES_TAIL,
            "must be above ended");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"ended_max\": 0}" PP_MODES_TAIL,
            "\"ended_max\" must be from 1 to 2000");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"ended_max\": 2001}" PP_MODES_TAIL,
            "\"ended_max\" must be from 1 to 2000");
    refused(PP_MODES_HEAD
            "\"children\": {\"ended_max\": 2, \"ended_max\": 2, \"ended\": 1}" PP_MODES_TAIL,
            "twice");
    refused(PP_MODES_HEAD
            "\"children\": {\"ended\": 1, \"ended_max\": 3, \"started\": 2}" PP_MODES_TAIL,
            "neither started nor helpers is above it");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1, \"outlives_program\": 1}" PP_MODES_TAIL,
            "true or false");
    refused(PP_MODES_HEAD
            "\"children\": {\"ended\": 1}, \"children\": {\"ended\": 1}" PP_MODES_TAIL,
            "twice");
    refused(PP_MODES_HEAD "\"children\": {\"ended\": 1}, \"modes\": [\"multi\"]" PP_MODES_TAIL,
            "names \"multi\" alone");
    refused("{\"session\": \"start_stop\", \"children\": {\"ended\": 1}, \"timeout_seconds\": 5}",
            "runs no program");
}

static void blocked_programs_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"blocked_programs\": [\"a.exe\", \"tools/b.exe\"], "
                                 "\"program_folder\": true" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.blocked_program_count, 2);
    PP_CHECK_TEXT(result.blocked_programs[1], "tools/b.exe");
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(result.blocked_programs[0] == NULL);
    refused(PP_MODES_HEAD "\"blocked_programs\": [\"a.exe\"]" PP_MODES_TAIL, "program_folder");
    refused(PP_MODES_HEAD "\"blocked_programs\": [\"\"], \"program_folder\": true" PP_MODES_TAIL,
            "must not be empty");
    refused("{\"session\": \"start_stop\", \"blocked_programs\": [\"a\"], \"timeout_seconds\": 5}",
            "runs no program");
}

static void helper_programs_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"helper_programs\": [\"tools/a.exe\", \"b.exe\", \"c.exe\", "
                                 "\"d.exe\"], \"program_folder\": true" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.helper_program_count, 4);
    PP_CHECK_TEXT(result.helper_programs[0], "tools/a.exe");
    PP_CHECK_EQUAL(result.blocked_program_count, 0);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(result.helper_programs[0] == NULL);
    refused(PP_MODES_HEAD "\"helper_programs\": [\"a.exe\"]" PP_MODES_TAIL, "program_folder");
    refused(PP_MODES_HEAD "\"helper_programs\": [\"a\", \"b\", \"c\", \"d\", \"e\"], "
                          "\"program_folder\": true" PP_MODES_TAIL,
            "\"helper_programs\" has at most 4 strings");
    refused(PP_MODES_HEAD "\"helper_programs\": [\"a\"], \"helper_programs\": [\"b\"], "
                          "\"program_folder\": true" PP_MODES_TAIL,
            "twice");
    refused("{\"session\": \"start_stop\", \"helper_programs\": [\"a\"], \"timeout_seconds\": 5}",
            "runs no program");
}

static void launch_as_member(void) {
    pp_case_t result;
    char error[256] = "";
    // The name alone keeps the case one of every mode, and changes nothing but the name.
    PP_CHECK(parse(PP_MODES_HEAD "\"launch_as\": \"steam.exe\", \"companions\": "
                                 "[\"c.exe\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_TEXT(result.program, "a.exe");
    PP_CHECK_TEXT(pp_case_launch_name(&result), "steam.exe");
    PP_CHECK(!pp_case_needs_session(&result) && !pp_case_never_runs(&result));
    pp_case_free(&result);
    PP_CHECK(result.launch_as == NULL);
    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK_TEXT(pp_case_launch_name(&result), "a.exe");
    pp_case_free(&result);
    refused(PP_MODES_HEAD "\"launch_as\": \"steam\"" PP_MODES_TAIL, "\"launch_as\" must be a file");
    refused(PP_MODES_HEAD "\"launch_as\": \"bin/steam.exe\"" PP_MODES_TAIL,
            "\"launch_as\" must be a file");
    refused(PP_MODES_HEAD "\"launch_as\": 1" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"launch_as\": \"b.exe\", \"launch_as\": \"b.exe\"" PP_MODES_TAIL,
            "twice");
    refused(PP_MODES_HEAD "\"launch_as\": \"b.exe\", \"companions\": [\"b.exe\"]" PP_MODES_TAIL,
            "or its \"launch_as\"");
    refused("{\"session\": \"start_stop\", \"launch_as\": \"b.exe\", \"timeout_seconds\": 5}",
            "runs no program");
}

// left_behind and stop_at, which say how the session of a program ends.
static void session_end_members(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"left_behind\": 1, \"stop_at\": \"a: the session can stop\", "
                                 "\"modes\": [\"single\", \"pool\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.left_behind, 1);
    PP_CHECK_TEXT(result.stop_at, "a: the session can stop");
    PP_CHECK(pp_case_needs_session(&result) && !pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(result.stop_at == NULL);
    // Each of the two alone needs a session, and a case without them leaves nothing behind.
    PP_CHECK(parse(PP_MODES_HEAD "\"left_behind\": 8" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.left_behind == 8U && result.stop_at == NULL);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"stop_at\": \"b\"" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.left_behind == 0U && pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.left_behind == 0U && result.stop_at == NULL && !pp_case_needs_session(&result));
    pp_case_free(&result);
}

// dock_host, which launches the program as the session's Dock host.
static void dock_host(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"dock_host\": true, \"stop_at\": \"b\"" PP_MODES_TAIL, &result,
                   error, sizeof error));
    PP_CHECK(result.dock_host && pp_case_needs_session(&result) && !pp_case_needs_pool(&result));
    pp_case_free(&result);
    // It needs a session by itself, and a case without it, or with false, launches the title.
    PP_CHECK(
        parse(PP_MODES_HEAD "\"dock_host\": true" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.dock_host && pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(
        parse(PP_MODES_HEAD "\"dock_host\": false" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(!result.dock_host && !pp_case_needs_session(&result));
    pp_case_free(&result);
    refused(PP_MODES_HEAD "\"dock_host\": 1" PP_MODES_TAIL, "expected true or false");
    refused(PP_MODES_HEAD "\"dock_host\": true, \"dock_host\": true" PP_MODES_TAIL, "twice");
    refused(PP_MODES_HEAD "\"dock_host\": true, \"modes\": [\"multi\"]" PP_MODES_TAIL,
            "left_behind, stop_at or dock_host");
    refused("{\"session\": \"start_stop\", \"dock_host\": true, \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"program\": \"a.exe\", \"launch_refused\": \"start\", \"dock_host\": true, "
            "\"timeout_seconds\": 60}",
            "are for a program that runs");
}

static void session_end_members_refused(void) {
    refused(PP_MODES_HEAD "\"left_behind\": 0" PP_MODES_TAIL,
            "\"left_behind\" must be from 1 to 8");
    refused(PP_MODES_HEAD "\"left_behind\": 9" PP_MODES_TAIL,
            "\"left_behind\" must be from 1 to 8");
    refused(PP_MODES_HEAD "\"left_behind\": 1, \"left_behind\": 1" PP_MODES_TAIL, "twice");
    refused(PP_MODES_HEAD "\"stop_at\": 1" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"stop_at\": \"\"" PP_MODES_TAIL, "\"stop_at\" is a line");
    refused(PP_MODES_HEAD "\"stop_at\": \"b\", \"stop_at\": \"b\"" PP_MODES_TAIL, "twice");
    refused(PP_MODES_HEAD "\"stop_at\": \"b\", \"audio\": \"pattern\"" PP_MODES_TAIL,
            "\"stop_at\" is a line, for a case without display");
    refused(PP_MODES_HEAD "\"left_behind\": 1, \"modes\": [\"multi\"]" PP_MODES_TAIL,
            "left_behind, stop_at or dock_host");
    refused(PP_MODES_HEAD "\"stop_at\": \"b\", \"modes\": [\"multi\"]" PP_MODES_TAIL,
            "left_behind, stop_at or dock_host");
    refused("{\"session\": \"start_stop\", \"left_behind\": 1, \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"session\": \"start_stop\", \"stop_at\": \"b\", \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"program\": \"a.exe\", \"launch_refused\": \"start\", \"left_behind\": 1, "
            "\"timeout_seconds\": 60}",
            "are for a program that runs");
}

#define PP_REFUSED_HEAD "{\"program\": \"a.exe\", \"launch_refused\": \"launch\", "
#define PP_DENIED_HEAD "{\"program\": \"a.exe\", \"launch_refused\": \"start\", "
#define PP_REFUSED_TAIL ", \"timeout_seconds\": 60}"

static void launch_refused_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_REFUSED_HEAD "\"launch_as\": \"steam.exe\", \"arguments\": [\"exit\", "
                                   "\"41\"], \"modes\": [\"single\", \"pool\"]" PP_REFUSED_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.launch_refused, PP_CASE_REFUSED_LAUNCH);
    PP_CHECK(pp_case_never_runs(&result) && pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result) && result.expected == NULL);
    PP_CHECK_EQUAL(result.exit_code, 1);
    pp_case_free(&result);
    // The rules of every program refuse this one, and the title's list is one of them.
    PP_CHECK(parse(PP_DENIED_HEAD "\"program_folder\": true, \"blocked_programs\": [\"a.exe\"], "
                                  "\"error_contains\": [\"b\"]" PP_REFUSED_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.launch_refused, PP_CASE_REFUSED_START);
    PP_CHECK(pp_case_never_runs(&result) && pp_case_needs_session(&result));
    PP_CHECK_EQUAL(result.exit_code, 0xC0000022U);
    pp_case_free(&result);
    refused("{\"program\": \"a.exe\", \"launch_refused\": \"never\"" PP_REFUSED_TAIL,
            "must be \"launch\" or \"start\"");
    refused("{\"program\": \"a.exe\", \"launch_refused\": true" PP_REFUSED_TAIL,
            "expected a string");
    refused(PP_REFUSED_HEAD "\"launch_refused\": \"start\"" PP_REFUSED_TAIL, "twice");
    refused(PP_REFUSED_HEAD "\"modes\": [\"multi\"]" PP_REFUSED_TAIL, "launch_refused");
    refused("{\"session\": \"start_stop\", \"launch_refused\": \"start\", \"timeout_seconds\": 5}",
            "runs no program");
    refused("{\"launch_refused\": \"start\", \"timeout_seconds\": 60}", "needs program");
    // Everything that such a program could use, show or say.
    static const char *const members[] = {
        "\"exit_code\": 1",
        "\"expected\": \"a.txt\"",
        "\"display\": {\"width\": 64, \"height\": 64, \"scale\": 1, \"refresh_rate\": 60}",
        "\"audio\": \"pattern\"",
        "\"input\": \"pads\"",
        "\"program_folder\": true, \"device_like\": \"captured\", \"pool_mib\": 512, \"runs\": 2",
        "\"memory\": {\"available_mib\": 1, \"footprint_mib\": 1}",
        "\"memory_tier\": \"on\"",
        "\"pool_check\": \"images\"",
        "\"second_process\": {\"exit_code\": 0, \"expected\": \"b.txt\"}",
        "\"steam_token\": true",
        "\"children\": {\"ended\": 1}",
        "\"taken_addresses\": \"image_base\"",
    };
    const size_t count = sizeof members / sizeof members[0];
    for (size_t index = 0U; index < 2U * count; index++) {
        char text[512];
        (void)snprintf(text, sizeof text, "%s%s%s",
                       index < count ? PP_REFUSED_HEAD : PP_DENIED_HEAD, members[index % count],
                       PP_REFUSED_TAIL);
        const bool passed = parse(text, &result, error, sizeof error);
        if (passed || (strstr(error, "that never runs") == NULL &&
                       strstr(error, "that cannot start") == NULL)) {
            (void)fprintf(stderr, "%s: %s\n", text, passed ? "accepted" : error);
            PP_CHECK(false);
        }
    }
}

static void dead_names_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(
        parse(PP_MODES_HEAD "\"dead_names_max\": 64" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.has_dead_names_max);
    PP_CHECK_EQUAL(result.dead_names_max, 64);
    pp_case_free(&result);

    // 0 is a bound of its own, not the member left out.
    PP_CHECK(
        parse(PP_MODES_HEAD "\"dead_names_max\": 0" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.has_dead_names_max);
    PP_CHECK_EQUAL(result.dead_names_max, 0);
    pp_case_free(&result);

    PP_CHECK(parse(PP_MODES_HEAD "\"dead_names_max\": 1000000" PP_MODES_TAIL, &result, error,
                   sizeof error));
    PP_CHECK_EQUAL(result.dead_names_max, 1000000);
    pp_case_free(&result);

    PP_CHECK(parse("{\"session\": \"start_stop\", \"timeout_seconds\": 5, \"dead_names_max\": 8}",
                   &result, error, sizeof error));
    PP_CHECK(result.has_dead_names_max);
    pp_case_free(&result);

    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(!result.has_dead_names_max);
    pp_case_free(&result);
}

static void dead_names_refused(void) {
    refused(PP_MODES_HEAD "\"dead_names_max\": -1" PP_MODES_TAIL, "from 0 to 1000000");
    refused(PP_MODES_HEAD "\"dead_names_max\": 1000001" PP_MODES_TAIL, "from 0 to 1000000");
    refused(PP_MODES_HEAD "\"dead_names_max\": 1.5" PP_MODES_TAIL, "expected , or }");
    refused(PP_MODES_HEAD "\"dead_names_max\": \"64\"" PP_MODES_TAIL, "expected an integer");
    refused(PP_MODES_HEAD "\"dead_names_max\": true" PP_MODES_TAIL, "expected an integer");
    refused(PP_MODES_HEAD "\"dead_names_max\": 1, \"dead_names_max\": 2" PP_MODES_TAIL, "twice");
}

static void companions_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD
                   "\"companions\": [\"b.exe\"], \"modes\": [\"multi\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.companion_count, 1);
    PP_CHECK_TEXT(result.companions[0], "b.exe");
    PP_CHECK_TEXT(result.program, "a.exe");
    pp_case_free(&result);
    PP_CHECK_EQUAL(result.companion_count, 0);
    PP_CHECK(result.companions[0] == NULL);

    PP_CHECK(parse(PP_MODES_HEAD
                   "\"companions\": [\"b.exe\", \"c.exe\", \"d.exe\", \"e-1_2.exe\"]" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.companion_count, 4);
    PP_CHECK_TEXT(result.companions[3], "e-1_2.exe");
    pp_case_free(&result);

    // A library, for a program that finds it beside itself.
    PP_CHECK(parse(PP_MODES_HEAD "\"companions\": [\"xinput1_3.dll\"]" PP_MODES_TAIL, &result,
                   error, sizeof error));
    PP_CHECK_EQUAL(result.companion_count, 1);
    PP_CHECK_TEXT(result.companions[0], "xinput1_3.dll");
    pp_case_free(&result);

    // Without the member, a case has no companion; the member goes with program_folder.
    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK_EQUAL(result.companion_count, 0);
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD
                   "\"companions\": [\"b.exe\"], \"program_folder\": true" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_EQUAL(result.companion_count, 1);
    pp_case_free(&result);
}

static void companions_refused(void) {
    refused(PP_MODES_HEAD "\"companions\": []" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"companions\": [\"\"]" PP_MODES_TAIL, "must not be empty");
    refused(PP_MODES_HEAD "\"companions\": [1]" PP_MODES_TAIL, "expected a string");
    refused(PP_MODES_HEAD "\"companions\": \"b.exe\"" PP_MODES_TAIL, "array of strings");
    refused(PP_MODES_HEAD "\"companions\": [\"1.exe\", \"2.exe\", \"3.exe\", \"4.exe\", "
                          "\"5.exe\"]" PP_MODES_TAIL,
            "at most 4");
    refused(PP_MODES_HEAD "\"companions\": [\"b.exe\"], \"companions\": [\"c.exe\"]" PP_MODES_TAIL,
            "twice");
    refused(PP_MODES_HEAD "\"companions\": [\"b.exe\", \"b.exe\"]" PP_MODES_TAIL, "appears twice");
    refused(PP_MODES_HEAD "\"companions\": [\"a.exe\"]" PP_MODES_TAIL, "must not be the");
    refused(PP_MODES_HEAD "\"companions\": [\"b.txt\"]" PP_MODES_TAIL, "ending in .exe or .dll");
    refused(PP_MODES_HEAD "\"companions\": [\"dir/b.dll\"]" PP_MODES_TAIL, "ending in .exe");
    refused(PP_MODES_HEAD "\"companions\": [\".dll\"]" PP_MODES_TAIL, "ending in .exe");
    refused(PP_MODES_HEAD "\"companions\": [\"dir/b.exe\"]" PP_MODES_TAIL, "ending in .exe");
    refused(PP_MODES_HEAD "\"companions\": [\"..\\\\b.exe\"]" PP_MODES_TAIL, "ending in .exe");
    refused(PP_MODES_HEAD "\"companions\": [\".b.exe\"]" PP_MODES_TAIL, "ending in .exe");
    // A session case runs no program, so it has no companion.
    refused("{\"session\": \"start_stop\", \"companions\": [\"b.exe\"], \"timeout_seconds\": 5}",
            "companions");
}

// The build of the companions: that of the program without the member, and either build with it.
static void companions_architecture_member(void) {
    static const struct {
        const char *members;
        pp_case_architecture_t program;
        pp_case_architecture_t companions;
    } k_cases[] = {
        {"", PP_CASE_X86_64, PP_CASE_X86_64},
        {"\"architecture\": \"x86\", ", PP_CASE_X86, PP_CASE_X86},
        {
            "\"architecture\": \"x86\", \"companions_architecture\": \"x86_64\", ",
            PP_CASE_X86,
            PP_CASE_X86_64,
        },
        {"\"companions_architecture\": \"x86\", ", PP_CASE_X86_64, PP_CASE_X86},
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        char text[512];
        PP_CHECK((size_t)snprintf(
                     text, sizeof text, "%s%s\"companions\": [\"b.exe\"], \"modes\": [\"multi\"]%s",
                     PP_MODES_HEAD, k_cases[index].members, PP_MODES_TAIL) < sizeof text);
        pp_case_t result;
        char error[256] = "";
        PP_CHECK(parse(text, &result, error, sizeof error));
        PP_CHECK_EQUAL(result.architecture, k_cases[index].program);
        PP_CHECK_EQUAL(result.companions_architecture, k_cases[index].companions);
        pp_case_free(&result);
    }
    refused(PP_MODES_HEAD "\"companions_architecture\": \"x86\"" PP_MODES_TAIL,
            "needs \"companions\"");
    refused(PP_MODES_HEAD "\"companions\": [\"b.exe\"], "
                          "\"companions_architecture\": \"i686\"" PP_MODES_TAIL,
            "\"companions_architecture\" must be");
    refused(PP_MODES_HEAD "\"companions\": [\"b.exe\"], \"companions_architecture\": \"x86\", "
                          "\"companions_architecture\": \"x86\"" PP_MODES_TAIL,
            "twice");
    refused("{\"session\": \"start_stop\", \"companions_architecture\": \"x86\", "
            "\"timeout_seconds\": 5}",
            "companions_architecture");
}

// The second process of a case: its program, which may be the case's own, its arguments, exit code
// and expected output, and how often it is started. It needs a session, so it rules multi mode out.
static void second_process_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"second_process\": {\"program\": \"b.exe\", "
                                 "\"arguments\": [\"--one\", \"two\"], \"exit_code\": 3, "
                                 "\"expected\": \"b.txt\", \"launches\": 200}" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK(result.has_second_process);
    PP_CHECK_TEXT(result.program, "a.exe");
    PP_CHECK_EQUAL(result.argument_count, 0);
    PP_CHECK_TEXT(result.second_process.program, "b.exe");
    PP_CHECK_EQUAL(result.second_process.argument_count, 2);
    PP_CHECK_TEXT(result.second_process.arguments[0], "--one");
    PP_CHECK_TEXT(result.second_process.arguments[1], "two");
    PP_CHECK_EQUAL(result.second_process.exit_code, 3);
    PP_CHECK_TEXT(result.second_process.expected, "b.txt");
    PP_CHECK_EQUAL(result.second_process.launches, 200);
    PP_CHECK(pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(!result.has_second_process && result.second_process.program == NULL);

    PP_CHECK(parse(PP_MODES_HEAD "\"program_folder\": false, \"companions\": [\"b.exe\"], "
                                 "\"modes\": [\"single\", \"pool\"], \"second_process\": "
                                 "{\"exit_code\": 0, \"expected\": \"b.txt\"}" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK(result.second_process.program == NULL);
    PP_CHECK_EQUAL(result.second_process.argument_count, 0);
    PP_CHECK_EQUAL(result.second_process.launches, 1);
    pp_case_free(&result);

    PP_CHECK(parse(PP_MODES_HEAD "\"runs\": 1" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(!result.has_second_process);
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);
}

// A case with this value of "second_process" is refused with a message that holds part.
static void second_refused(const char *value, const char *part) {
    char text[512];
    const int length =
        snprintf(text, sizeof text, PP_MODES_HEAD "\"second_process\": %s" PP_MODES_TAIL, value);
    PP_CHECK(length > 0 && (size_t)length < sizeof text);
    refused(text, part);
}

#define PP_SECOND_MEMBER "\"second_process\": {\"exit_code\": 0, \"expected\": \"b.txt\"}"

static void second_process_refused(void) {
    second_refused("\"b.exe\"", "is an object");
    second_refused("{}", "expected a string");
    second_refused("{\"exit_code\": 0}", "needs exit_code and expected");
    second_refused("{\"expected\": \"b.txt\"}", "needs exit_code and expected");
    second_refused("{\"exit_code\": 256, \"expected\": \"b.txt\"}", "from 0 to 255");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\", \"launches\": 0}", "from 1 to 200");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\", \"launches\": 201}",
                   "from 1 to 200");
    second_refused("{\"exit_code\": 0, \"exit_code\": 0}", "twice");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\", \"runs\": 2}",
                   "arguments, exit_code, expected and launches");
    second_refused("{\"exit_code\": 0, \"expected\": \"dir/b.txt\"}", "ending in .txt");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\", \"program\": \"b.dll\"}",
                   "ending in .exe");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\", \"arguments\": [\"a\", \"\"]}",
                   "must not be empty");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, " PP_SECOND_MEMBER, "twice");

    // The members whose checks are made for one program in the session.
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"program_folder\": true",
                   "does not go with");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"input\": \"pads\"",
                   "does not go with");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"audio\": \"tone\"",
                   "does not go with");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"memory_tier\": \"on\"",
                   "does not go with");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"display\": {\"width\": 8, "
                   "\"height\": 8, \"scale\": 1, \"refresh_rate\": 60}",
                   "does not go with");
    second_refused("{\"exit_code\": 0, \"expected\": \"b.txt\"}, \"modes\": [\"multi\"]",
                   "a second process");
    // A session case runs no program, so nothing is there for a second one to run beside.
    refused("{\"session\": \"start_stop\", " PP_SECOND_MEMBER ", \"timeout_seconds\": 5}",
            "second_process");
}

// "graphics_checks": the checks of an image case without an image. It needs a session, keeps out of
// multi mode and does not go with "image".
static void graphics_checks_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_MODES_HEAD "\"graphics_checks\": true" PP_MODES_TAIL, &result, error,
                   sizeof error));
    PP_CHECK(result.graphics_checks);
    PP_CHECK(pp_case_checks_graphics(&result));
    PP_CHECK(pp_case_needs_session(&result));
    PP_CHECK(!pp_case_needs_pool(&result));
    pp_case_free(&result);
    PP_CHECK(parse(PP_MODES_HEAD "\"graphics_checks\": false" PP_MODES_TAIL, &result, error,
                   sizeof error));
    PP_CHECK(!pp_case_checks_graphics(&result));
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);
    static const char display[] =
        "\"display\": {\"width\": 8, \"height\": 8, \"scale\": 1, \"refresh_rate\": 60}, ";
    static const char image[] = "\"image\": {\"center\": [1, 2, 3], \"corners\": [4, 5, 6]}";
    char text[512];
    (void)snprintf(text, sizeof text, PP_MODES_HEAD "%s%s" PP_MODES_TAIL, display, image);
    PP_CHECK(parse(text, &result, error, sizeof error));
    PP_CHECK(pp_case_checks_graphics(&result));
    pp_case_free(&result);
    (void)snprintf(text, sizeof text, PP_MODES_HEAD "%s%s, \"graphics_checks\": true" PP_MODES_TAIL,
                   display, image);
    refused(text, "does not go with \"image\"");
    (void)snprintf(text, sizeof text,
                   PP_MODES_HEAD "%s%s, \"graphics_checks\": false" PP_MODES_TAIL, display, image);
    refused(text, "does not go with \"image\"");
    refused(PP_MODES_HEAD "\"graphics_checks\": 1" PP_MODES_TAIL, "true or false");
    refused(PP_MODES_HEAD "\"graphics_checks\": true, \"graphics_checks\": true" PP_MODES_TAIL,
            "twice");
    refused(PP_MODES_HEAD "\"graphics_checks\": true, \"modes\": [\"multi\"]" PP_MODES_TAIL,
            "graphics_checks");
    refused(PP_MODES_HEAD "\"graphics_checks\": true, \"program_folder\": true, "
                          "\"device_like\": \"dev_null\", \"pool_mib\": 512, \"runs\": "
                          "2" PP_MODES_TAIL,
            "do not go with");
    refused("{\"program\": \"a.exe\", \"graphics_checks\": true, \"taken_addresses\": "
            "\"image_base\", \"timeout_seconds\": 5}",
            "cannot start");
    refused("{\"program\": \"a.exe\", \"graphics_checks\": true, \"launch_refused\": "
            "\"start\", \"timeout_seconds\": 5}",
            "never runs");
    refused("{\"session\": \"start_stop\", \"graphics_checks\": true, \"timeout_seconds\": 5}",
            "runs no program");
}

#define PP_LATER_HEAD                                                                              \
    "{\"program\": \"a.exe\", \"program_folder\": true, \"pool_mib\": 512, "                       \
    "\"device_like\": \"captured\", "

// "expected_later": the output of the runs after the first, for a case whose runs share a prefix.
static void expected_later_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_LATER_HEAD "\"runs\": 2, \"expected_later\": \"b.txt\"" PP_MODES_TAIL,
                   &result, error, sizeof error));
    PP_CHECK_TEXT(result.expected, "a.txt");
    PP_CHECK_TEXT(result.expected_later, "b.txt");
    pp_case_free(&result);
    PP_CHECK(result.expected_later == NULL);
    PP_CHECK(parse(PP_LATER_HEAD "\"runs\": 2" PP_MODES_TAIL, &result, error, sizeof error));
    PP_CHECK(result.expected_later == NULL);
    pp_case_free(&result);

    // Without "device_like" each run starts from a fresh prefix, however many there are.
    refused(PP_MODES_HEAD "\"runs\": 2, \"expected_later\": \"b.txt\"" PP_MODES_TAIL,
            "\"expected_later\" needs");
    refused(PP_MODES_HEAD "\"expected_later\": \"b.txt\"" PP_MODES_TAIL,
            "\"expected_later\" needs");
    refused(PP_LATER_HEAD "\"expected_later\": \"b.txt\"" PP_MODES_TAIL, "\"runs\" of 2 or more");
    refused(PP_LATER_HEAD "\"runs\": 2, \"expected_later\": 2" PP_MODES_TAIL, "expected a string");
    refused(PP_LATER_HEAD "\"runs\": 2, \"expected_later\": \"dir/b.txt\"" PP_MODES_TAIL,
            "\"expected_later\" must be a file name");
    refused(PP_LATER_HEAD "\"runs\": 2, \"expected_later\": \"b.json\"" PP_MODES_TAIL,
            "\"expected_later\" must be a file name");
    refused(PP_LATER_HEAD "\"runs\": 2, \"expected_later\": \"b.txt\", "
                          "\"expected_later\": \"b.txt\"" PP_MODES_TAIL,
            "twice");
    refused("{\"session\": \"start_stop\", \"expected_later\": \"b.txt\", "
            "\"timeout_seconds\": 5}",
            "runs no program");
}

#define PP_STATUS_HEAD "{\"program\": \"a.exe\", \"timeout_seconds\": 5, \"expected\": \"a.txt\", "

// "exit_code" as a string: an NTSTATUS, which multi mode cannot see whole.
static void exit_code_status_member(void) {
    static const struct {
        const char *text;
        uint32_t code;
    } k_codes[] = {
        {"\"0xC0000135\"", 0xC0000135U},
        {"\"0x00000100\"", 0x100U},
        {"\"0xFFFFFFFF\"", 0xFFFFFFFFU},
        {"\"0x89ABCDEF\"", 0x89ABCDEFU},
    };
    pp_case_t result;
    char error[256] = "";
    char text[512];
    for (size_t index = 0U; index < sizeof k_codes / sizeof k_codes[0]; index++) {
        (void)snprintf(text, sizeof text, PP_STATUS_HEAD "\"exit_code\": %s}", k_codes[index].text);
        PP_CHECK(parse(text, &result, error, sizeof error));
        PP_CHECK_EQUAL(result.exit_code, k_codes[index].code);
        PP_CHECK(pp_case_needs_session(&result));
        PP_CHECK(!pp_case_needs_pool(&result));
        pp_case_free(&result);
    }
    PP_CHECK(parse(PP_STATUS_HEAD "\"exit_code\": 255}", &result, error, sizeof error));
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);

    refused(PP_STATUS_HEAD "\"exit_code\": \"0x000000FF\"}", "below 0x100");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0x00000000\"}", "below 0x100");
    static const char *const k_wrong[] = {
        "\"0\"",           "\"3221225781\"", "\"0xc0000135\"", "\"0XC0000135\"", "\"0xC000135\"",
        "\"0xC00000135\"", "\"C0000135\"",   "\"0xC000013G\"", "\"0x C000135\"", "\"\"",
    };
    for (size_t index = 0U; index < sizeof k_wrong / sizeof k_wrong[0]; index++) {
        (void)snprintf(text, sizeof text, PP_STATUS_HEAD "\"exit_code\": %s}", k_wrong[index]);
        refused(text, "8 hexadecimal digits");
    }
    refused(PP_STATUS_HEAD "\"exit_code\": true}", "expected an integer");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0xC0000135\", \"exit_code\": 0}", "twice");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0xC0000135\", \"modes\": [\"multi\"]}",
            "exit_code above 255");
    // The second process's exit code stays a number.
    second_refused("{\"exit_code\": \"0xC0000135\", \"expected\": \"b.txt\"}",
                   "expected an integer");
}

// "unhandled_exception": it needs the exit code in the form of a string.
static void unhandled_exception_member(void) {
    pp_case_t result;
    char error[256] = "";
    PP_CHECK(parse(PP_STATUS_HEAD "\"exit_code\": \"0xC0000005\", \"unhandled_exception\": true}",
                   &result, error, sizeof error));
    PP_CHECK(result.unhandled_exception);
    PP_CHECK(pp_case_needs_session(&result));
    pp_case_free(&result);
    PP_CHECK(parse(PP_STATUS_HEAD "\"exit_code\": 3, \"unhandled_exception\": false}", &result,
                   error, sizeof error));
    PP_CHECK(!result.unhandled_exception);
    PP_CHECK(!pp_case_needs_session(&result));
    pp_case_free(&result);

    refused(PP_STATUS_HEAD "\"exit_code\": 5, \"unhandled_exception\": true}",
            "in the form of a string");
    refused("{\"program\": \"a.exe\", \"unhandled_exception\": true, \"launch_refused\": "
            "\"start\", \"timeout_seconds\": 5}",
            "in the form of a string");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0xC0000005\", \"unhandled_exception\": \"yes\"}",
            "true or false");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0xC0000005\", \"unhandled_exception\": true, "
                           "\"unhandled_exception\": true}",
            "twice");
    refused(PP_STATUS_HEAD "\"exit_code\": \"0xC0000005\", \"unhandled_exception\": true, "
                           "\"program_folder\": true, \"device_like\": \"dev_null\", "
                           "\"pool_mib\": 512, \"runs\": 2}",
            "do not go with");
    refused("{\"session\": \"start_stop\", \"unhandled_exception\": true, "
            "\"timeout_seconds\": 5}",
            "runs no program");
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"valid_case", valid_case},
        {"environment_and_runs", environment_and_runs},
        {"environment_and_runs_refused", environment_and_runs_refused},
        {"environment_of_the_runs", environment_of_the_runs},
        {"inherited_environment", inherited_environment},
        {"session_cases", session_cases},
        {"session_cases_refused", session_cases_refused},
        {"arguments_are_optional", arguments_are_optional},
        {"error_contains_member", error_contains_member},
        {"missing_or_repeated_member", missing_or_repeated_member},
        {"unknown_member", unknown_member},
        {"wrong_type_or_range", wrong_type_or_range},
        {"file_names_only", file_names_only},
        {"displays", displays},
        {"images_and_shader_cache", images_and_shader_cache},
        {"images_and_shader_cache_refused", images_and_shader_cache_refused},
        {"drawable_member", drawable_member},
        {"memory_members", memory_members},
        {"memory_members_refused", memory_members_refused},
        {"ends_itself", ends_itself},
        {"program_folder", program_folder},
        {"working_folder", working_folder},
        {"case_sensitive_volume", case_sensitive_volume},
        {"present_count", present_count},
        {"frame_rate_cap", frame_rate_cap},
        {"frame_rate_cap_follows_dxmt_config", frame_rate_cap_follows_dxmt_config},
        {"audio_member", audio_member},
        {"input_member", input_member},
        {"image_regions_member", image_regions_member},
        {"device_like", device_like},
        {"keep_prefix_member", keep_prefix_member},
        {"architecture_member", architecture_member},
        {"taken_member", taken_member},
        {"steam_token_member", steam_token_member},
        {"modes_member", modes_member},
        {"modes_refused", modes_refused},
        {"children_member", children_member},
        {"children_refused", children_refused},
        {"blocked_programs_member", blocked_programs_member},
        {"helper_programs_member", helper_programs_member},
        {"launch_as_member", launch_as_member},
        {"launch_refused_member", launch_refused_member},
        {"session_end_members", session_end_members},
        {"session_end_members_refused", session_end_members_refused},
        {"dock_host", dock_host},
        {"dead_names_member", dead_names_member},
        {"dead_names_refused", dead_names_refused},
        {"graphics_checks_member", graphics_checks_member},
        {"expected_later_member", expected_later_member},
        {"exit_code_status_member", exit_code_status_member},
        {"unhandled_exception_member", unhandled_exception_member},
        {"companions_member", companions_member},
        {"companions_refused", companions_refused},
        {"companions_architecture_member", companions_architecture_member},
        {"second_process_member", second_process_member},
        {"second_process_refused", second_process_refused},
        {"malformed", malformed},
        {"error_names_the_line", error_names_the_line},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
