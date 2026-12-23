// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// modules.exe: whether the system's modules that programs import can be loaded (stage L6). A
// program starts only when every module of its import table loads, and a module of Wine whose
// DllMain needs a Unix library that the runtime lacks refuses to load. The argument names a group
// of modules; the program loads each with LoadLibraryA, keeps it, and prints one line for it.
//
//   unity     what the player of a Unity 2023 game imports, and what it and its Mono load later
//   unreal    what a game of a large C++ engine imports or loads, the Visual C++ and the DirectX
//             modules among them, which Wine brings itself
//   gamemaker what a game of GameMaker with native code imports, and what it loads later
//   launcher  what a launcher with a web view imports or loads
//   unix      the modules of Wine that have a Unix library, whether or not a game asks for them
//
// A module of any other group than unix that does not load fails the run. That group only reports,
// because the runtime leaves some of its libraries out on purpose (docs/design/runtime-ios.md
// section 2).

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "test_output.h"

// A group of modules: its name, whether each of them must load, and the names, ended by NULL.
struct module_group {
    const char *name;
    bool required;
    const char *const *modules;
};

static const char *const k_unity[] = {
    "kernel32.dll",
    "user32.dll",
    "version.dll",
    "ole32.dll",
    "shlwapi.dll",
    "setupapi.dll",
    "advapi32.dll",
    "gdi32.dll",
    "shell32.dll",
    "opengl32.dll",
    "winmm.dll",
    "oleaut32.dll",
    "imm32.dll",
    "winhttp.dll",
    "bcrypt.dll",
    "hid.dll",
    "d3d11.dll",
    "d3d12.dll",
    "dxgi.dll",
    "crypt32.dll",
    "ws2_32.dll",
    "dwmapi.dll",
    "api-ms-win-core-synch-l1-2-0.dll",
    "api-ms-win-core-winrt-l1-1-0.dll",
    "api-ms-win-core-winrt-string-l1-1-0.dll",
    "psapi.dll",
    "mswsock.dll",
    "iphlpapi.dll",
    "xinput1_4.dll",
    "xinput1_3.dll",
    "xinput9_1_0.dll",
    "windows.gaming.input.dll",
    "mfplat.dll",
    "mfreadwrite.dll",
    NULL,
};

static const char *const k_unreal[] = {
    "vcruntime140.dll",
#ifdef __x86_64__
    "vcruntime140_1.dll", // No 32-bit program has it.
#endif
    "msvcp140.dll",
    "concrt140.dll",
    "d3d11.dll",
    "d3d12.dll",
    "dxgi.dll",
    "d3dcompiler_47.dll",
    "d3dcompiler_43.dll",
    "d3dx11_43.dll",
    "d3d9.dll",
    "d3dx9_43.dll",
    "opengl32.dll",
    "vulkan-1.dll",
    "xinput1_3.dll",
    "dinput8.dll",
    "xaudio2_9.dll",
    "xaudio2_7.dll",
    "x3daudio1_7.dll",
    "xapofx1_5.dll",
    "dsound.dll",
    "mmdevapi.dll",
    "avrt.dll",
    "mf.dll",
    "mfplat.dll",
    "mfplay.dll",
    "mfreadwrite.dll",
    "propsys.dll",
    "dbghelp.dll",
    "powrprof.dll",
    "wtsapi32.dll",
    "netapi32.dll",
    "secur32.dll",
    "rpcrt4.dll",
    "wldap32.dll",
    "winhttp.dll",
    "wininet.dll",
    "crypt32.dll",
    "wintrust.dll",
    "normaliz.dll",
    "shcore.dll",
    "cfgmgr32.dll",
    "dwrite.dll",
    "rstrtmgr.dll",
    NULL,
};

// Such a game also looks for openal32.dll, which is no module of Windows but comes with an
// installer of its own, so the list leaves it out.
static const char *const k_gamemaker[] = {
    "wininet.dll",
    "d3d11.dll",
    "dbghelp.dll",
    "winmm.dll",
    "ws2_32.dll",
    "gdiplus.dll",
    "comctl32.dll",
    "version.dll",
    "rpcrt4.dll",
    "mf.dll",
    "mfplat.dll",
    "kernel32.dll",
    "user32.dll",
    "gdi32.dll",
    "comdlg32.dll",
    "advapi32.dll",
    "shell32.dll",
    "ole32.dll",
    "dwmapi.dll",
    "imm32.dll",
    // By name, while it runs.
    "xinput1_4.dll",
    "xinput1_3.dll",
    "dinput8.dll",
    NULL,
};

static const char *const k_launcher[] = {
    "winhttp.dll",
    "wininet.dll",
    "urlmon.dll",
    "dnsapi.dll",
    "iphlpapi.dll",
    "dhcpcsvc.dll",
    "netapi32.dll",
    "rasapi32.dll",
    "sensapi.dll",
    "secur32.dll",
    "ncrypt.dll",
    "crypt32.dll",
    "cryptnet.dll",
    "cryptui.dll",
    "wintrust.dll",
    "credui.dll",
    "dwrite.dll",
    "d2d1.dll",
    "windowscodecs.dll",
    "gdiplus.dll",
    "usp10.dll",
    "msimg32.dll",
    "d3d9.dll",
    "d3d11.dll",
    "d3d12.dll",
    "dxva2.dll",
    "dcomp.dll",
    "mf.dll",
    "mfplat.dll",
    "evr.dll",
    "comctl32.dll",
    "comdlg32.dll",
    "winspool.drv",
    "uxtheme.dll",
    "dwmapi.dll",
    "oleacc.dll",
    "uiautomationcore.dll",
    "wtsapi32.dll",
    "userenv.dll",
    "powrprof.dll",
    "pdh.dll",
    "wevtapi.dll",
    "msi.dll",
    "riched20.dll",
    NULL,
};

static const char *const k_unix[] = {
    "avicap32.dll", "capi2032.dll", "crypt32.dll",  "ctapi32.dll",       "dnsapi.dll",
    "dwrite.dll",   "kerberos.dll", "localspl.dll", "msv1_0.dll",        "netapi32.dll",
    "odbc32.dll",   "opencl.dll",   "opengl32.dll", "qcap.dll",          "secur32.dll",
    "win32u.dll",   "wined3d.dll",  "winedmo.dll",  "winegstreamer.dll", "winevulkan.dll",
    "winscard.dll", "winspool.drv", "wpcap.dll",    "ws2_32.dll",        NULL,
};

static const struct module_group k_groups[] = {
    {"unity", true, k_unity},       {"unreal", true, k_unreal}, {"gamemaker", true, k_gamemaker},
    {"launcher", true, k_launcher}, {"unix", false, k_unix},
};

// The group of this name, or NULL.
static const struct module_group *group_named(const char *name) {
    for (size_t index = 0; index < sizeof k_groups / sizeof k_groups[0]; index++) {
        if (strcmp(k_groups[index].name, name) == 0) {
            return &k_groups[index];
        }
    }
    return NULL;
}

// Loads the modules of a group one after another and keeps them, as a program that imports them
// does, so that the harness's figures of the code pool count all of them at once.
static void load_group(struct pp_test_run *run, const struct module_group *group) {
    unsigned loaded = 0;
    unsigned count = 0;
    for (const char *const *module = group->modules; *module != NULL; module++) {
        count++;
        if (LoadLibraryA(*module) != NULL) {
            loaded++;
            pp_test_line(run, "%s: %s: loaded", group->name, *module);
        } else {
            pp_test_line(run, "%s: %s: not loaded, error %lu", group->name, *module,
                         GetLastError());
        }
    }
    pp_test_line(run, "%s: %u of %u modules loaded", group->name, loaded, count);
    if (group->required) {
        (void)pp_test_check(run, loaded == count, "modules: a module that programs import");
    }
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"modules", 0U, false};
    pp_test_line(&run, "modules: an %s build", PP_TEST_ARCHITECTURE);
    const struct module_group *group = argc == 2 ? group_named(argv[1]) : NULL;
    if (group == NULL) {
        (void)pp_test_check(&run, false, "modules: the argument names no group");
    } else {
        load_group(&run, group);
    }
    return pp_test_finish(&run, 0);
}
