// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The few calls whose spelling differs between systems. The host builds for Apple platforms
// only, so platform_darwin.c is the one implementation.

#ifndef PANEPORT_HOST_PLATFORM_H
#define PANEPORT_HOST_PLATFORM_H

#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// Returns the system's identifier of the calling thread, as log lines carry it.
uint64_t pp_platform_thread_id(void);

// Returns whether the calling thread is the process's main thread.
bool pp_platform_is_main_thread(void);

// Names the calling thread, for debuggers and crash reports.
void pp_platform_name_thread(const char *name);

// Waits on condition with mutex held for at most milliseconds, on a clock that a change of the
// system's time does not move. It may return early.
void pp_platform_wait_relative(pthread_cond_t *condition, pthread_mutex_t *mutex,
                               uint32_t milliseconds);

// Reads the device's model identifier, the system's hw.machine value, into buffer when it fits,
// NUL-terminated. Sets *needed to the bytes it takes with its NUL, and returns false when the
// system does not report it.
bool pp_platform_device_model(char *buffer, size_t size, size_t *needed);

// Frees the blocks of [offset, offset + length) of the open file, which keeps its length and
// reads zeros there afterwards. Both are multiples of the file system's block size. Returns false
// when the system refuses, as a file system without the call does.
bool pp_platform_punch_hole(int file, uint64_t offset, uint64_t length);

// Reads the app's footprint as the system charges it against the memory limit, phys_footprint,
// into *bytes. Returns false when the system does not report it. Unlike the memory budget, it
// never reads the stub of the macOS test builds.
bool pp_platform_footprint(uint64_t *bytes);

// Reads how many bytes the image whose Mach-O header lies at header takes in memory, from the
// header to the end of its last segment, into *size. Returns false when header is not the header of
// a 64-bit image or the image has no segment. Test builds use it to place an address in an image.
bool pp_platform_image_extent(const void *header, uint64_t *size);

// The classes of service that the system gives a thread: the host's names for the QOS_CLASS_
// values of Apple's pthread/qos.h. The scheduler runs the work of a higher class sooner, and a
// phone lets the two highest use its performance cores. The values rise with the class.
// PP_QOS_UNSPECIFIED is what a read reports for a thread that has no class, never one to ask for.
typedef enum pp_qos_class_t {
    PP_QOS_UNSPECIFIED = 0,
    PP_QOS_BACKGROUND,
    PP_QOS_UTILITY,
    PP_QOS_DEFAULT,
    PP_QOS_USER_INITIATED,
    PP_QOS_USER_INTERACTIVE,
} pp_qos_class_t;

// Gives the calling thread the class, with relative priority 0, which is the highest within the
// class, and the threads that it creates after that inherit it. Returns false when the class is
// PP_QOS_UNSPECIFIED or the system refuses.
bool pp_platform_set_thread_qos(pp_qos_class_t qos);

// Reads the class that the calling thread asked for, or PP_QOS_UNSPECIFIED when it has none that
// this list holds.
pp_qos_class_t pp_platform_thread_qos(void);

#endif // PANEPORT_HOST_PLATFORM_H
