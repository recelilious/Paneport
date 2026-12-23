// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// direct_input.exe, the test program of the gamepads of DirectInput (docs/design/input.md section
// 5): it finds them as a game does, prints one line for each that comes, goes or changes its state,
// so that the harness can play its script of gamepad states and compare, and counts them as a game
// does that reads XInput too. The lines about a gamepad start with "input: ", as those of
// input.exe do.
//
// The arguments:
//
//   --old            uses dinput.dll with version 7 and its ANSI interfaces, where the default is
//                    dinput8.dll with its Unicode ones
//   --xinput-first   asks XInput until it shows a gamepad in slot 0, and lists the devices of WMI,
//                    before it asks for DirectInput; the default asks DirectInput first and loads
//                    XInput when DirectInput has shown the first gamepad
//   --joy            uses joyGetPosEx of winmm.dll alone
//   --by WAY         how a game finds out that XInput serves a gamepad of DirectInput too: wmi,
//                    setup, raw, path or ids; the default is wmi. With it the program counts and
//                    describes nothing
//   --seconds N      ends after N seconds, from 1 to 3600; the default is 60
//
// The program also ends when the file C:\paneport-tests\input-done exists. It then prints the
// result line and exits with 0, or with 1 when a check failed. An unknown argument exits with 2.
//
// Each gamepad has four device objects: one is asked for its state, one has a range, a dead zone
// and a saturation of its own, one has an event and a buffer, and one a buffer that is too small.
// The events of the third must lead to the state that the first one gives before the program prints
// it. A gamepad that leaves keeps its objects, which must find it again when it comes back.
//
// The gamepads that a game counts are those of XInput and those of DirectInput that XInput does not
// serve. Each way of telling them apart is one that programs use, and stands on its own:
//
//   wmi     "IG_" in the device IDs of WMI, with the vendor and the product, as "XInput and
//           DirectInput" of Microsoft's documentation has it
//   setup   the same in the paths that SetupDi lists for the HID class
//   raw     the same in the names of the raw input devices
//   path    "ig_" in the path that DirectInput gives for the device (DIPROP_GUIDANDPATH)
//   ids     the vendor and the product of the device (DIPROP_VIDPID), against the known ones
//
// With each count the program prints how many gamepads the lists of the first three ways name,
// which are as many as there are.
//
// For the first gamepad the program also prints the names and properties listed here: the instance
// GUID, the product name and the instance name of DirectInput, the device ID, name and caption of
// WMI, the path and the registry properties of SetupDi, the name, version and usage of raw input,
// and the path and the IDs of the device. The expected output holds that these come from the slot
// alone, with no serial number and no address.

#define COBJMACROS
#define INITGUID
#define DIRECTINPUT_VERSION 0x0800

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include <windows.h>

#include <dinput.h>
#include <mmsystem.h>
#include <setupapi.h>
#include <wbemidl.h>

#include "test_output.h"

// As many gamepads as the host has slots.
#define PADS 4U
#define BUTTONS 10U
// The format asks for two buttons and a hat more than a gamepad has, as DirectInput's own does.
#define FORMAT_BUTTONS 12U
#define FORMAT_HATS 2U
#define FORMAT_OBJECTS (5U + FORMAT_HATS + FORMAT_BUTTONS)
#define HAT_CENTERED 0xffffffffU

// The size of the buffer that holds every event, and of the one that is too small for them.
#define BUFFER_EVENTS 64U
#define SMALL_BUFFER 4U

// How often the main thread reads the gamepads, looks for new ones and looks at the file that ends
// the program, in milliseconds.
#define POLL_MILLISECONDS 2U
#define SEARCH_MILLISECONDS 50U
#define DONE_MILLISECONDS 20U
// How long the program waits for an event or for another thread, in milliseconds.
#define WAIT_MILLISECONDS 2000U

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U

#define PATH_CHARS 260U

// The vendor and the product of the Xbox 360 Controller, as guidProduct and DIPROP_VIDPID have
// them.
#define XBOX_360_CONTROLLER 0x028e045eU
#define LINE_CHARS 128U

// DIERR_INPUTLOST and DIERR_NOTACQUIRED. The header builds them from numbers with a suffix that the
// rules of clang-tidy refuse, at a place that no comment can excuse.
#define INPUT_LOST ((HRESULT)0x8007001eU)
#define NOT_ACQUIRED ((HRESULT)0x8007000cU)

// dwDevType of DirectInput 7 and earlier, which the header hides from version 8.
#define OLD_TYPE_JOYSTICK 4U

enum way { BY_WMI, BY_SETUP, BY_RAW_INPUT, BY_PATH, BY_IDS, WAYS };

static const char *const s_way_names[WAYS] = {"wmi", "setup", "raw", "path", "ids"};

struct options {
    unsigned seconds;
    enum way way;
    bool old;
    bool xinput_first;
    bool joy;
    // Counts by the way alone.
    bool count_only;
};

// What the program asks DirectInput for.
struct pad_state {
    LONG x;
    LONG y;
    LONG z;
    LONG rx;
    LONG ry;
    DWORD hats[FORMAT_HATS];
    BYTE buttons[FORMAT_BUTTONS];
};

enum device_kind { STATE_DEVICE, SCALED_DEVICE, BUFFERED_DEVICE, SMALL_DEVICE, DEVICE_KINDS };

struct pad {
    GUID instance;
    GUID product;
    IDirectInputDevice8W *devices[DEVICE_KINDS];
    HANDLE event;
    bool here;
    struct pad_state last;
    LONG last_scaled;
    // What the events of the buffered device add up to.
    struct pad_state events;
};

// The devices of one enumeration.
struct device_list {
    unsigned count;
    GUID instances[PADS + 1U];
    GUID products[PADS + 1U];
    DWORD types[PADS + 1U];
};

// XInput's state, as in input.c. Only the program's count uses it.
struct xinput_state {
    DWORD packet;
    BYTE gamepad[12];
};

typedef DWORD(WINAPI *xinput_get_state_function)(DWORD slot, struct xinput_state *state);

struct program {
    struct pp_test_run *run;
    bool old;
    enum way way;
    IDirectInput8W *direct_input;
    xinput_get_state_function get_state;
    unsigned pad_count;
    struct pad pads[PADS];
    bool described;
    bool loss_checked;
    bool overflow_checked;
    // Set by the first failure of a check that every look repeats, so that it prints once.
    bool list_failed;
    bool events_failed;
    bool hat_failed;
};

static const struct pad_state s_rest = {
    .x = 32768,
    .y = 32767,
    .z = 32768,
    .rx = 32768,
    .ry = 32767,
    .hats = {HAT_CENTERED, HAT_CENTERED},
};

static const char *yes(bool answer) { return answer ? "yes" : "no"; }

static void check_once(struct program *program, bool *failed, bool passed, const char *what) {
    if (!passed && !*failed) {
        *failed = true;
        (void)pp_test_check(program->run, false, what);
    }
}

// Checks that a call gave the wanted code, and prints the one that it gave otherwise.
static void check_code(struct program *program, HRESULT got, HRESULT want, const char *what) {
    if (got != want) {
        pp_test_line(program->run, "%s: got 0x%08lx, not 0x%08lx", what, (unsigned long)got,
                     (unsigned long)want);
    }
    (void)pp_test_check(program->run, got == want, what);
}

// The function of a library, which stays loaded.
static void (*library_function(const char *library, const char *name))(void) {
    HMODULE module = LoadLibraryA(library);
    return module == NULL ? NULL : (void (*)(void))GetProcAddress(module, name);
}

// ---- Arguments ----------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "direct_input: %s: %s\n", problem, argument);
    return false;
}

static bool parse_way(const char *name, enum way *way) {
    for (unsigned index = 0U; index < WAYS; index++) {
        if (strcmp(name, s_way_names[index]) == 0) {
            *way = (enum way)index;
            return true;
        }
    }
    return bad_argument("not a way", name);
}

static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--old") == 0) {
            options->old = true;
        } else if (strcmp(argument, "--xinput-first") == 0) {
            options->xinput_first = true;
        } else if (strcmp(argument, "--joy") == 0) {
            options->joy = true;
        } else if (strcmp(argument, "--by") == 0 && index + 1 < argc) {
            index++;
            if (!parse_way(argv[index], &options->way)) {
                return false;
            }
            options->count_only = true;
        } else if (strcmp(argument, "--seconds") == 0 && index + 1 < argc) {
            index++;
            char *end = NULL;
            const unsigned long seconds = strtoul(argv[index], &end, 10);
            if (end == argv[index] || *end != '\0' || seconds < 1UL || seconds > MAX_SECONDS) {
                return bad_argument("not a number from 1 to 3600", argv[index]);
            }
            options->seconds = (unsigned)seconds;
        } else {
            return bad_argument("unknown argument", argument);
        }
    }
    return true;
}

// ---- The interfaces -----------------------------------------------------------------------------
//
// The ANSI and the Unicode interfaces, and those of versions 7 and 8, have the methods that the
// program calls at the same places with the same arguments. Only the structures with text differ,
// so the program holds the old ones by the types of the new ones and reads such a structure by the
// form that it has. The fields before the text are the same in both.

static HRESULT create_direct_input(bool old, DWORD version, REFIID iid, void **out) {
    if (!old) {
        HRESULT(WINAPI * create)(HINSTANCE, DWORD, REFIID, void **, IUnknown *) = NULL;
        *(void (**)(void))(void *)&create = library_function("dinput8.dll", "DirectInput8Create");
        return create == NULL ? E_FAIL : create(GetModuleHandleW(NULL), version, iid, out, NULL);
    }
    HRESULT(WINAPI * create_old)(HINSTANCE, DWORD, REFIID, void **, IUnknown *) = NULL;
    *(void (**)(void))(void *)&create_old = library_function("dinput.dll", "DirectInputCreateEx");
    return create_old == NULL ? E_FAIL
                              : create_old(GetModuleHandleW(NULL), version, iid, out, NULL);
}

static BOOL CALLBACK list_device(const DIDEVICEINSTANCEW *instance, void *context) {
    struct device_list *list = context;
    if (list->count < sizeof list->instances / sizeof list->instances[0]) {
        list->instances[list->count] = instance->guidInstance;
        list->products[list->count] = instance->guidProduct;
        list->types[list->count] = instance->dwDevType;
        list->count++;
    }
    return DIENUM_CONTINUE;
}

static HRESULT enumerate(IDirectInput8W *direct_input, DWORD type, DWORD flags,
                         struct device_list *list) {
    memset(list, 0, sizeof *list);
    return IDirectInput8_EnumDevices(direct_input, type, list_device, list, flags);
}

// ---- What XInput serves too ---------------------------------------------------------------------

struct wmi {
    IWbemLocator *locator;
    IWbemServices *services;
    IEnumWbemClassObject *entities;
};

static DWORD hex_after(const WCHAR *text, const WCHAR *name) {
    const WCHAR *found = wcsstr(text, name);
    return found == NULL ? 0U : (DWORD)wcstoul(found + wcslen(name), NULL, 16);
}

static HRESULT create_locator(IWbemLocator **locator) {
    HRESULT(WINAPI * create)(REFCLSID, IUnknown *, DWORD, REFIID, void **) = NULL;
    *(void (**)(void))(void *)&create = library_function("ole32.dll", "CoCreateInstance");
    return create == NULL ? E_FAIL
                          : create(&CLSID_WbemLocator, NULL, CLSCTX_INPROC_SERVER,
                                   &IID_IWbemLocator, (void **)locator);
}

static HRESULT open_wmi(struct wmi *wmi) {
    HRESULT(WINAPI * set_blanket)
    (IUnknown *, DWORD, DWORD, OLECHAR *, DWORD, DWORD, void *, DWORD) = NULL;
    BSTR(WINAPI * allocate)(const OLECHAR *) = NULL;
    void(WINAPI * release)(BSTR) = NULL;
    *(void (**)(void))(void *)&set_blanket = library_function("ole32.dll", "CoSetProxyBlanket");
    *(void (**)(void))(void *)&allocate = library_function("oleaut32.dll", "SysAllocString");
    *(void (**)(void))(void *)&release = library_function("oleaut32.dll", "SysFreeString");
    if (set_blanket == NULL || allocate == NULL || release == NULL) {
        return E_FAIL;
    }
    BSTR space = allocate(L"\\\\.\\root\\cimv2");
    BSTR class_name = allocate(L"Win32_PNPEntity");
    HRESULT status = create_locator(&wmi->locator);
    if (SUCCEEDED(status)) {
        status = IWbemLocator_ConnectServer(wmi->locator, space, NULL, NULL, NULL, 0, NULL, NULL,
                                            &wmi->services);
    }
    if (SUCCEEDED(status)) {
        status = set_blanket((IUnknown *)wmi->services, RPC_C_AUTHN_WINNT, RPC_C_AUTHZ_NONE, NULL,
                             RPC_C_AUTHN_LEVEL_CALL, RPC_C_IMP_LEVEL_IMPERSONATE, NULL, EOAC_NONE);
    }
    if (SUCCEEDED(status)) {
        status =
            IWbemServices_CreateInstanceEnum(wmi->services, class_name, 0, NULL, &wmi->entities);
    }
    release(space);
    release(class_name);
    return status;
}

static void close_wmi(struct wmi *wmi) {
    if (wmi->entities != NULL) {
        (void)IEnumWbemClassObject_Release(wmi->entities);
    }
    if (wmi->services != NULL) {
        (void)IWbemServices_Release(wmi->services);
    }
    if (wmi->locator != NULL) {
        (void)IWbemLocator_Release(wmi->locator);
    }
}

// The text of a property of a WMI object, cut to the size of out. The strings are few and the
// program is short, so they stay.
static bool wmi_text(IWbemClassObject *entity, const WCHAR *name, WCHAR *out, size_t size) {
    VARIANT value = {0};
    out[0] = L'\0';
    if (FAILED(IWbemClassObject_Get(entity, name, 0, &value, NULL, NULL)) ||
        V_VT(&value) != VT_BSTR || V_BSTR(&value) == NULL) {
        return false;
    }
    (void)wcsncpy(out, V_BSTR(&value), size - 1U);
    out[size - 1U] = L'\0';
    return true;
}

// Whether a name marks a gamepad that XInput serves, of this product.
static bool is_marked(const WCHAR *name, DWORD product) {
    if (wcsstr(name, L"IG_") == NULL) {
        return false;
    }
    return (DWORD)MAKELONG(hex_after(name, L"VID_"), hex_after(name, L"PID_")) == product;
}

// How many devices of WMI have the mark and the product, which Microsoft's sample looks for. With
// say it also prints the texts of the first.
static unsigned wmi_count(struct program *program, DWORD product, bool say) {
    struct wmi wmi = {NULL, NULL, NULL};
    unsigned found = 0U;
    // Wine fails the query when there is no device at all, which here says the same as an empty
    // list.
    const bool opened = SUCCEEDED(open_wmi(&wmi));
    while (opened) {
        IWbemClassObject *entity = NULL;
        ULONG count = 0U;
        WCHAR id[PATH_CHARS];
        if (FAILED(IEnumWbemClassObject_Next(wmi.entities, WBEM_INFINITE, 1U, &entity, &count)) ||
            count == 0U || entity == NULL) {
            break;
        }
        const bool marked =
            (wmi_text(entity, L"DeviceID", id, PATH_CHARS) && is_marked(id, product)) != 0;
        found += marked ? 1U : 0U;
        if (marked && say && found == 1U) {
            WCHAR name[PATH_CHARS];
            WCHAR caption[PATH_CHARS];
            (void)wmi_text(entity, L"Name", name, PATH_CHARS);
            (void)wmi_text(entity, L"Caption", caption, PATH_CHARS);
            pp_test_line(program->run, "WMI: \"%ls\", name \"%ls\", caption \"%ls\"", id, name,
                         caption);
        }
        (void)IWbemClassObject_Release(entity);
    }
    close_wmi(&wmi);
    return found;
}

// How many game controllers of the product raw input lists whose names have the mark.
static unsigned raw_input_count(struct program *program, DWORD product, bool say) {
    RAWINPUTDEVICELIST devices[64];
    UINT count = sizeof devices / sizeof devices[0];
    const UINT got = GetRawInputDeviceList(devices, &count, sizeof devices[0]);
    unsigned found = 0U;
    if (got == (UINT)-1) {
        return 0U;
    }
    for (UINT index = 0U; index < got; index++) {
        WCHAR name[PATH_CHARS] = L"";
        RID_DEVICE_INFO info = {.cbSize = sizeof info};
        UINT name_size = PATH_CHARS;
        UINT info_size = sizeof info;
        if (GetRawInputDeviceInfoW(devices[index].hDevice, RIDI_DEVICENAME, name, &name_size) ==
                (UINT)-1 ||
            GetRawInputDeviceInfoW(devices[index].hDevice, RIDI_DEVICEINFO, &info, &info_size) ==
                (UINT)-1) {
            continue;
        }
        if (devices[index].dwType != RIM_TYPEHID || !is_marked(name, product) ||
            (DWORD)MAKELONG(info.hid.dwVendorId, info.hid.dwProductId) != product) {
            continue;
        }
        found++;
        if (say && found == 1U) {
            pp_test_line(program->run, "raw input: \"%ls\", version %lu, usage %x:%x", name,
                         info.hid.dwVersionNumber, info.hid.usUsagePage, info.hid.usUsage);
        }
    }
    return found;
}

struct setup_functions {
    HDEVINFO(WINAPI *get)(const GUID *, PCWSTR, HWND, DWORD);
    BOOL(WINAPI *next)(HDEVINFO, PSP_DEVINFO_DATA, const GUID *, DWORD, PSP_DEVICE_INTERFACE_DATA);
    BOOL(WINAPI *detail)(HDEVINFO, PSP_DEVICE_INTERFACE_DATA, PSP_DEVICE_INTERFACE_DETAIL_DATA_W,
                         DWORD, PDWORD, PSP_DEVINFO_DATA);
    BOOL(WINAPI *property)(HDEVINFO, PSP_DEVINFO_DATA, DWORD, PDWORD, PBYTE, DWORD, PDWORD);
    BOOL(WINAPI *destroy)(HDEVINFO);
};

static bool load_setup(struct setup_functions *functions) {
    *(void (**)(void))(void *)&functions->get =
        library_function("setupapi.dll", "SetupDiGetClassDevsW");
    *(void (**)(void))(void *)&functions->next =
        library_function("setupapi.dll", "SetupDiEnumDeviceInterfaces");
    *(void (**)(void))(void *)&functions->detail =
        library_function("setupapi.dll", "SetupDiGetDeviceInterfaceDetailW");
    *(void (**)(void))(void *)&functions->property =
        library_function("setupapi.dll", "SetupDiGetDeviceRegistryPropertyW");
    *(void (**)(void))(void *)&functions->destroy =
        library_function("setupapi.dll", "SetupDiDestroyDeviceInfoList");
    return (functions->get != NULL && functions->next != NULL && functions->detail != NULL &&
            functions->property != NULL && functions->destroy != NULL) != 0;
}

// Prints every registry property that the device has, the serial number and the address of a real
// one being among those that could be there.
static void say_setup_properties(struct program *program, const struct setup_functions *functions,
                                 HDEVINFO set, SP_DEVINFO_DATA *device) {
    for (DWORD property = 0U; property < SPDRP_MAXIMUM_PROPERTY; property++) {
        WCHAR text[PATH_CHARS] = L"";
        DWORD type = REG_NONE;
        DWORD size = 0U;
        if (functions->property(set, device, property, &type, (BYTE *)text,
                                sizeof text - sizeof(WCHAR), &size) == FALSE) {
            continue;
        }
        if (type == REG_SZ || type == REG_MULTI_SZ) {
            pp_test_line(program->run, "SetupDi property %lu: \"%ls\"", property, text);
        } else {
            pp_test_line(program->run, "SetupDi property %lu: type %lu, %lu bytes", property, type,
                         size);
        }
    }
}

// How many interfaces of the HID class SetupDi lists that have the mark and the product.
static unsigned setup_count(struct program *program, DWORD product, bool say) {
    static const GUID hid = {
        0x4d1e55b2U,
        0xf16fU,
        0x11cfU,
        {0x88U, 0xcbU, 0x00U, 0x11U, 0x11U, 0x00U, 0x00U, 0x30U},
    };
    struct setup_functions functions = {NULL, NULL, NULL, NULL, NULL};
    const bool loaded = load_setup(&functions);
    (void)pp_test_check(program->run, loaded, "setupapi.dll has its functions");
    if (!loaded) {
        return 0U;
    }
    HDEVINFO set = functions.get(&hid, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (set == INVALID_HANDLE_VALUE) {
        return 0U;
    }
    unsigned found = 0U;
    SP_DEVICE_INTERFACE_DATA interface_data = {.cbSize = sizeof interface_data};
    for (DWORD index = 0U; functions.next(set, NULL, &hid, index, &interface_data) != FALSE;
         index++) {
        union {
            SP_DEVICE_INTERFACE_DETAIL_DATA_W data;
            BYTE bytes[sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W) + (PATH_CHARS * sizeof(WCHAR))];
        } buffer = {.data = {.cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W)}};
        SP_DEVINFO_DATA device = {.cbSize = sizeof device};
        if (functions.detail(set, &interface_data, &buffer.data, sizeof buffer, NULL, &device) ==
            FALSE) {
            continue;
        }
        (void)_wcsupr(buffer.data.DevicePath);
        const bool marked = is_marked(buffer.data.DevicePath, product);
        found += marked ? 1U : 0U;
        if (marked && say && found == 1U) {
            pp_test_line(program->run, "SetupDi: \"%ls\"", buffer.data.DevicePath);
            say_setup_properties(program, &functions, set, &device);
        }
    }
    (void)functions.destroy(set);
    return found;
}

static HRESULT create_device(const struct program *program, const GUID *guid,
                             IDirectInputDevice8W **out);

// Whether the path that DirectInput gives for the device has the mark.
static bool path_has(struct program *program, const GUID *instance, bool say) {
    IDirectInputDevice8W *device = NULL;
    DIPROPGUIDANDPATH path = {
        .diph = {.dwSize = sizeof path, .dwHeaderSize = sizeof path.diph, .dwHow = DIPH_DEVICE},
    };
    if (FAILED(create_device(program, instance, &device)) || device == NULL) {
        return false;
    }
    if (FAILED(IDirectInputDevice8_GetProperty(device, DIPROP_GUIDANDPATH, &path.diph))) {
        path.wszPath[0] = L'\0';
    }
    (void)IDirectInputDevice8_Release(device);
    if (say) {
        HANDLE file = CreateFileW(path.wszPath, 0U, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL,
                                  OPEN_EXISTING, 0U, NULL);
        pp_test_line(program->run, "path: \"%ls\", which %s", path.wszPath,
                     file == INVALID_HANDLE_VALUE ? "does not open" : "opens");
        if (file != INVALID_HANDLE_VALUE) {
            (void)CloseHandle(file);
        }
    }
    (void)_wcsupr(path.wszPath);
    return wcsstr(path.wszPath, L"IG_") != NULL;
}

// Whether the device has the vendor and the product of the Xbox 360 Controller, which a program
// that goes by a list of known devices has in it.
static bool ids_have(struct program *program, const GUID *instance, bool say) {
    IDirectInputDevice8W *device = NULL;
    DIPROPDWORD ids = {
        .diph = {.dwSize = sizeof ids, .dwHeaderSize = sizeof ids.diph, .dwHow = DIPH_DEVICE},
    };
    if (FAILED(create_device(program, instance, &device)) || device == NULL) {
        return false;
    }
    if (FAILED(IDirectInputDevice8_GetProperty(device, DIPROP_VIDPID, &ids.diph))) {
        ids.dwData = 0U;
    }
    (void)IDirectInputDevice8_Release(device);
    if (say) {
        pp_test_line(program->run, "IDs: %04x:%04x", LOWORD(ids.dwData), HIWORD(ids.dwData));
    }
    return ids.dwData == XBOX_360_CONTROLLER;
}

// Whether a game finds out by its way that XInput serves the device too.
static bool is_of_xinput(struct program *program, enum way way, const GUID *instance,
                         const GUID *product, bool say) {
    switch (way) {
    case BY_WMI:
        return wmi_count(program, product->Data1, say) > 0U;
    case BY_SETUP:
        return setup_count(program, product->Data1, say) > 0U;
    case BY_RAW_INPUT:
        return raw_input_count(program, product->Data1, say) > 0U;
    case BY_PATH:
        return path_has(program, instance, say);
    case BY_IDS:
        return ids_have(program, instance, say);
    case WAYS:
        break;
    }
    return false;
}

static bool load_xinput(struct program *program) {
    if (program->get_state == NULL) {
        *(void (**)(void))(void *)&program->get_state =
            library_function("xinput1_4.dll", "XInputGetState");
    }
    return pp_test_check(program->run, program->get_state != NULL,
                         "xinput1_4.dll has XInputGetState");
}

// How many gamepads a game counts that takes those of XInput, and of DirectInput the others.
static unsigned count_pads(struct program *program) {
    struct device_list list;
    unsigned count = 0U;
    unsigned served = 0U;
    if (!load_xinput(program)) {
        return 0U;
    }
    (void)enumerate(program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_ATTACHEDONLY, &list);
    for (unsigned index = 0U; index < list.count; index++) {
        if (!is_of_xinput(program, program->way, &list.instances[index], &list.products[index],
                          false)) {
            count++;
        }
    }
    for (DWORD slot = 0U; slot < PADS; slot++) {
        struct xinput_state state = {0};
        if (program->get_state(slot, &state) == ERROR_SUCCESS) {
            served++;
        }
    }
    check_once(program, &program->list_failed, list.count == served,
               "DirectInput lists as many gamepads as XInput");
    return count + served;
}

// Prints how many gamepads the lists of the devices name. All slots have one product, so a list
// that left one out would still tell a game what it asks for.
static void say_lists(struct program *program) {
    const unsigned by_wmi = wmi_count(program, XBOX_360_CONTROLLER, false);
    const unsigned by_setup = setup_count(program, XBOX_360_CONTROLLER, false);
    const unsigned by_raw_input = raw_input_count(program, XBOX_360_CONTROLLER, false);
    pp_test_line(program->run, "the lists name gamepads: wmi %u, setup %u, raw %u", by_wmi,
                 by_setup, by_raw_input);
}

static void say_count(struct program *program) {
    say_lists(program);
    pp_test_line(program->run, "input: a game counts %u gamepads", count_pads(program));
}

// Prints what every way finds of a gamepad.
static void say_identity(struct program *program, const struct pad *pad) {
    char tail[17] = "";
    for (size_t index = 0U; index < 8U; index++) {
        (void)snprintf(tail + (2U * index), 3U, "%02x", pad->instance.Data4[index]);
    }
    pp_test_line(program->run, "instance: %08lx-%04x-%04x-%.4s-%s", pad->instance.Data1,
                 pad->instance.Data2, pad->instance.Data3, tail, tail + 4);
    for (unsigned way = 0U; way < WAYS; way++) {
        const bool found =
            is_of_xinput(program, (enum way)way, &pad->instance, &pad->product, true);
        pp_test_line(program->run, "by %s XInput serves it: %s", s_way_names[way], yes(found));
    }
}

// ---- The devices --------------------------------------------------------------------------------

static HRESULT set_format(IDirectInputDevice8W *device) {
    DIOBJECTDATAFORMAT objects[FORMAT_OBJECTS] = {
        {&GUID_XAxis, offsetof(struct pad_state, x), DIDFT_AXIS | DIDFT_ANYINSTANCE, 0U},
        {&GUID_YAxis, offsetof(struct pad_state, y), DIDFT_AXIS | DIDFT_ANYINSTANCE, 0U},
        {&GUID_ZAxis, offsetof(struct pad_state, z), DIDFT_AXIS | DIDFT_ANYINSTANCE, 0U},
        {&GUID_RxAxis, offsetof(struct pad_state, rx), DIDFT_AXIS | DIDFT_ANYINSTANCE, 0U},
        {&GUID_RyAxis, offsetof(struct pad_state, ry), DIDFT_AXIS | DIDFT_ANYINSTANCE, 0U},
    };
    unsigned count = 5U;
    for (unsigned hat = 0U; hat < FORMAT_HATS; hat++) {
        objects[count] = (DIOBJECTDATAFORMAT){
            &GUID_POV,
            (DWORD)(offsetof(struct pad_state, hats) + (hat * sizeof(DWORD))),
            0x80000000U | DIDFT_POV | DIDFT_ANYINSTANCE,
            0U,
        };
        count++;
    }
    for (unsigned button = 0U; button < FORMAT_BUTTONS; button++) {
        objects[count] = (DIOBJECTDATAFORMAT){
            NULL,
            (DWORD)(offsetof(struct pad_state, buttons) + button),
            0x80000000U | DIDFT_BUTTON | DIDFT_ANYINSTANCE,
            0U,
        };
        count++;
    }
    const DIDATAFORMAT format = {
        .dwSize = sizeof format,
        .dwObjSize = sizeof objects[0],
        .dwFlags = DIDF_ABSAXIS,
        .dwDataSize = sizeof(struct pad_state),
        .dwNumObjs = count,
        .rgodf = objects,
    };
    return IDirectInputDevice8_SetDataFormat(device, &format);
}

static HRESULT set_number(IDirectInputDevice8W *device, REFGUID property, DWORD value) {
    const DIPROPDWORD header = {
        .diph = {.dwSize = sizeof header, .dwHeaderSize = sizeof header.diph, .dwHow = DIPH_DEVICE},
        .dwData = value,
    };
    return IDirectInputDevice8_SetProperty(device, property, &header.diph);
}

static HRESULT set_scale(IDirectInputDevice8W *device) {
    const DIPROPRANGE range = {
        .diph = {.dwSize = sizeof range, .dwHeaderSize = sizeof range.diph, .dwHow = DIPH_DEVICE},
        .lMin = -1000,
        .lMax = 1000,
    };
    HRESULT status = IDirectInputDevice8_SetProperty(device, DIPROP_RANGE, &range.diph);
    if (SUCCEEDED(status)) {
        status = set_number(device, DIPROP_DEADZONE, 2000U);
    }
    if (SUCCEEDED(status)) {
        status = set_number(device, DIPROP_SATURATION, 8000U);
    }
    return status;
}

// Creates a device by a GUID and asks it for the interface that has every method in use here.
static HRESULT create_device(const struct program *program, const GUID *guid,
                             IDirectInputDevice8W **out) {
    IDirectInputDevice8W *first = NULL;
    HRESULT status = IDirectInput8_CreateDevice(program->direct_input, guid, &first, NULL);
    if (FAILED(status) || first == NULL) {
        return status;
    }
    status = IDirectInputDevice8_QueryInterface(
        first, program->old ? &IID_IDirectInputDevice7A : &IID_IDirectInputDevice8W, (void **)out);
    (void)IDirectInputDevice8_Release(first);
    return status;
}

static HRESULT open_device(const struct program *program, struct pad *pad, enum device_kind kind) {
    HRESULT status = create_device(program, &pad->instance, &pad->devices[kind]);
    IDirectInputDevice8W *device = pad->devices[kind];
    if (FAILED(status) || device == NULL) {
        return status;
    }
    status = IDirectInputDevice8_SetCooperativeLevel(device, NULL,
                                                     DISCL_BACKGROUND | DISCL_NONEXCLUSIVE);
    if (SUCCEEDED(status)) {
        status = set_format(device);
    }
    if (SUCCEEDED(status) && kind == SCALED_DEVICE) {
        status = set_scale(device);
    }
    if (SUCCEEDED(status) && kind == BUFFERED_DEVICE) {
        status = set_number(device, DIPROP_BUFFERSIZE, BUFFER_EVENTS);
        if (SUCCEEDED(status)) {
            status = IDirectInputDevice8_SetEventNotification(device, pad->event);
        }
    }
    if (SUCCEEDED(status) && kind == SMALL_DEVICE) {
        status = set_number(device, DIPROP_BUFFERSIZE, SMALL_BUFFER);
    }
    return SUCCEEDED(status) ? IDirectInputDevice8_Acquire(device) : status;
}

// ---- What a gamepad is --------------------------------------------------------------------------

static BOOL CALLBACK say_object(const DIDEVICEOBJECTINSTANCEW *object, void *context) {
    struct program *program = context;
    char name[64] = "";
    if (program->old) {
        const DIDEVICEOBJECTINSTANCEA *old = (const void *)object;
        (void)snprintf(name, sizeof name, "%s", old->tszName);
        pp_test_line(program->run, "object \"%s\": offset %lu, type %08lx, flags %lx, usage %x:%x",
                     name, old->dwOfs, old->dwType, old->dwFlags, old->wUsagePage, old->wUsage);
        return DIENUM_CONTINUE;
    }
    (void)snprintf(name, sizeof name, "%ls", object->tszName);
    pp_test_line(program->run, "object \"%s\": offset %lu, type %08lx, flags %lx, usage %x:%x",
                 name, object->dwOfs, object->dwType, object->dwFlags, object->wUsagePage,
                 object->wUsage);
    return DIENUM_CONTINUE;
}

static DWORD get_number(IDirectInputDevice8W *device, REFGUID property, DWORD how, DWORD object) {
    DIPROPDWORD header = {
        .diph =
            {
                .dwSize = sizeof header,
                .dwHeaderSize = sizeof header.diph,
                .dwHow = how,
                .dwObj = object,
            },
    };
    const HRESULT status = IDirectInputDevice8_GetProperty(device, property, &header.diph);
    return FAILED(status) ? (DWORD)status : header.dwData;
}

static void say_properties(struct program *program, IDirectInputDevice8W *device) {
    const DWORD x_axis = DIDFT_ABSAXIS | DIDFT_MAKEINSTANCE(0);
    DIPROPRANGE range = {
        .diph =
            {
                .dwSize = sizeof range,
                .dwHeaderSize = sizeof range.diph,
                .dwHow = DIPH_BYID,
                .dwObj = x_axis,
            },
    };
    check_code(program, IDirectInputDevice8_GetProperty(device, DIPROP_RANGE, &range.diph), DI_OK,
               "an axis has a range");
    pp_test_line(program->run,
                 "axis: range %ld to %ld, dead zone %lu, saturation %lu, granularity %lu, "
                 "calibration mode %lu",
                 range.lMin, range.lMax, get_number(device, DIPROP_DEADZONE, DIPH_BYID, x_axis),
                 get_number(device, DIPROP_SATURATION, DIPH_BYID, x_axis),
                 get_number(device, DIPROP_GRANULARITY, DIPH_BYID, x_axis),
                 get_number(device, DIPROP_CALIBRATIONMODE, DIPH_BYID, x_axis));
    pp_test_line(program->run, "device: buffer %lu, joystick ID %lu, gain %lu",
                 get_number(device, DIPROP_BUFFERSIZE, DIPH_DEVICE, 0U),
                 get_number(device, DIPROP_JOYSTICKID, DIPH_DEVICE, 0U),
                 get_number(device, DIPROP_FFGAIN, DIPH_DEVICE, 0U));
    DIPROPSTRING name = {
        .diph = {.dwSize = sizeof name, .dwHeaderSize = sizeof name.diph, .dwHow = DIPH_DEVICE},
    };
    check_code(program, IDirectInputDevice8_GetProperty(device, DIPROP_PRODUCTNAME, &name.diph),
               DI_OK, "a device has a name");
    DIPROPSTRING instance = {.diph = name.diph};
    check_code(program,
               IDirectInputDevice8_GetProperty(device, DIPROP_INSTANCENAME, &instance.diph), DI_OK,
               "a device has an instance name");
    pp_test_line(program->run, "name: \"%ls\", instance name: \"%ls\"", name.wsz, instance.wsz);
}

static BOOL CALLBACK count_effect(const DIEFFECTINFOW *effect, void *context) {
    (void)effect;
    (*(unsigned *)context)++;
    return DIENUM_CONTINUE;
}

// A gamepad has no force feedback: no flag says so, no effect is listed, and none is created.
static void check_no_force(struct program *program, IDirectInputDevice8W *device,
                           const DIDEVCAPS *caps) {
    unsigned effects = 0U;
    (void)IDirectInputDevice8_EnumEffects(device, count_effect, &effects, DIEFT_ALL);
    (void)pp_test_check(program->run, effects == 0U, "a gamepad has no effects");
    (void)pp_test_check(program->run, (caps->dwFlags & DIDC_FORCEFEEDBACK) == 0U,
                        "a gamepad does not claim force feedback");
    IDirectInputEffect *effect = NULL;
    const HRESULT created =
        IDirectInputDevice8_CreateEffect(device, &GUID_ConstantForce, NULL, &effect, NULL);
    (void)pp_test_check(program->run, FAILED(created), "a gamepad creates no effect");
    struct device_list list;
    (void)enumerate(program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_FORCEFEEDBACK, &list);
    (void)pp_test_check(program->run, list.count == 0U,
                        "no device is listed for its force feedback");
}

static void say_classes(struct program *program) {
    struct device_list all;
    struct device_list controllers;
    struct device_list gamepads;
    struct device_list joysticks;
    // Version 7 has one type for both, DIDEVTYPE_JOYSTICK, which is the class of version 8.
    const DWORD gamepad = program->old ? OLD_TYPE_JOYSTICK : DI8DEVTYPE_GAMEPAD;
    const DWORD other = program->old ? 1U : DI8DEVTYPE_JOYSTICK;
    (void)enumerate(program->direct_input, DI8DEVCLASS_ALL, DIEDFL_ALLDEVICES, &all);
    (void)enumerate(program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_ALLDEVICES, &controllers);
    (void)enumerate(program->direct_input, gamepad, DIEDFL_ATTACHEDONLY, &gamepads);
    (void)enumerate(program->direct_input, other, DIEDFL_ATTACHEDONLY, &joysticks);
    unsigned products = 0U;
    for (unsigned index = 0U; index < all.count; index++) {
        if (memcmp(&all.products[index], &controllers.products[0], sizeof(GUID)) == 0) {
            products++;
        }
    }
    pp_test_line(program->run,
                 "listed: %u among all, %u as controllers, %u by type, %u by another type",
                 products, controllers.count, gamepads.count, joysticks.count);
}

struct meddler {
    const struct program *program;
    HANDLE start;
    HANDLE done;
};

// Enumerates and creates a device while the main thread is in a callback.
static DWORD WINAPI meddle(void *argument) {
    const struct meddler *meddler = argument;
    struct device_list list;
    IDirectInputDevice8W *device = NULL;
    (void)WaitForSingleObject(meddler->start, INFINITE);
    (void)enumerate(meddler->program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_ATTACHEDONLY,
                    &list);
    if (SUCCEEDED(create_device(meddler->program, &list.instances[0], &device)) && device != NULL) {
        (void)IDirectInputDevice8_Release(device);
        (void)SetEvent(meddler->done);
    }
    return 0U;
}

static BOOL CALLBACK wait_for_meddler(const DIDEVICEINSTANCEW *instance, void *context) {
    struct meddler *meddler = context;
    (void)instance;
    (void)SetEvent(meddler->start);
    if (WaitForSingleObject(meddler->done, WAIT_MILLISECONDS) == WAIT_OBJECT_0) {
        // Stays set for the check after the enumeration.
        (void)SetEvent(meddler->done);
    }
    return DIENUM_STOP;
}

static void check_callback(struct program *program) {
    struct meddler meddler = {
        program,
        CreateEventW(NULL, TRUE, FALSE, NULL),
        CreateEventW(NULL, TRUE, FALSE, NULL),
    };
    HANDLE thread = CreateThread(NULL, 0U, meddle, &meddler, 0U, NULL);
    (void)IDirectInput8_EnumDevices(program->direct_input, DI8DEVCLASS_GAMECTRL, wait_for_meddler,
                                    &meddler, DIEDFL_ATTACHEDONLY);
    (void)pp_test_check(program->run, WaitForSingleObject(meddler.done, 0U) == WAIT_OBJECT_0,
                        "another thread can use DirectInput while a callback runs");
    (void)WaitForSingleObject(thread, INFINITE);
    (void)CloseHandle(thread);
    (void)CloseHandle(meddler.start);
    (void)CloseHandle(meddler.done);
}

// Every version and character set of the older library finds the gamepad.
static void say_versions(struct program *program) {
    static const struct {
        DWORD version;
        const GUID *iid;
        const char *name;
    } versions[] = {
        {0x0300U, &IID_IDirectInputA, "3 A"},  {0x0300U, &IID_IDirectInputW, "3 W"},
        {0x0500U, &IID_IDirectInput2A, "5 A"}, {0x0500U, &IID_IDirectInput2W, "5 W"},
        {0x0700U, &IID_IDirectInput7A, "7 A"}, {0x0700U, &IID_IDirectInput7W, "7 W"},
    };
    for (size_t index = 0U; index < sizeof versions / sizeof versions[0]; index++) {
        IDirectInput8W *direct_input = NULL;
        struct device_list list = {0};
        const HRESULT status = create_direct_input(true, versions[index].version,
                                                   versions[index].iid, (void **)&direct_input);
        if (SUCCEEDED(status) && direct_input != NULL) {
            (void)enumerate(direct_input, OLD_TYPE_JOYSTICK, DIEDFL_ATTACHEDONLY, &list);
            (void)IDirectInput8_Release(direct_input);
        }
        pp_test_line(program->run, "version %s: %u joysticks, type %06lx", versions[index].name,
                     list.count, list.types[0]);
    }
}

// Says once what a gamepad is, for the first one.
static void describe(struct program *program, const struct pad *pad) {
    IDirectInputDevice8W *device = pad->devices[STATE_DEVICE];
    DIDEVCAPS caps = {.dwSize = sizeof caps};
    check_code(program, IDirectInputDevice8_GetCapabilities(device, &caps), DI_OK,
               "a device has capabilities");
    pp_test_line(program->run, "capabilities: flags %lx, type %06lx", caps.dwFlags, caps.dwDevType);
    (void)IDirectInputDevice8_EnumObjects(device, say_object, program, DIDFT_ALL);
    say_properties(program, device);
    say_classes(program);
    say_versions(program);
    check_no_force(program, device, &caps);
    check_callback(program);
    check_code(program, IDirectInput8_GetDeviceStatus(program->direct_input, &pad->instance), DI_OK,
               "the status of a gamepad that is there");
    const GUID *const names[] = {&pad->product, &GUID_Joystick};
    for (size_t index = 0U; index < sizeof names / sizeof names[0]; index++) {
        IDirectInputDevice8W *other = NULL;
        check_code(program, create_device(program, names[index], &other), DI_OK,
                   "a device of the product, or any joystick");
        if (other != NULL) {
            struct pad_state state;
            check_code(program, IDirectInputDevice8_GetDeviceState(other, sizeof state, &state),
                       NOT_ACQUIRED, "the state of a device that is not acquired");
            check_code(program, IDirectInputDevice8_Acquire(other), DIERR_INVALIDPARAM,
                       "a device without a data format is not acquired");
            (void)IDirectInputDevice8_Release(other);
        }
    }
}

// ---- States -------------------------------------------------------------------------------------

static void say_state(struct program *program, unsigned number, const struct pad *pad) {
    char buttons[BUTTONS + 1U] = "";
    for (unsigned button = 0U; button < BUTTONS; button++) {
        buttons[button] = pad->last.buttons[button] == 0U ? '0' : '1';
    }
    const struct pad_state *state = &pad->last;
    pp_test_line(program->run,
                 "input: pad %u x=%ld y=%ld z=%ld rx=%ld ry=%ld hat=%ld buttons=%s scaled=%ld",
                 number, state->x, state->y, state->z, state->rx, state->ry, (LONG)state->hats[0],
                 buttons, pad->last_scaled);
}

static void take_events(struct pad *pad, const DIDEVICEOBJECTDATA *events, DWORD count) {
    for (DWORD index = 0U; index < count; index++) {
        const DWORD offset = events[index].dwOfs;
        if (offset >= offsetof(struct pad_state, buttons) && offset < sizeof pad->events) {
            ((BYTE *)&pad->events)[offset] = (BYTE)events[index].dwData;
        } else if (offset <= offsetof(struct pad_state, hats)) {
            memcpy((BYTE *)&pad->events + offset, &events[index].dwData, sizeof(DWORD));
        }
    }
}

// Reads the buffered device whenever its event is set, until its events give the wanted state.
static bool wait_for_events(struct pad *pad, const struct pad_state *want) {
    while (memcmp(&pad->events, want, sizeof *want) != 0) {
        DIDEVICEOBJECTDATA events[BUFFER_EVENTS];
        DWORD count = BUFFER_EVENTS;
        if (WaitForSingleObject(pad->event, WAIT_MILLISECONDS) != WAIT_OBJECT_0) {
            return false;
        }
        const HRESULT status = IDirectInputDevice8_GetDeviceData(
            pad->devices[BUFFERED_DEVICE], sizeof events[0], events, &count, 0U);
        if (status != DI_OK) {
            return false;
        }
        take_events(pad, events, count);
    }
    return true;
}

// The buffer for four events holds three, and says that it lost some. A read empties it.
static void check_overflow(struct program *program, const struct pad *pad) {
    IDirectInputDevice8W *device = pad->devices[SMALL_DEVICE];
    DIDEVICEOBJECTDATA events[BUFFER_EVENTS];
    DWORD peeked = INFINITE;
    DWORD count = BUFFER_EVENTS;
    DWORD more = BUFFER_EVENTS;
    (void)IDirectInputDevice8_GetDeviceData(device, sizeof events[0], NULL, &peeked, DIGDD_PEEK);
    const HRESULT status =
        IDirectInputDevice8_GetDeviceData(device, sizeof events[0], events, &count, 0U);
    const HRESULT after =
        IDirectInputDevice8_GetDeviceData(device, sizeof events[0], events, &more, 0U);
    pp_test_line(program->run,
                 "buffer of %u: %lu waiting, %lu read, code %lx, then %lu read, code %lx",
                 SMALL_BUFFER, peeked, count, (unsigned long)status, more, (unsigned long)after);
}

static bool all_buttons(const struct pad_state *state) {
    for (unsigned button = 0U; button < BUTTONS; button++) {
        if (state->buttons[button] != 0x80U) {
            return false;
        }
    }
    return true;
}

// ---- Gamepads that come and go ------------------------------------------------------------------

static void add_pad(struct program *program, const GUID *instance, const GUID *product) {
    if (!pp_test_check(program->run, program->pad_count < PADS,
                       "there are at most four gamepads")) {
        return;
    }
    const unsigned number = program->pad_count;
    struct pad *pad = &program->pads[number];
    pad->instance = *instance;
    pad->product = *product;
    pad->last = s_rest;
    pad->events = s_rest;
    pad->event = CreateEventW(NULL, FALSE, FALSE, NULL);
    for (unsigned kind = 0U; kind < DEVICE_KINDS; kind++) {
        check_code(program, open_device(program, pad, (enum device_kind)kind), DI_OK,
                   "a device is created and acquired");
        if (pad->devices[kind] == NULL) {
            return;
        }
    }
    DIDEVCAPS caps = {.dwSize = sizeof caps};
    (void)IDirectInputDevice8_GetCapabilities(pad->devices[STATE_DEVICE], &caps);
    program->pad_count++;
    pad->here = true;
    if (!program->described) {
        program->described = true;
        describe(program, pad);
        say_identity(program, pad);
    }
    pp_test_line(program->run, "input: pad %u added: %04x:%04x, axes %lu, buttons %lu, hats %lu",
                 number, LOWORD(product->Data1), HIWORD(product->Data1), caps.dwAxes,
                 caps.dwButtons, caps.dwPOVs);
    say_count(program);
}

static bool knows(const struct program *program, const GUID *instance) {
    for (unsigned number = 0U; number < program->pad_count; number++) {
        if (memcmp(&program->pads[number].instance, instance, sizeof *instance) == 0) {
            return true;
        }
    }
    return false;
}

static void find_pads(struct program *program) {
    struct device_list list;
    check_code(program,
               enumerate(program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_ATTACHEDONLY, &list),
               DI_OK, "the devices are listed");
    for (unsigned index = 0U; index < list.count; index++) {
        if (!knows(program, &list.instances[index])) {
            add_pad(program, &list.instances[index], &list.products[index]);
        }
    }
}

// What a lost device answers, once.
static void check_loss(struct program *program, const struct pad *pad) {
    IDirectInputDevice8W *device = pad->devices[STATE_DEVICE];
    IDirectInputDevice8W *buffered = pad->devices[BUFFERED_DEVICE];
    struct pad_state state;
    DIDEVICEOBJECTDATA event;
    DWORD count = 1U;
    check_code(program, IDirectInputDevice8_Poll(device), INPUT_LOST, "Poll after a loss");
    check_code(program, IDirectInputDevice8_GetDeviceState(device, sizeof state, &state),
               INPUT_LOST, "GetDeviceState after a loss");
    check_code(program, IDirectInputDevice8_Acquire(device), DIERR_UNPLUGGED,
               "Acquire while the gamepad is gone");
    check_code(program, IDirectInput8_GetDeviceStatus(program->direct_input, &pad->instance),
               DI_NOTATTACHED, "the status of a gamepad that is gone");
    // The event says that the device is lost, and the read then says so too.
    (void)pp_test_check(program->run,
                        WaitForSingleObject(pad->event, WAIT_MILLISECONDS) == WAIT_OBJECT_0,
                        "a loss sets the event");
    HRESULT status = DI_OK;
    for (int look = 0; look < 2 && status == DI_OK; look++) {
        count = 1U;
        status = IDirectInputDevice8_GetDeviceData(buffered, sizeof event, &event, &count, 0U);
    }
    // Before version 8 this call says nothing of a loss, and the state above does.
    check_code(program, status, program->old ? DI_OK : INPUT_LOST, "GetDeviceData after a loss");
}

static void lose_pad(struct program *program, unsigned number) {
    struct pad *pad = &program->pads[number];
    pad->here = false;
    if (!program->loss_checked) {
        program->loss_checked = true;
        check_loss(program, pad);
    }
    pp_test_line(program->run, "input: pad %u lost", number);
    say_count(program);
}

// Acquires the objects of a gamepad that is gone, which works once it is back.
static bool regain_pad(struct program *program, unsigned number) {
    struct pad *pad = &program->pads[number];
    if (IDirectInputDevice8_Acquire(pad->devices[STATE_DEVICE]) != DI_OK) {
        return false;
    }
    for (unsigned kind = STATE_DEVICE + 1U; kind < DEVICE_KINDS; kind++) {
        // An object that nothing asked since the loss may not know of it, or has just found it.
        HRESULT status = IDirectInputDevice8_Poll(pad->devices[kind]);
        if (FAILED(status)) {
            status = IDirectInputDevice8_Acquire(pad->devices[kind]);
        }
        (void)pp_test_check(program->run, SUCCEEDED(status),
                            "every object finds the gamepad that is back");
    }
    pad->here = true;
    pad->last = s_rest;
    pp_test_line(program->run, "input: pad %u back", number);
    say_count(program);
    return true;
}

// Reads one gamepad and prints what changed.
static void poll_pad(struct program *program, unsigned number) {
    struct pad *pad = &program->pads[number];
    if (!pad->here && !regain_pad(program, number)) {
        return;
    }
    struct pad_state state;
    struct pad_state scaled;
    const HRESULT status =
        IDirectInputDevice8_GetDeviceState(pad->devices[STATE_DEVICE], sizeof state, &state);
    if (status == INPUT_LOST) {
        lose_pad(program, number);
        return;
    }
    if (status != DI_OK ||
        IDirectInputDevice8_GetDeviceState(pad->devices[SCALED_DEVICE], sizeof scaled, &scaled) !=
            DI_OK ||
        memcmp(&state, &pad->last, sizeof state) == 0) {
        return;
    }
    check_once(program, &program->hat_failed, state.hats[1] == HAT_CENTERED,
               "a hat that the gamepad does not have reads as centered");
    check_once(program, &program->events_failed, wait_for_events(pad, &state),
               "the buffered events give the state");
    pad->last = state;
    pad->last_scaled = scaled.x;
    if (!program->overflow_checked && all_buttons(&state)) {
        program->overflow_checked = true;
        check_overflow(program, pad);
    }
    say_state(program, number, pad);
}

// ---- joyGetPosEx --------------------------------------------------------------------------------

struct joystick_functions {
    MMRESULT(WINAPI *get)(UINT id, JOYINFOEX *info);
    MMRESULT(WINAPI *describe)(UINT_PTR id, JOYCAPSW *caps, UINT size);
};

struct joystick {
    bool known;
    bool here;
    JOYINFOEX last;
};

static void say_joystick(struct pp_test_run *run, const struct joystick_functions *functions,
                         UINT id, struct joystick *joystick) {
    JOYINFOEX info = {.dwSize = sizeof info, .dwFlags = JOY_RETURNALL};
    const MMRESULT status = functions->get(id, &info);
    if (status != JOYERR_NOERROR) {
        if (joystick->here) {
            joystick->here = false;
            pp_test_line(run, "input: joystick %u gone, code %u", id, (unsigned)status);
        }
        return;
    }
    if (!joystick->known) {
        JOYCAPSW caps = {0};
        (void)pp_test_check(run, functions->describe(id, &caps, sizeof caps) == JOYERR_NOERROR,
                            "a joystick has capabilities");
        pp_test_line(run, "joystick %u: %04x:%04x, axes %u, buttons %u, flags %x", id, caps.wMid,
                     caps.wPid, caps.wNumAxes, caps.wNumButtons, caps.wCaps);
    }
    if (!joystick->here) {
        pp_test_line(run, "input: joystick %u %s", id, joystick->known ? "back" : "found");
        joystick->last = (JOYINFOEX){0};
    }
    joystick->known = true;
    joystick->here = true;
    if (memcmp(&info, &joystick->last, sizeof info) == 0) {
        return;
    }
    joystick->last = info;
    pp_test_line(run,
                 "input: joystick %u x=%lu y=%lu z=%lu r=%lu u=%lu v=%lu hat=%lu buttons=%03lx", id,
                 info.dwXpos, info.dwYpos, info.dwZpos, info.dwRpos, info.dwUpos, info.dwVpos,
                 info.dwPOV, info.dwButtons);
}

// ---- The program --------------------------------------------------------------------------------

static bool is_done(void) {
    return GetFileAttributesW(L"C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

static bool is_over(ULONGLONG end) { return (is_done() || GetTickCount64() >= end) != 0; }

static void run_joysticks(struct pp_test_run *run, ULONGLONG end) {
    struct joystick_functions functions = {NULL, NULL};
    *(void (**)(void))(void *)&functions.get = library_function("winmm.dll", "joyGetPosEx");
    *(void (**)(void))(void *)&functions.describe = library_function("winmm.dll", "joyGetDevCapsW");
    if (functions.get == NULL || functions.describe == NULL) {
        (void)pp_test_check(run, false, "winmm.dll has the joystick functions");
        return;
    }
    struct joystick joysticks[PADS] = {{.known = false}};
    pp_test_line(run, "input: ready");
    while (!is_over(end)) {
        for (UINT id = 0U; id < PADS; id++) {
            say_joystick(run, &functions, id, &joysticks[id]);
        }
        Sleep(POLL_MILLISECONDS);
    }
}

// Asks XInput until it shows a gamepad in slot 0. False when the program should end instead.
static bool wait_for_xinput(struct program *program, ULONGLONG end) {
    struct xinput_state state = {0};
    if (!load_xinput(program)) {
        return false;
    }
    while (program->get_state(0U, &state) != ERROR_SUCCESS) {
        if (is_over(end)) {
            return false;
        }
        Sleep(POLL_MILLISECONDS);
    }
    return true;
}

static void run_pads(struct program *program, ULONGLONG end) {
    ULONGLONG search = 0U;
    ULONGLONG look = 0U;
    for (;;) {
        const ULONGLONG now = GetTickCount64();
        if (now >= look) {
            if (is_over(end)) {
                return;
            }
            look = now + DONE_MILLISECONDS;
        }
        if (now >= search) {
            find_pads(program);
            search = now + SEARCH_MILLISECONDS;
        }
        for (unsigned number = 0U; number < program->pad_count; number++) {
            poll_pad(program, number);
        }
        Sleep(POLL_MILLISECONDS);
    }
}

static void release_all(struct program *program) {
    for (unsigned number = 0U; number < program->pad_count; number++) {
        const struct pad *pad = &program->pads[number];
        for (unsigned kind = 0U; kind < DEVICE_KINDS; kind++) {
            (void)IDirectInputDevice8_Unacquire(pad->devices[kind]);
            (void)IDirectInputDevice8_Release(pad->devices[kind]);
        }
        (void)CloseHandle(pad->event);
    }
    (void)IDirectInput8_Release(program->direct_input);
}

// Loads what the first gamepad needs, so that no step of the harness waits for it. Nothing here
// asks for a device yet.
static void load_libraries(struct program *program) {
    struct setup_functions functions = {NULL, NULL, NULL, NULL, NULL};
    IWbemLocator *locator = NULL;
    (void)pp_test_check(program->run, load_setup(&functions), "setupapi.dll has its functions");
    check_code(program, create_locator(&locator), S_OK, "WMI is there");
    if (locator != NULL) {
        (void)IWbemLocator_Release(locator);
    }
}

static void run_program(struct program *program, const struct options *options, ULONGLONG end) {
    HRESULT(WINAPI * initialize)(void *, DWORD) = NULL;
    *(void (**)(void))(void *)&initialize = library_function("ole32.dll", "CoInitializeEx");
    if (initialize == NULL || FAILED(initialize(NULL, COINIT_MULTITHREADED))) {
        (void)pp_test_check(program->run, false, "CoInitializeEx works");
        return;
    }
    load_libraries(program);
    if (options->xinput_first) {
        pp_test_line(program->run, "input: ready");
        if (!pp_test_check(program->run, wait_for_xinput(program, end),
                           "XInput shows a gamepad in slot 0")) {
            return;
        }
        pp_test_line(program->run, "by wmi before DirectInput XInput serves it: %s",
                     yes(wmi_count(program, XBOX_360_CONTROLLER, false) > 0U));
    }
    const HRESULT status = create_direct_input(
        program->old, program->old ? 0x0700U : DIRECTINPUT_VERSION,
        program->old ? &IID_IDirectInput7A : &IID_IDirectInput8W, (void **)&program->direct_input);
    check_code(program, status, DI_OK, "DirectInput is there");
    if (FAILED(status) || program->direct_input == NULL) {
        return;
    }
    if (!options->xinput_first) {
        struct device_list list;
        (void)enumerate(program->direct_input, DI8DEVCLASS_GAMECTRL, DIEDFL_ALLDEVICES, &list);
        pp_test_line(program->run, "first look: %u game controllers", list.count);
        pp_test_line(program->run, "input: ready");
    }
    run_pads(program, end);
    say_lists(program);
    pp_test_line(program->run, "at the end a game counts %u gamepads by %s", count_pads(program),
                 s_way_names[program->way]);
    release_all(program);
}

int main(int argc, char **argv) {
    struct options options = {DEFAULT_SECONDS, BY_WMI, false, false, false, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"direct_input", 0U, false};
    const ULONGLONG end = GetTickCount64() + ((ULONGLONG)options.seconds * 1000U);
    if (options.joy) {
        run_joysticks(&run, end);
    } else {
        struct program program = {0};
        program.run = &run;
        program.old = options.old;
        program.way = options.way;
        program.described = options.count_only;
        program.overflow_checked = options.count_only;
        program.loss_checked = options.count_only;
        run_program(&program, &options, end);
    }
    return pp_test_finish(&run, 0);
}
