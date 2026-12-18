// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What pp_init records for the ownership check of test builds (signal_ownership.c): the actions
// that the runtime's signals had, and the exception ports of signal_ports.h. Test builds only.

#ifndef PANEPORT_HOST_SIGNAL_OWNERSHIP_H
#define PANEPORT_HOST_SIGNAL_OWNERSHIP_H

#include "paneport/common.h"

// Records the actions of SIGUSR1, SIGTERM, SIGPIPE, SIGINT and SIGQUIT and the exception ports
// as pp_init found them. pp_signals_install calls it once the dispatcher is in place, on the
// thread that calls pp_init. Returns PP_OK, or PP_E_SYSTEM with the message set; nothing stays
// recorded on an error.
pp_status_t pp_signal_ownership_record(void);

// Forgets what pp_signal_ownership_record kept and gives back the rights that it holds.
void pp_signal_ownership_forget(void);

#endif // PANEPORT_HOST_SIGNAL_OWNERSHIP_H
