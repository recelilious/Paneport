// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// game_imports.exe: imports the 20 modules that a game made with GameMaker imports, so that it
// starts only when the loader finds and starts every one of them before main.

#include <stdbool.h>
#include <stddef.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "sections_check.h"
#include "test_output.h"

// One function of each module. Its slot of the import table is filled by the loader.
#define PP_EACH_IMPORT(make)                                                                       \
    make(D3D11CreateDevice, "d3d11.dll") make(ImageNtHeader, "dbghelp.dll")                        \
        make(timeGetTime, "winmm.dll") make(GdiplusStartup, "gdiplus.dll")                         \
            make(InitCommonControlsEx, "comctl32.dll") make(VerQueryValueW, "version.dll")         \
                make(UuidCreate, "rpcrt4.dll") make(MFStartup, "mfplat.dll")                       \
                    make(MFCreateMediaSession, "mf.dll") make(DwmFlush, "dwmapi.dll")              \
                        make(ImmGetContext, "imm32.dll") make(CoInitializeEx, "ole32.dll")         \
                            make(SHGetFolderPathW, "shell32.dll")                                  \
                                make(GetOpenFileNameW, "comdlg32.dll")                             \
                                    make(InternetOpenW, "wininet.dll")                             \
                                        make(WSAStartup, "ws2_32.dll")                             \
                                            make(RegOpenKeyExW, "advapi32.dll")                    \
                                                make(GetTickCount64, "kernel32.dll")               \
                                                    make(MessageBoxW, "user32.dll")                \
                                                        make(CreateFontW, "gdi32.dll")
#define PP_DECLARE(name, module) extern void *const volatile import_##name __asm__("__imp_" #name);
#define PP_ENTRY(name, module) {#name, module, &import_##name},

PP_EACH_IMPORT(PP_DECLARE)

// Wine's loader fills the slot of a function that the module lacks too, with one that fails when it
// is called, so the module is asked as well.
static bool is_bound(void *slot, const char *module_name, const char *name) {
    HMODULE module = GetModuleHandleA(module_name);
    if (slot == NULL || module == NULL) {
        return false;
    }
    return GetProcAddress(module, name) != NULL;
}

int main(void) {
    static const struct {
        const char *name;
        const char *module;
        void *const volatile *slot;
    } k_imports[] = {PP_EACH_IMPORT(PP_ENTRY)};
    struct pp_test_run run = {"game_imports", 0U, false};
    unsigned found = 0;
    for (size_t index = 0; index < sizeof k_imports / sizeof k_imports[0]; index++) {
        const bool bound =
            is_bound(*k_imports[index].slot, k_imports[index].module, k_imports[index].name);
        if (pp_test_check(&run, bound, k_imports[index].name)) {
            found++;
        }
    }
    pp_test_line(&run, "game_imports: %u imports of 20 modules are bound", found);
    pp_sections_check(&run);
    return pp_test_finish(&run, 0);
}
