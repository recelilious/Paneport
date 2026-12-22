// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "thread_qos.h"

#include <stdatomic.h>
#include <stddef.h>

#include "log.h"
#include "paneport/host.h"
#include "platform.h"

// One row of the table: how the log names the role's threads and the class that they get.
//
// The wineserver gets the highest class because it answers every Win32 call that a guest thread
// makes, and it works in short bursts, so its class costs little energy. The guest threads get the
// next one: the busiest of them, the one that draws the frames, needs the performance cores, and
// the host cannot tell it from a worker thread. The highest class is for the thread that the
// player sees respond, and that rule would put every worker of a game on it. So a guest thread
// gets that class only from the Wine fork, when it raises its Windows priority. Both classes are
// first values, to be measured on a device.
typedef struct role_row_t {
    const char *name;
    pp_qos_class_t qos;
} role_row_t;

static const role_row_t k_roles[PP_QOS_ROLE_COUNT] = {
    [PP_QOS_ROLE_WINESERVER] = {"the wineserver", PP_QOS_USER_INTERACTIVE},
    [PP_QOS_ROLE_GUEST] = {"the guest threads", PP_QOS_USER_INITIATED},
};

static const char *const k_class_names[] = {
    [PP_QOS_UNSPECIFIED] = "unspecified",
    [PP_QOS_BACKGROUND] = "background",
    [PP_QOS_UTILITY] = "utility",
    [PP_QOS_DEFAULT] = "default",
    [PP_QOS_USER_INITIATED] = "user-initiated",
    [PP_QOS_USER_INTERACTIVE] = "user-interactive",
};

// Whether the line of a role is out, set by the first thread that gets the role's class.
static atomic_bool s_logged[PP_QOS_ROLE_COUNT];

static bool is_role(pp_qos_role_t role) { return (unsigned)role < (unsigned)PP_QOS_ROLE_COUNT; }

pp_qos_class_t pp_thread_qos_class_of(pp_qos_role_t role) {
    if (!is_role(role)) {
        return PP_QOS_UNSPECIFIED;
    }
    return k_roles[role].qos;
}

const char *pp_thread_qos_role_name(pp_qos_role_t role) {
    if (!is_role(role)) {
        return "an unknown role";
    }
    return k_roles[role].name;
}

const char *pp_thread_qos_class_name(pp_qos_class_t qos) {
    const size_t count = sizeof k_class_names / sizeof k_class_names[0];
    if ((unsigned)qos >= count) {
        return "unknown";
    }
    return k_class_names[qos];
}

// Says what a role got, or that the system refused it, and returns what the log answered.
static pp_status_t log_role(const role_row_t *row, bool applied) {
    if (applied) {
        return pp_log(PP_LOG_INFO, "The thread class of %s is %s.", row->name,
                      pp_thread_qos_class_name(row->qos));
    }
    return pp_log(PP_LOG_WARNING, "The system refused the thread class of %s, %s.", row->name,
                  pp_thread_qos_class_name(row->qos));
}

bool pp_thread_qos_apply(pp_qos_role_t role) {
    if (!is_role(role)) {
        return false;
    }
    const bool applied = pp_platform_set_thread_qos(k_roles[role].qos);
    // The first thread of a role takes the line, so that two threads do not both say it. When the
    // log refuses the line, because its queue is full or it is not running, the thread gives the
    // line back, and the next thread of the role says it. The two threads of the wineserver's
    // role start one right after the other, so its line may stay unsaid.
    if (!atomic_exchange(&s_logged[role], true) && log_role(&k_roles[role], applied) != PP_OK) {
        atomic_store(&s_logged[role], false);
    }
    return applied;
}
