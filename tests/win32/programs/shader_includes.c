// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// shader_includes.exe: how d3dcompiler_47.dll finds the files that a shader includes with its
// standard file include (D3D_COMPILE_STANDARD_FILE_INCLUDE), and where its preprocessor ends a
// source in memory. It has no window and no device. It writes its shaders into a folder of its own
// below the folder for temporary files, makes a folder in it the current one, and removes all of it
// at the end. The current folder does not hold the file that lies beside the shaders.
//
//   backslashes      a file by a path with backslashes, which includes a file beside it
//   slashes          the same by a path with slashes
//   mixed-slashes    the same by a path whose last separator alone is a slash
//   absolute         an include by an absolute path
//   current-folder   an include that lies in the current folder only
//   missing          an include that lies nowhere, which has to fail
//   beside-first     an include that lies beside the file and in the current folder: the one beside
//                    the file is read
//   preprocess-zero  D3DPreprocess of a source that ends in #endif, whose size counts its zero
//   compile-zero     D3DCompile of the same
//   text-after-zero  D3DCompile of a source with a line feed, a zero and more behind its #endif
//
// Each step prints a line before it runs, so that a crash names it, and one with its verdict.
//
//   --wrong-value  the first comparison of the run expects another value, so that the run fails

#include <stdbool.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3dcompiler.h>

#include "test_output.h"

// A source whose last line is #endif, with no line feed behind it. Its size counts the zero.
#define ENDIF_SOURCE "#if 1\nfloat4 main() : SV_Target { return 0.5; }\n#endif"

static const char endif_source[] = ENDIF_SOURCE;
// Other text in the lines behind the zero. Windows' preprocessor reads it as well, so it holds no
// directive, and it stands on a line of its own: behind #endif on its line, Windows refuses it.
static const char junk_source[] = ENDIF_SOURCE "\n\0q7} (@ zx \x01\x7F {{{\nmore of it";

enum { FOLDER_ROOT, FOLDER_SOURCE, FOLDER_CURRENT, FOLDER_ABSOLUTE, FOLDERS };

// The files, each in one of the folders. The last one is written with the path of the file that it
// includes.
struct file {
    unsigned folder;
    const wchar_t *name;
    const char *text;
};

#define SHADER(included, value)                                                                    \
    "#include \"" included "\"\nfloat4 main() : SV_Target { return " value "; }\n"

static const struct file files[] = {
    {FOLDER_SOURCE, L"common.hlsl", SHADER("common.hlsli", "COMMON")},
    {FOLDER_SOURCE, L"common.hlsli", "#define COMMON 0.5\n"},
    {FOLDER_SOURCE, L"current.hlsl", SHADER("current.hlsli", "CURRENT")},
    {FOLDER_CURRENT, L"current.hlsli", "#define CURRENT 0.5\n"},
    {FOLDER_SOURCE, L"missing.hlsl", SHADER("nowhere.hlsli", "0.5")},
    {FOLDER_SOURCE, L"choice.hlsl", SHADER("choice.hlsli", "BESIDE")},
    {FOLDER_SOURCE, L"choice.hlsli", "#define BESIDE 0.5\n"},
    {FOLDER_CURRENT, L"choice.hlsli", "#error the file of the current folder was read\n"},
    {FOLDER_ABSOLUTE, L"absolute.hlsli", "#define ABSOLUTE 0.5\n"},
    {FOLDER_SOURCE, L"absolute.hlsl", NULL},
};

#define FILES (sizeof files / sizeof files[0])

struct includes {
    struct pp_test_run *run;
    const char *step;
    // --wrong-value, until a comparison has used it.
    bool wrong_value;
    wchar_t folders[FOLDERS][MAX_PATH];
};

// ---- Outcomes -------------------------------------------------------------------------------

static void expect(struct includes *includes, const char *what, bool is, bool wanted) {
    if (includes->wrong_value) {
        includes->wrong_value = false;
        wanted = (!wanted) != 0;
    }
    if (is != wanted) {
        char text[160];
        (void)snprintf(text, sizeof text, "%s: %s: %s", includes->step, what, is ? "yes" : "no");
        (void)pp_test_check(includes->run, false, text);
    }
}

static void release(ID3D10Blob *blob) {
    if (blob != NULL) {
        (void)ID3D10Blob_Release(blob);
    }
}

// Says what the compiler answered, when that is not what the step wants.
static void explain(struct includes *includes, HRESULT result, ID3D10Blob *errors) {
    const char *messages = errors != NULL ? ID3D10Blob_GetBufferPointer(errors) : "";
    const int length = errors != NULL ? (int)ID3D10Blob_GetBufferSize(errors) : 0;
    pp_test_line(includes->run, "shader_includes: %s: HRESULT 0x%08lX: %.*s", includes->step,
                 (unsigned long)result, length, messages);
}

// ---- Calls ----------------------------------------------------------------------------------

// Compiles a file of the source folder, by a path in which each separator is as asked for: those
// before the last one, and the last one.
static void compile_file(struct includes *includes, const wchar_t *name, wchar_t before,
                         wchar_t last, bool wanted) {
    wchar_t path[MAX_PATH];
    const int count =
        _snwprintf(path, MAX_PATH, L"%ls\\%ls", includes->folders[FOLDER_SOURCE], name);
    if (count < 0 || count >= MAX_PATH) {
        (void)pp_test_check(includes->run, false, "a path is too long");
        return;
    }
    wchar_t *separator = wcsrchr(path, L'\\');
    for (wchar_t *at = path; *at != L'\0'; at++) {
        if (*at == L'\\' || *at == L'/') {
            *at = at == separator ? last : before;
        }
    }
    ID3D10Blob *code = NULL;
    ID3D10Blob *errors = NULL;
    const HRESULT result = D3DCompileFromFile(path, NULL, D3D_COMPILE_STANDARD_FILE_INCLUDE, "main",
                                              "ps_4_0", 0U, 0U, &code, &errors);
    const bool succeeded = SUCCEEDED(result) != 0;
    if (succeeded != wanted) {
        explain(includes, result, errors);
    }
    expect(includes, "the call succeeded", succeeded, wanted);
    expect(includes, "there is code", code != NULL, wanted);
    release(code);
    release(errors);
}

static void compile_memory(struct includes *includes, const char *source, size_t size) {
    ID3D10Blob *code = NULL;
    ID3D10Blob *errors = NULL;
    const HRESULT result =
        D3DCompile(source, size, NULL, NULL, NULL, "main", "ps_4_0", 0U, 0U, &code, &errors);
    if (FAILED(result)) {
        explain(includes, result, errors);
    }
    expect(includes, "the call succeeded", SUCCEEDED(result) != 0, true);
    expect(includes, "there is code", code != NULL, true);
    release(code);
    release(errors);
}

// ---- Steps ----------------------------------------------------------------------------------

static void backslashes(struct includes *includes) {
    compile_file(includes, L"common.hlsl", L'\\', L'\\', true);
}

static void slashes(struct includes *includes) {
    compile_file(includes, L"common.hlsl", L'/', L'/', true);
}

static void mixed_slashes(struct includes *includes) {
    compile_file(includes, L"common.hlsl", L'\\', L'/', true);
}

static void absolute(struct includes *includes) {
    compile_file(includes, L"absolute.hlsl", L'\\', L'\\', true);
}

static void current_folder(struct includes *includes) {
    compile_file(includes, L"current.hlsl", L'\\', L'\\', true);
}

static void missing(struct includes *includes) {
    compile_file(includes, L"missing.hlsl", L'\\', L'\\', false);
}

static void beside_first(struct includes *includes) {
    compile_file(includes, L"choice.hlsl", L'\\', L'\\', true);
}

static void preprocess_zero(struct includes *includes) {
    ID3D10Blob *text = NULL;
    ID3D10Blob *errors = NULL;
    const HRESULT result =
        D3DPreprocess(endif_source, sizeof endif_source, NULL, NULL, NULL, &text, &errors);
    if (FAILED(result)) {
        explain(includes, result, errors);
    }
    expect(includes, "the call succeeded", SUCCEEDED(result) != 0, true);
    // The text that comes back holds what stood between #if and #endif.
    bool kept = false;
    if (text != NULL) {
        const char *bytes = ID3D10Blob_GetBufferPointer(text);
        const size_t size = ID3D10Blob_GetBufferSize(text);
        for (size_t at = 0U; !kept && at + 4U <= size; at++) {
            kept = memcmp(bytes + at, "main", 4U) == 0;
        }
    }
    expect(includes, "the text holds the shader", kept, true);
    release(text);
    release(errors);
}

static void compile_zero(struct includes *includes) {
    compile_memory(includes, endif_source, sizeof endif_source);
}

static void text_after_zero(struct includes *includes) {
    compile_memory(includes, junk_source, sizeof junk_source - 1U);
}

struct step {
    const char *name;
    void (*run)(struct includes *includes);
};

static const struct step steps[] = {
    {"backslashes", backslashes},       {"slashes", slashes},
    {"mixed-slashes", mixed_slashes},   {"absolute", absolute},
    {"current-folder", current_folder}, {"missing", missing},
    {"beside-first", beside_first},     {"preprocess-zero", preprocess_zero},
    {"compile-zero", compile_zero},     {"text-after-zero", text_after_zero},
};

// ---- Files ----------------------------------------------------------------------------------

static bool file_path(const struct includes *includes, const struct file *file, wchar_t *path) {
    const int count =
        _snwprintf(path, MAX_PATH, L"%ls\\%ls", includes->folders[file->folder], file->name);
    return (count >= 0 && count < MAX_PATH) != 0;
}

static bool write_file(const wchar_t *path, const char *text) {
    HANDLE file =
        CreateFileW(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0U;
    const bool good = (WriteFile(file, text, (DWORD)strlen(text), &written, NULL) != 0 &&
                       written == strlen(text)) != 0;
    (void)CloseHandle(file);
    return good;
}

// The shader that includes a file by its absolute path, which only the run knows.
static bool absolute_shader(const struct includes *includes, char *text, size_t size) {
    char folder[MAX_PATH];
    if (WideCharToMultiByte(CP_ACP, 0U, includes->folders[FOLDER_ABSOLUTE], -1, folder, MAX_PATH,
                            NULL, NULL) == 0) {
        return false;
    }
    const int count = snprintf(text, size, SHADER("%s\\absolute.hlsli", "ABSOLUTE"), folder);
    return (count >= 0 && (size_t)count < size) != 0;
}

static bool make_files(struct includes *includes) {
    static const wchar_t *const names[FOLDERS] = {L"", L"source", L"current", L"absolute"};
    wchar_t temporary[MAX_PATH];
    wchar_t *root = includes->folders[FOLDER_ROOT];
    const DWORD length = GetTempPathW(MAX_PATH, temporary);
    if (length == 0U || length >= MAX_PATH || GetTempFileNameW(temporary, L"ppi", 0U, root) == 0U ||
        DeleteFileW(root) == 0 || CreateDirectoryW(root, NULL) == 0) {
        return false;
    }
    for (unsigned index = FOLDER_ROOT + 1U; index < FOLDERS; index++) {
        const int count =
            _snwprintf(includes->folders[index], MAX_PATH, L"%ls\\%ls", root, names[index]);
        if (count < 0 || count >= MAX_PATH ||
            CreateDirectoryW(includes->folders[index], NULL) == 0) {
            return false;
        }
    }
    for (unsigned index = 0U; index < FILES; index++) {
        char made[MAX_PATH + 100];
        const char *text = files[index].text;
        if (text == NULL) {
            if (!absolute_shader(includes, made, sizeof made)) {
                return false;
            }
            text = made;
        }
        wchar_t path[MAX_PATH];
        if (!file_path(includes, &files[index], path) || !write_file(path, text)) {
            return false;
        }
    }
    return true;
}

// Removes what make_files made, as far as it came.
static void remove_files(const struct includes *includes) {
    for (unsigned index = 0U; index < FILES; index++) {
        wchar_t path[MAX_PATH];
        if (includes->folders[files[index].folder][0] != L'\0' &&
            file_path(includes, &files[index], path)) {
            (void)DeleteFileW(path);
        }
    }
    // The root comes last, when it is empty.
    for (unsigned index = FOLDERS; index > 0U; index--) {
        if (includes->folders[index - 1U][0] != L'\0') {
            (void)RemoveDirectoryW(includes->folders[index - 1U]);
        }
    }
}

int main(int argc, char **argv) {
    static struct includes includes;
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--wrong-value") == 0) {
            includes.wrong_value = true;
        } else {
            (void)fprintf(stderr, "shader_includes: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    static struct pp_test_run run = {"shader_includes", 0U, false};
    includes.run = &run;
    pp_test_line(&run, "shader_includes: an %s build", PP_TEST_ARCHITECTURE);
    wchar_t before[MAX_PATH];
    const DWORD length = GetCurrentDirectoryW(MAX_PATH, before);
    const bool ready = (length > 0U && length < MAX_PATH && make_files(&includes) &&
                        SetCurrentDirectoryW(includes.folders[FOLDER_CURRENT]) != 0) != 0;
    if (pp_test_check(&run, ready, "the shaders' files could be made")) {
        for (size_t index = 0U; index < sizeof steps / sizeof steps[0]; index++) {
            const unsigned failures = run.failures;
            includes.step = steps[index].name;
            pp_test_line(&run, "shader_includes: %s: running", includes.step);
            steps[index].run(&includes);
            pp_test_line(&run, "shader_includes: %s: %s", includes.step,
                         pp_test_verdict(run.failures == failures));
        }
        (void)SetCurrentDirectoryW(before);
    }
    remove_files(&includes);
    return pp_test_finish(&run, 0);
}
