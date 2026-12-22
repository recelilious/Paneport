// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The display group of paneport/display.h and the display members of the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). display.c keeps the attached layer and its
// values, and calls the fork's display handler. session.c puts the two bridge functions into its
// table, and pp_shutdown detaches a layer that is still attached.

#ifndef PANEPORT_HOST_DISPLAY_STATE_H
#define PANEPORT_HOST_DISPLAY_STATE_H

#include <stdint.h>

#include "paneport/wine_bridge.h"

// The bridge's get_display: copies the display into the caller's struct. Any thread, also inside
// the display handler. Returns PP_WINE_OK, or PP_WINE_E_INVALID_ARGUMENT for NULL or a
// struct_size below the struct of bridge version 3.
int32_t pp_display_bridge_get(pp_wine_display_t *display);

// Returns the refresh rate of the attached layer's screen in hertz, rounded; 0 while no layer is
// attached. Any thread, also inside the display handler.
uint32_t pp_display_refresh_rate(void);

// The bridge's set_display_handler: sets or, with NULL, removes the handler, and returns once no
// call of the replaced handler is running. Any thread, except inside the handler, which gets
// PP_WINE_E_BUSY. Returns PP_WINE_OK or PP_WINE_E_BUSY.
int32_t pp_display_bridge_set_handler(pp_wine_display_handler_t handler, void *user_data);

// Detaches the layer if one is attached, as pp_display_detach does, and calls the handler. The
// main thread; the caller is pp_shutdown, once it has checked its own conditions.
void pp_display_detach_for_shutdown(void);

#endif // PANEPORT_HOST_DISPLAY_STATE_H
