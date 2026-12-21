// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// winemetal_guard.exe: one Objective-C exception through the guard of DXMT's Unix side. The
// program loads winemetal.dll and asks it for the list of Metal devices, an NSArray, and then for
// the object at an index past the end of that list. On the Unix side that makes
// -[NSArray objectAtIndex:] raise NSRangeException, which the fork's guarded_unix_call catches
// and logs on the standard error with the name of the call before it returns STATUS_UNSUCCESSFUL.
// The program shows that the process lives on: it prints that it survived and exits with 0. The
// harness's case checks the guard's line in the error output.
//
// The value that the failed call returns is never used. After a failed call the PE thunk may
// hand back a value that nothing wrote, so the program neither prints it nor passes it on. The
// declarations below are those of winemetal.h for the three exports and the release function that
// the program needs; the program links no import library and finds them with GetProcAddress.
//
// The case holds for a build of winemetal.dll without assertions only (NDEBUG): a build with them
// asserts in the PE thunk on the failed call, and the program ends there.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include <windows.h>

#include "test_output.h"

// An object that the Unix side owns, as winemetal.h names it.
typedef uint64_t obj_handle_t;

typedef obj_handle_t (*copy_all_devices_function)(void);
typedef uint64_t (*array_count_function)(obj_handle_t array);
typedef obj_handle_t (*array_object_function)(obj_handle_t array, uint64_t index);
typedef void (*object_release_function)(obj_handle_t object);

// How far past the end of the list the program asks. Any index at or past the count raises.
#define PP_GUARD_PAST_THE_END 100U

// The exports that the program calls, found in the library.
struct winemetal_exports {
    copy_all_devices_function copy_all_devices;
    array_count_function array_count;
    array_object_function array_object;
    object_release_function object_release;
};

typedef void (*any_function)(void);

static any_function find_export(HMODULE library, const char *name) {
    return (any_function)GetProcAddress(library, name);
}

// Loads the library and finds its exports. Returns whether they are all there.
static bool load_exports(struct pp_test_run *run, struct winemetal_exports *exports) {
    HMODULE library = LoadLibraryA("winemetal.dll");
    if (!pp_test_check(run, library != NULL, "winemetal.dll loads")) {
        return false;
    }
    exports->copy_all_devices =
        (copy_all_devices_function)find_export(library, "WMTCopyAllDevices");
    exports->array_count = (array_count_function)find_export(library, "NSArray_count");
    exports->array_object = (array_object_function)find_export(library, "NSArray_object");
    exports->object_release = (object_release_function)find_export(library, "NSObject_release");
    bool all_found = false;
    if (exports->copy_all_devices != NULL && exports->array_count != NULL &&
        exports->array_object != NULL && exports->object_release != NULL) {
        all_found = true;
    }
    return pp_test_check(run, all_found,
                         "winemetal.dll exports WMTCopyAllDevices, NSArray_count, NSArray_object "
                         "and NSObject_release");
}

int main(void) {
    struct pp_test_run run = {"winemetal_guard", 0U, false};
    pp_test_line(&run, "winemetal_guard: an %s build", PP_TEST_ARCHITECTURE);
    struct winemetal_exports exports = {NULL, NULL, NULL, NULL};
    if (!load_exports(&run, &exports)) {
        return pp_test_finish(&run, 0);
    }
    pp_test_line(&run, "winemetal_guard: winemetal.dll loaded with its exports");

    obj_handle_t devices = exports.copy_all_devices();
    if (!pp_test_check(&run, devices != 0U, "WMTCopyAllDevices returns a list")) {
        return pp_test_finish(&run, 0);
    }
    uint64_t count = exports.array_count(devices);
    pp_test_line(&run, "winemetal_guard: got the list of devices");

    // The call under test. The return value is not used: see the top of the file.
    (void)exports.array_object(devices, count + PP_GUARD_PAST_THE_END);
    pp_test_line(&run, "winemetal_guard: survived the call that raised an exception");

    // The list is still usable: the guard left the Unix side's state intact.
    (void)pp_test_check(&run, exports.array_count(devices) == count,
                        "the list holds the same number of devices after the exception");
    exports.object_release(devices);
    pp_test_line(&run, "winemetal_guard: released the list");
    return pp_test_finish(&run, 0);
}
