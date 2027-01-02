// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The small address map of the harness's child, and the phone's beside it
// (docs/design/runtime-macos-harness.md section 5.6). The map of an iOS app may end at 63 GiB,
// which leaves it about 59 GiB above the page zero, and no supported call makes the map of a macOS
// process end early. So the child stands in for it: before it starts the native host, it maps
// inaccessible memory over every free range from its limit up, after which neither the host nor the
// runtime can place anything there, and it tells the session that its addresses end at the limit.
// The limit is 512 GiB and not 63: on the macOS runner under 1 GiB is free below 448 GiB, most of
// which the system keeps for its shared cache of libraries and for itself, so a map that ends at
// 512 GiB, with 64 GiB above that, has about as many free addresses as the map of an iOS app. What
// was mapped above before, such as a zone of the allocator, stays. It does not reproduce where iOS
// places the app, the system's libraries and the heaps.
//
// The phone's map is the small one with the budget that the fork takes by default on the phone,
// whose map ends at 512 GiB too: a window of 24 GiB instead of 8. It has the phone's end and budget
// and not its free addresses, of which the phone had about 64 GiB before a session and the runner
// has about 40.

#ifndef PP_HARNESS_ADDRESS_MAP_H
#define PP_HARNESS_ADDRESS_MAP_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// Where the small and the phone's map end, 512 GiB.
#define PP_ADDRESS_MAP_SMALL_LIMIT (UINT64_C(512) * 1024U * 1024U * 1024U)

// The budget of the session's window of addresses in the small map: 8 GiB, the Wine fork's
// default for a map of up to 64 GiB.
#define PP_ADDRESS_MAP_SMALL_BUDGET (UINT64_C(8) * 1024U * 1024U * 1024U)

// The budget of the session's window in the phone's map: 24 GiB, the Wine fork's default for a
// map of more than 64 GiB, which the phone's is.
#define PP_ADDRESS_MAP_PHONE_BUDGET (UINT64_C(24) * 1024U * 1024U * 1024U)

// The budget that the planted map gives the session's window: every address below the limit,
// as the fork reserved every free range before M4.4.
#define PP_ADDRESS_MAP_UNBOUNDED_BUDGET PP_ADDRESS_MAP_SMALL_LIMIT

// How much of the addresses below the limit a session must leave free in the small map: 16 GiB,
// far less than the bounded window leaves and far more than an unbounded one does.
#define PP_ADDRESS_MAP_MIN_FREE (UINT64_C(16) * 1024U * 1024U * 1024U)

// The same for the phone's map: 8 GiB. Its window takes 16 GiB more than the small map's, whose
// sessions left 28.8 to 29.3 GiB free (run 46508337987), so about 13 GiB are left, and its first
// run left 12.8 (run 53103810801): the small map's 16 GiB would fail every healthy session. 8 GiB
// leaves 5 GiB for what differs from run to run and is twice the 4 GiB that the fork itself keeps
// free for the host.
#define PP_ADDRESS_MAP_PHONE_MIN_FREE (UINT64_C(8) * 1024U * 1024U * 1024U)

// The maps that "--address-map" names.
typedef enum pp_address_map_kind_t {
    // None: the process's own map.
    PP_ADDRESS_MAP_FULL = 0,
    // "small": nothing free from the limit up, and the session told so.
    PP_ADDRESS_MAP_SMALL,
    // "small-unbounded": the small map with a budget of all its addresses for the session's
    // window, the planted case, which the session's start must refuse.
    PP_ADDRESS_MAP_SMALL_UNBOUNDED,
    // "phone": the small map with the phone's budget for the session's window.
    PP_ADDRESS_MAP_PHONE,
} pp_address_map_kind_t;

// Reads the value of "--address-map"; NULL is the full map. Returns false for an unknown name.
bool pp_address_map_kind(const char *name, pp_address_map_kind_t *kind);

// Where the default base of a 64-bit Windows program lies, which a program without relocations
// needs.
#define PP_ADDRESS_MAP_IMAGE_BASE UINT64_C(0x140000000)

// The size and the alignment of the addresses of a 32-bit program, its window (docs/design/
// wow64.md).
#define PP_ADDRESS_MAP_WINDOW_SIZE UINT64_C(0x100000000)

// Maps one inaccessible page at the image base. *was_taken says whether something of the process,
// such as a heap that the system placed there, had the page already, which serves as well. Returns
// false, with a message in error, when the system refuses the page for another reason. The child's
// main thread, before pp_init.
bool pp_address_map_take_image_base(bool *was_taken, char *error, size_t error_size);

// Maps one inaccessible page into every free range of a window's size that starts at a multiple of
// that size, and into every such range that something fills in part, since that may be unmapped
// later; adds the number of pages to *pages. A range that starts below the map's own start, which
// macOS moves up with the executable, counts as taken. Returns false, with a message in error, when
// the system does not say where the map ends or refuses a mapping for another reason. The child's
// main thread, before pp_init.
bool pp_address_map_take_windows(uint64_t *pages, char *error, size_t error_size);

// Maps inaccessible memory over every free range from limit up to the end of the task's map,
// and adds the bytes that it mapped to *blocked. Returns false, with a message in error, when
// the system does not say where the map ends or refuses a mapping. The child's main thread,
// before pp_init.
bool pp_address_map_block(uint64_t limit, uint64_t *blocked, char *error, size_t error_size);

#endif
