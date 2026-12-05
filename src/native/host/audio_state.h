// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The audio group of paneport/audio.h and the audio members of the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). audio.c keeps whether audio is active and
// calls the fork's audio handler when that changes. session.c puts the two bridge functions into
// its table.

#ifndef PANEPORT_HOST_AUDIO_STATE_H
#define PANEPORT_HOST_AUDIO_STATE_H

#include <stdint.h>

#include "paneport/wine_bridge.h"

// The bridge's get_audio_active: 1 while audio is active, else 0. Any thread, also inside the
// audio handler.
uint32_t pp_audio_bridge_get_active(void);

// The bridge's set_audio_handler: sets or, with NULL, removes the handler, and returns once no
// call of the replaced handler is running. Any thread, except inside the handler, which gets
// PP_WINE_E_BUSY. Returns PP_WINE_OK or PP_WINE_E_BUSY.
int32_t pp_audio_bridge_set_handler(pp_wine_audio_handler_t handler, void *user_data);

#endif // PANEPORT_HOST_AUDIO_STATE_H
