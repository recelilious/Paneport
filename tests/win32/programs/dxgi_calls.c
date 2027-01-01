// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// dxgi_calls.exe: how a game finds its graphics card, its display and the object that makes its
// swap chain (L6). An engine that creates its device first walks from the device to its adapter and
// from there to the factory; another one starts with the factory and walks its adapters and their
// outputs. The program makes both walks, and checks at each step that it got the object it asked
// for:
//
//   device      the device's adapter, the adapter's factory, and the same adapter from that factory
//   factory     the adapters up to the end of the list, and the factory that each names
//   outputs     the displays of the adapters up to the end of the list, and the adapter of each
//   objects     an adapter found again by its number, interfaces that an object has and has not,
//               and data that a program leaves with it
//   window      the window that DXGI is told to leave alone, as nearly every engine does
//   displays    the modes of the first display, which are the same for the 8-bit format and for the
//               float one, and WaitForVBlank, by which some programs pace themselves, also with a
//               new object of the display in every frame
//   memory      the memory of the first card, which games choose their textures by, and its budget,
//               which they stay below. A phone has one memory for everything, so DXMT must say what
//               Windows says for a GPU without memory of its own: half of the computer's memory at
//               most. A 32-bit game keeps the number in 32 bits, often with a sign. Windows with a
//               card of its own does not follow all of these rules, and such a row is left out
//               there
//
// Nearly all of these calls take three arguments. The native code that takes them from an x86-64
// program is one small function for all calls of that shape, so one that passes them on wrongly
// breaks them all. The program draws nothing and shows no window.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <dxgi1_6.h>

#include "test_output.h"

// Releases a COM object and clears its pointer, when there is one.
#define RELEASE(object)                                                                            \
    do {                                                                                           \
        if ((object) != NULL) {                                                                    \
            (void)IUnknown_Release((IUnknown *)(object));                                          \
            (object) = NULL;                                                                       \
        }                                                                                          \
    } while (0)

// More adapters or displays than any computer has. A list that is still not over then has no end.
#define LIST_MAX 64U

// The refreshes that are waited for. They may take a fifth less than the display's rate says,
// because the first wait can end late, and no more than two seconds.
#define REFRESHES 30U
#define REFRESHES_TIME_MAX 2.0
// A lower rate is none: 0 and 1 stand for a default rate.
#define REFRESH_RATE_MIN 24U
// How often a new object of the display is asked to wait in the middle of a refresh. The shortest
// wait counts, because any of them can be late.
#define NEW_OBJECTS 10U

// The least memory that a game of the last fifteen years takes for a card at all.
#define CARD_MEMORY_MIN (256ULL << 20U)
// The most that a program can read into a signed 32-bit number, rounded down to whole MiB.
#define CARD_MEMORY_MAX_32 (2047ULL << 20U)

// What the walk over the adapters found.
struct walk {
    unsigned adapters;
    unsigned outputs;
    bool factories_agree;
    bool adapters_agree;
    bool adapters_end;
    bool outputs_end;
};

// One line of the output for each check. Its text says what must be true, and the result line
// counts the failures.
static void report(struct pp_test_run *run, bool passed, const char *what) {
    pp_test_line(run, "dxgi: %s: %s", what, pp_test_verdict(passed));
    (void)pp_test_check(run, passed, what);
}

static bool runs_under_wine(void) {
    const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// Whether two interface pointers belong to one object, which COM answers with IUnknown.
static bool same_object(void *first, void *second) {
    IUnknown *one = NULL;
    IUnknown *other = NULL;
    const bool same =
        (SUCCEEDED(IUnknown_QueryInterface((IUnknown *)first, &IID_IUnknown, (void **)&one)) &&
         SUCCEEDED(IUnknown_QueryInterface((IUnknown *)second, &IID_IUnknown, (void **)&other)) &&
         one != NULL && one == other) != 0;
    RELEASE(one);
    RELEASE(other);
    return same;
}

static bool same_adapter(IDXGIAdapter *first, IDXGIAdapter *second) {
    DXGI_ADAPTER_DESC one;
    DXGI_ADAPTER_DESC other;
    memset(&one, 0, sizeof(one));
    memset(&other, 0, sizeof(other));
    return (SUCCEEDED(IDXGIAdapter_GetDesc(first, &one)) &&
            SUCCEEDED(IDXGIAdapter_GetDesc(second, &other)) &&
            memcmp(&one.AdapterLuid, &other.AdapterLuid, sizeof(one.AdapterLuid)) == 0) != 0;
}

// ---- From the device to the factory ---------------------------------------------------------

static ID3D11Device *create_device(void) {
    const D3D_DRIVER_TYPE type =
        runs_under_wine() ? D3D_DRIVER_TYPE_HARDWARE : D3D_DRIVER_TYPE_WARP;
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    ID3D11Device *device = NULL;
    const HRESULT result =
        D3D11CreateDevice(NULL, type, NULL, 0U, levels, 1U, D3D11_SDK_VERSION, &device, NULL, NULL);
    return SUCCEEDED(result) ? device : NULL;
}

// Whether the factory's list holds the adapter.
static bool lists_adapter(IDXGIFactory *factory, IDXGIAdapter *wanted) {
    bool found = false;
    for (UINT index = 0U; index < LIST_MAX && !found; index++) {
        IDXGIAdapter *adapter = NULL;
        if (FAILED(IDXGIFactory_EnumAdapters(factory, index, &adapter)) || adapter == NULL) {
            break;
        }
        found = same_adapter(adapter, wanted);
        RELEASE(adapter);
    }
    return found;
}

static void check_device(struct pp_test_run *run) {
    ID3D11Device *device = create_device();
    IDXGIDevice *dxgi_device = NULL;
    IDXGIAdapter *adapter = NULL;
    IDXGIFactory *factory = NULL;

    report(run, device != NULL, "a device of feature level 11_0");
    if (device != NULL) {
        (void)ID3D11Device_QueryInterface(device, &IID_IDXGIDevice, (void **)&dxgi_device);
    }
    if (dxgi_device != NULL) {
        (void)IDXGIDevice_GetAdapter(dxgi_device, &adapter);
    }
    report(run, adapter != NULL, "the device names its adapter");
    if (adapter != NULL) {
        (void)IDXGIAdapter_GetParent(adapter, &IID_IDXGIFactory, (void **)&factory);
    }
    report(run, factory != NULL, "the adapter names its factory");
    report(run, (factory != NULL && lists_adapter(factory, adapter)) != 0,
           "that factory lists the adapter");

    RELEASE(factory);
    RELEASE(adapter);
    RELEASE(dxgi_device);
    RELEASE(device);
}

// ---- From the factory to the displays -------------------------------------------------------

static void walk_outputs(IDXGIAdapter *adapter, struct walk *walk) {
    HRESULT result = S_OK;
    for (UINT index = 0U; index < LIST_MAX; index++) {
        IDXGIOutput *output = NULL;
        IDXGIAdapter *parent = NULL;
        DXGI_OUTPUT_DESC description;
        memset(&description, 0, sizeof(description));
        result = IDXGIAdapter_EnumOutputs(adapter, index, &output);
        if (FAILED(result) || output == NULL) {
            break;
        }
        walk->outputs++;
        (void)IDXGIOutput_GetParent(output, &IID_IDXGIAdapter, (void **)&parent);
        if (parent == NULL || !same_adapter(parent, adapter) ||
            FAILED(IDXGIOutput_GetDesc(output, &description)) || description.Monitor == NULL) {
            walk->adapters_agree = false;
        }
        RELEASE(parent);
        RELEASE(output);
    }
    if (result != DXGI_ERROR_NOT_FOUND) {
        walk->outputs_end = false;
    }
}

static struct walk walk_adapters(IDXGIFactory1 *factory) {
    struct walk walk = {0U, 0U, true, true, true, true};
    HRESULT result = S_OK;
    for (UINT index = 0U; index < LIST_MAX; index++) {
        IDXGIAdapter1 *adapter = NULL;
        IDXGIFactory1 *parent = NULL;
        result = IDXGIFactory1_EnumAdapters1(factory, index, &adapter);
        if (FAILED(result) || adapter == NULL) {
            break;
        }
        walk.adapters++;
        (void)IDXGIAdapter1_GetParent(adapter, &IID_IDXGIFactory1, (void **)&parent);
        if (parent == NULL || !same_object(parent, factory)) {
            walk.factories_agree = false;
        }
        walk_outputs((IDXGIAdapter *)adapter, &walk);
        RELEASE(parent);
        RELEASE(adapter);
    }
    if (result != DXGI_ERROR_NOT_FOUND) {
        walk.adapters_end = false;
    }
    return walk;
}

static void check_factory(struct pp_test_run *run, IDXGIFactory1 *factory) {
    const struct walk walk = walk_adapters(factory);
    report(run, walk.adapters > 0U, "the factory has an adapter");
    report(run, walk.adapters_end, "the list of adapters has an end");
    report(run, walk.factories_agree, "each adapter names this factory");
    report(run, walk.outputs > 0U, "an adapter has a display");
    report(run, walk.outputs_end, "the list of displays has an end");
    report(run, walk.adapters_agree, "each display names its adapter and its monitor");
}

// ---- What an object answers and keeps --------------------------------------------------------

// The adapter that the factory gives for the number of another one, as an engine asks for the
// adapter that a headset or a second API named.
static void check_number(struct pp_test_run *run, IDXGIFactory1 *factory, IDXGIAdapter *adapter) {
    IDXGIFactory4 *newer = NULL;
    IDXGIAdapter *found = NULL;
    DXGI_ADAPTER_DESC description;
    memset(&description, 0, sizeof(description));
    (void)IDXGIFactory1_QueryInterface(factory, &IID_IDXGIFactory4, (void **)&newer);
    if (newer != NULL && SUCCEEDED(IDXGIAdapter_GetDesc(adapter, &description))) {
        (void)IDXGIFactory4_EnumAdapterByLuid(newer, description.AdapterLuid, &IID_IDXGIAdapter,
                                              (void **)&found);
    }
    report(run, (found != NULL && same_adapter(found, adapter)) != 0,
           "the factory finds the adapter by its number");
    RELEASE(found);
    RELEASE(newer);
}

static void check_objects(struct pp_test_run *run, IDXGIFactory1 *factory) {
    // The name of this program's data, made for it.
    static const GUID data_id = {
        0x6d3a5c0e,
        0x2f4b,
        0x4c19,
        {0x9a, 0x57, 0x1e, 0x80, 0xc4, 0x3d, 0x72, 0xb6},
    };
    IDXGIAdapter *adapter = NULL;
    IDXGIAdapter1 *newer = NULL;
    IUnknown *absent = NULL;
    IUnknown *kept = NULL;
    UINT size = (UINT)sizeof(IUnknown *);

    (void)IDXGIFactory1_EnumAdapters(factory, 0U, &adapter);
    report(run, adapter != NULL, "the factory's older call gives an adapter too");
    if (adapter == NULL) {
        return;
    }
    check_number(run, factory, adapter);
    (void)IDXGIAdapter_QueryInterface(adapter, &IID_IDXGIAdapter1, (void **)&newer);
    report(run, (newer != NULL && same_object(newer, adapter)) != 0,
           "the adapter has its newer interface");
    const HRESULT refused =
        IDXGIAdapter_QueryInterface(adapter, &IID_ID3D11Device, (void **)&absent);
    report(run, (refused == E_NOINTERFACE && absent == NULL) != 0, "and it is no device");
    LARGE_INTEGER version = {.QuadPart = 0};
    report(run,
           (SUCCEEDED(IDXGIAdapter_CheckInterfaceSupport(adapter, &IID_IDXGIDevice, &version)) &&
            version.QuadPart != 0) != 0,
           "it supports devices");

    const HRESULT set =
        IDXGIAdapter_SetPrivateDataInterface(adapter, &data_id, (IUnknown *)factory);
    const HRESULT got = IDXGIAdapter_GetPrivateData(adapter, &data_id, &size, (void *)&kept);
    report(run,
           (SUCCEEDED(set) && SUCCEEDED(got) && kept != NULL && same_object(kept, factory)) != 0,
           "it keeps an object that a program leaves with it");
    (void)IDXGIAdapter_SetPrivateDataInterface(adapter, &data_id, NULL);

    RELEASE(kept);
    RELEASE(absent);
    RELEASE(newer);
    RELEASE(adapter);
}

static void check_window(struct pp_test_run *run, IDXGIFactory1 *factory) {
    HWND told = NULL;
    HWND window = CreateWindowExW(0U, L"STATIC", L"", WS_OVERLAPPED, 0, 0, 64, 64, NULL, NULL,
                                  GetModuleHandleW(NULL), NULL);
    const HRESULT made =
        window == NULL
            ? E_FAIL
            : IDXGIFactory1_MakeWindowAssociation(factory, window, DXGI_MWA_NO_ALT_ENTER);
    const HRESULT asked =
        SUCCEEDED(made) ? IDXGIFactory1_GetWindowAssociation(factory, &told) : made;
    // Windows 11 answers with no window, whatever it was told. DXMT names the window.
    report(run, (SUCCEEDED(asked) && (told == window || !runs_under_wine())) != 0,
           "the factory is told which window to leave alone");
    if (window != NULL) {
        (void)DestroyWindow(window);
    }
}

// ---- The displays ---------------------------------------------------------------------------

// The first display of the first adapter that has one, or NULL.
static IDXGIOutput *first_display(IDXGIFactory1 *factory) {
    IDXGIOutput *display = NULL;
    for (UINT index = 0U; index < LIST_MAX && display == NULL; index++) {
        IDXGIAdapter1 *adapter = NULL;
        if (FAILED(IDXGIFactory1_EnumAdapters1(factory, index, &adapter)) || adapter == NULL) {
            break;
        }
        if (FAILED(IDXGIAdapter1_EnumOutputs(adapter, 0U, &display))) {
            display = NULL;
        }
        RELEASE(adapter);
    }
    return display;
}

static UINT count_modes(IDXGIOutput *display, DXGI_FORMAT format) {
    UINT count = 0U;
    return SUCCEEDED(IDXGIOutput_GetDisplayModeList(display, format, 0U, &count, NULL)) ? count
                                                                                        : 0U;
}

// The refreshes of the display in one second, or 0.
static unsigned refresh_rate(IDXGIOutput *display) {
    DXGI_OUTPUT_DESC description;
    DEVMODEW mode = {.dmSize = sizeof(mode)};
    memset(&description, 0, sizeof(description));
    return SUCCEEDED(IDXGIOutput_GetDesc(display, &description)) &&
                   EnumDisplaySettingsW(description.DeviceName, ENUM_CURRENT_SETTINGS, &mode) != 0
               ? (unsigned)mode.dmDisplayFrequency
               : 0U;
}

static double seconds(void) {
    LARGE_INTEGER frequency = {.QuadPart = 1};
    LARGE_INTEGER now = {.QuadPart = 0};
    (void)QueryPerformanceFrequency(&frequency);
    (void)QueryPerformanceCounter(&now);
    return (double)now.QuadPart / (double)frequency.QuadPart;
}

static void check_modes(struct pp_test_run *run, IDXGIOutput *display) {
    const UINT plain = count_modes(display, DXGI_FORMAT_R8G8B8A8_UNORM);
    const UINT wide = count_modes(display, DXGI_FORMAT_R16G16B16A16_FLOAT);
    DXGI_MODE_DESC wanted = {.Format = DXGI_FORMAT_R16G16B16A16_FLOAT};
    DXGI_MODE_DESC closest;
    memset(&closest, 0, sizeof(closest));
    pp_test_line(run, "info: modes: %u of the 8-bit format, %u of the float format", plain, wide);
    report(run, (plain > 0U && wide == plain) != 0,
           "displays: the float format has the modes of the 8-bit one");
    report(run,
           (SUCCEEDED(IDXGIOutput_FindClosestMatchingMode(display, &wanted, &closest, NULL)) &&
            closest.Format == DXGI_FORMAT_R16G16B16A16_FLOAT && closest.Width > 0U) != 0,
           "displays: a mode of the float format is found");
}

// The middle one of the waits, which a few late ones do not move.
static double middle_wait(const double waits[REFRESHES]) {
    for (unsigned index = 0U; index < REFRESHES; index++) {
        unsigned shorter = 0U;
        for (unsigned other = 0U; other < REFRESHES; other++) {
            if (waits[other] < waits[index] || (waits[other] == waits[index] && other < index)) {
                shorter++;
            }
        }
        if (shorter == REFRESHES / 2U) {
            return waits[index];
        }
    }
    return 0.0;
}

// A program that paces itself by these waits must run at the display's rate. So most of them last
// one refresh, and not two.
static void check_refreshes(struct pp_test_run *run, IDXGIOutput *display) {
    const unsigned rate = refresh_rate(display);
    const double refresh = rate >= REFRESH_RATE_MIN ? 1.0 / (double)rate : 0.0;
    double waits[REFRESHES] = {0.0};
    bool waited = SUCCEEDED(IDXGIOutput_WaitForVBlank(display)) != 0;
    const double start = seconds();
    double before = start;
    for (unsigned index = 0U; index < REFRESHES; index++) {
        waited = SUCCEEDED(IDXGIOutput_WaitForVBlank(display)) && waited;
        const double now = seconds();
        waits[index] = now - before;
        before = now;
    }
    const double time = before - start;
    const double middle = middle_wait(waits);
    pp_test_line(run, "info: %u refreshes of a display with %u in a second took %.1f ms", REFRESHES,
                 rate, time * 1000.0);
    pp_test_line(run, "info: the middle one of the waits took %.1f ms", middle * 1000.0);
    report(run,
           (waited && time >= 0.8 * (double)REFRESHES * refresh && time <= REFRESHES_TIME_MAX &&
            (refresh == 0.0 || middle < 1.5 * refresh)) != 0,
           "displays: WaitForVBlank waits for one refresh");
}

// Many programs ask for the display in every frame and wait with the new object. It waits for the
// display's next refresh as the old one does, and not for a whole refresh from its own beginning.
static void check_new_objects(struct pp_test_run *run, IDXGIFactory1 *factory,
                              IDXGIOutput *display) {
    const unsigned rate = refresh_rate(display);
    const double refresh = rate >= REFRESH_RATE_MIN ? 1.0 / (double)rate : 0.0;
    double least = REFRESHES_TIME_MAX;
    for (unsigned index = 0U; index < NEW_OBJECTS; index++) {
        (void)IDXGIOutput_WaitForVBlank(display);
        const double middle = seconds() + (0.5 * refresh);
        while (seconds() < middle) {
            YieldProcessor();
        }
        IDXGIOutput *again = first_display(factory);
        const double start = seconds();
        if (again != NULL && SUCCEEDED(IDXGIOutput_WaitForVBlank(again))) {
            const double time = seconds() - start;
            least = time < least ? time : least;
        }
        RELEASE(again);
    }
    pp_test_line(run, "info: a new object waited %.1f ms from the middle of a refresh",
                 least * 1000.0);
    report(run, (least < REFRESHES_TIME_MAX && (refresh == 0.0 || least < 0.8 * refresh)) != 0,
           "displays: a new object of the display waits for the same refreshes");
}

static void check_displays(struct pp_test_run *run, IDXGIFactory1 *factory) {
    IDXGIOutput *display = first_display(factory);
    if (display == NULL) {
        pp_test_line(run, "dxgi: displays: left out, no adapter has a display");
        return;
    }
    check_modes(run, display);
    check_refreshes(run, display);
    check_new_objects(run, factory, display);
    RELEASE(display);
}

// ---- The memory that a game reads -----------------------------------------------------------

// What the first card says about its memory, and the computer's memory, in bytes.
struct memory {
    uint64_t dedicated;
    uint64_t shared;
    uint64_t budget;
    uint64_t other_budget;
    uint64_t physical;
    // The four descriptions of the adapter give one dedicated and one shared size.
    bool described_alike;
};

// The first adapter of the list that is not Microsoft's software one, or NULL.
static IDXGIAdapter1 *first_card(IDXGIFactory1 *factory) {
    for (UINT index = 0U; index < LIST_MAX; index++) {
        IDXGIAdapter1 *adapter = NULL;
        DXGI_ADAPTER_DESC1 description;
        memset(&description, 0, sizeof(description));
        if (FAILED(IDXGIFactory1_EnumAdapters1(factory, index, &adapter)) || adapter == NULL) {
            break;
        }
        if (SUCCEEDED(IDXGIAdapter1_GetDesc1(adapter, &description)) &&
            (description.Flags & (UINT)DXGI_ADAPTER_FLAG_SOFTWARE) == 0U) {
            return adapter;
        }
        RELEASE(adapter);
    }
    return NULL;
}

// Whether the newer descriptions give the sizes that the oldest one gives.
static bool described_alike(IDXGIAdapter3 *adapter, const DXGI_ADAPTER_DESC *first) {
    IDXGIAdapter4 *newest = NULL;
    DXGI_ADAPTER_DESC1 second;
    DXGI_ADAPTER_DESC2 third;
    DXGI_ADAPTER_DESC3 fourth;
    memset(&second, 0, sizeof(second));
    memset(&third, 0, sizeof(third));
    memset(&fourth, 0, sizeof(fourth));
    (void)IDXGIAdapter3_QueryInterface(adapter, &IID_IDXGIAdapter4, (void **)&newest);
    const bool given = (newest != NULL && SUCCEEDED(IDXGIAdapter4_GetDesc3(newest, &fourth)) &&
                        SUCCEEDED(IDXGIAdapter3_GetDesc1(adapter, &second)) &&
                        SUCCEEDED(IDXGIAdapter3_GetDesc2(adapter, &third))) != 0;
    RELEASE(newest);
    return (given && second.DedicatedVideoMemory == first->DedicatedVideoMemory &&
            third.DedicatedVideoMemory == first->DedicatedVideoMemory &&
            fourth.DedicatedVideoMemory == first->DedicatedVideoMemory &&
            second.SharedSystemMemory == first->SharedSystemMemory &&
            third.SharedSystemMemory == first->SharedSystemMemory &&
            fourth.SharedSystemMemory == first->SharedSystemMemory) != 0;
}

static bool read_memory(IDXGIAdapter1 *card, struct memory *memory) {
    IDXGIAdapter3 *adapter = NULL;
    DXGI_ADAPTER_DESC description;
    DXGI_QUERY_VIDEO_MEMORY_INFO local;
    DXGI_QUERY_VIDEO_MEMORY_INFO other;
    MEMORYSTATUSEX status = {.dwLength = sizeof(status)};
    memset(&description, 0, sizeof(description));
    memset(&local, 0, sizeof(local));
    memset(&other, 0, sizeof(other));
    (void)IDXGIAdapter1_QueryInterface(card, &IID_IDXGIAdapter3, (void **)&adapter);
    const bool read = (adapter != NULL && SUCCEEDED(IDXGIAdapter3_GetDesc(adapter, &description)) &&
                       SUCCEEDED(IDXGIAdapter3_QueryVideoMemoryInfo(
                           adapter, 0U, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &local)) &&
                       SUCCEEDED(IDXGIAdapter3_QueryVideoMemoryInfo(
                           adapter, 0U, DXGI_MEMORY_SEGMENT_GROUP_NON_LOCAL, &other)) &&
                       GlobalMemoryStatusEx(&status) != 0) != 0;
    if (read) {
        *memory = (struct memory){
            .dedicated = description.DedicatedVideoMemory,
            .shared = description.SharedSystemMemory,
            .budget = local.Budget,
            .other_budget = other.Budget,
            .physical = status.ullTotalPhys,
            .described_alike = described_alike(adapter, &description),
        };
    }
    RELEASE(adapter);
    return read;
}

// One rule about the memory. Where windows gives a reason, a Windows with a card of its own need
// not follow the rule, and the row is left out there when it does not hold.
static void judge_memory(struct pp_test_run *run, bool holds, const char *what,
                         const char *windows) {
    if (!holds && windows != NULL && !runs_under_wine()) {
        pp_test_line(run, "dxgi: memory: %s: left out, %s", what, windows);
        return;
    }
    char text[160];
    (void)snprintf(text, sizeof text, "memory: %s", what);
    report(run, holds, text);
}

static void check_memory(struct pp_test_run *run, IDXGIFactory1 *factory) {
    IDXGIAdapter1 *card = first_card(factory);
    struct memory memory = {0U, 0U, 0U, 0U, 0U, false};
    if (card == NULL) {
        pp_test_line(run, "dxgi: memory: left out, no adapter but a software one");
        return;
    }
    const bool read = read_memory(card, &memory);
    RELEASE(card);
    report(run, read, "memory: the card describes its memory and its budgets");
    if (!read) {
        return;
    }
    pp_test_line(run, "info: physical memory: %llu MiB",
                 (unsigned long long)(memory.physical >> 20U));
    pp_test_line(run,
                 "info: the card: %llu MiB of its own, %llu MiB shared, budgets %llu MiB local "
                 "and %llu MiB other",
                 (unsigned long long)(memory.dedicated >> 20U),
                 (unsigned long long)(memory.shared >> 20U),
                 (unsigned long long)(memory.budget >> 20U),
                 (unsigned long long)(memory.other_budget >> 20U));
    judge_memory(run, memory.dedicated >= CARD_MEMORY_MIN, "the card has at least 256 MiB",
                 "this GPU has no memory of its own");
    judge_memory(run, memory.described_alike, "the four descriptions give the same sizes", NULL);
    judge_memory(run, memory.dedicated <= memory.budget, "the card's memory is within its budget",
                 "Windows keeps a part of a card's memory out of the budget");
    judge_memory(run,
                 (memory.budget >= CARD_MEMORY_MIN && memory.budget <= memory.physical / 2U) != 0,
                 "the budget is from 256 MiB to half of the physical memory",
                 "a card of its own has a budget apart from the computer's memory");
#ifdef __i386__
    judge_memory(run, memory.dedicated <= CARD_MEMORY_MAX_32,
                 "the card's memory is at most 2047 MiB",
                 "Windows gives a 32-bit program up to 3 GiB");
    judge_memory(run, memory.dedicated + memory.shared < (1ULL << 32U),
                 "the card's and the shared memory stay below 4 GiB", NULL);
#endif
}

int main(void) {
    struct pp_test_run run = {"dxgi_calls", 0U, false};
    pp_test_line(&run, "dxgi: an %s build", PP_TEST_ARCHITECTURE);
    check_device(&run);

    IDXGIFactory1 *factory = NULL;
    (void)CreateDXGIFactory1(&IID_IDXGIFactory1, (void **)&factory);
    report(&run, factory != NULL, "a factory of its own");
    if (factory != NULL) {
        check_factory(&run, factory);
        check_objects(&run, factory);
        check_window(&run, factory);
        check_displays(&run, factory);
        check_memory(&run, factory);
    }
    RELEASE(factory);
    return pp_test_finish(&run, 0);
}
