// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// game_imports.exe: imports the 20 modules that a game made with GameMaker imports, so that it
// starts only when the loader finds and starts every one of them before main.

#include <stdbool.h>
#include <stddef.h>

#include "sections_check.h"
#include "test_output.h"

// Each names the slot of the import table that the loader fills with a function's address.
#define PP_EACH_IMPORT(make)                                                                       \
    make(D3D11CreateDevice) make(ImageNtHeader) make(timeGetTime) make(GdiplusStartup)             \
        make(InitCommonControlsEx) make(VerQueryValueW) make(UuidCreate) make(MFStartup)           \
            make(MFCreateMediaSession) make(DwmFlush) make(ImmGetContext) make(CoInitializeEx)     \
                make(SHGetFolderPathW) make(GetOpenFileNameW) make(InternetOpenW) make(WSAStartup) \
                    make(RegOpenKeyExW) make(GetTickCount64) make(MessageBoxW) make(CreateFontW)
#define PP_DECLARE(name) extern void *const volatile import_##name __asm__("__imp_" #name);
#define PP_ENTRY(name) {#name, &import_##name},

PP_EACH_IMPORT(PP_DECLARE)

int main(void) {
    static const struct {
        const char *name;
        void *const volatile *slot;
    } k_imports[] = {PP_EACH_IMPORT(PP_ENTRY)};
    struct pp_test_run run = {"game_imports", 0U, false};
    unsigned found = 0;
    for (size_t index = 0; index < sizeof k_imports / sizeof k_imports[0]; index++) {
        if (pp_test_check(&run, *k_imports[index].slot != NULL, k_imports[index].name)) {
            found++;
        }
    }
    pp_test_line(&run, "game_imports: %u imports of 20 modules are bound", found);
    pp_sections_check(&run);
    return pp_test_finish(&run, 0);
}
