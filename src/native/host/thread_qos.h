// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The class of service of the threads that run the Wine runtime (L6, S6.6.4;
// docs/design/native-host.md section 13): a table with one row for each thread role. A class tells
// the scheduler how soon a thread's work should run, and on an iPhone it decides whether the
// thread may use the performance cores. The host sets a class on the thread itself, as the thread
// starts: the wineserver's in each thread that the bridge's start_thread makes, and a guest
// thread's in the bridge's mark_thread, which each thread of the runtime calls on itself.

#ifndef PANEPORT_HOST_THREAD_QOS_H
#define PANEPORT_HOST_THREAD_QOS_H

#include <stdbool.h>

#include "platform.h"

// The roles that have a class. The host cannot tell the render threads from other guest threads,
// so they start with the guest row's class, and the Wine fork gives them the highest one when they
// raise their Windows priority (docs/design/native-host.md section 13).
typedef enum pp_qos_role_t {
    // The threads that start_thread makes for the runtime. The fork starts two: wine.server runs
    // the wineserver, whose answer every Win32 call of every guest thread waits for, and
    // wine.reaper takes away what an ended process leaves. The first gives the role its name and
    // its class. The second sleeps until a process ends.
    PP_QOS_ROLE_WINESERVER = 0,
    // A thread that marks itself through mark_thread, whether as a guest thread or as a
    // translator thread: the threads that run the game's code.
    PP_QOS_ROLE_GUEST,
    PP_QOS_ROLE_COUNT,
} pp_qos_role_t;

// Returns the class that the role's threads get, or PP_QOS_UNSPECIFIED for a value that is no
// role.
pp_qos_class_t pp_thread_qos_class_of(pp_qos_role_t role);

// Returns how a log line names the role's threads, such as "the wineserver", or "an unknown
// role" for a value that is no role.
const char *pp_thread_qos_role_name(pp_qos_role_t role);

// Returns how a log line names the class, such as "user-interactive", or "unknown" for a value
// that is no class.
const char *pp_thread_qos_class_name(pp_qos_class_t qos);

// Gives the calling thread the class of its role and returns whether the system accepted it. A
// class is a hint, so a refusal fails nothing; the first call of each role logs what it got, at
// the level PP_LOG_INFO, or the refusal at PP_LOG_WARNING. A game starts many threads, and the
// host runs one session for each launch, so a role is logged once for the process.
bool pp_thread_qos_apply(pp_qos_role_t role);

#endif // PANEPORT_HOST_THREAD_QOS_H
