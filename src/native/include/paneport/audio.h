// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The audio group of the host interface (C-0005 section 2), which version 1.13 added: the app
 * owns the audio session, and tells the host when iOS interrupts it and when the interruption
 * ends, so that the Wine fork's audio driver stops its output and starts it again. The host
 * keeps the value and tells the fork through the bridge (paneport/wine_bridge.h,
 * get_audio_active and set_audio_handler).
 */

#ifndef PP_AUDIO_H
#define PP_AUDIO_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/**
 * Pauses or resumes the audio of the session. Audio is active when the host starts. When the
 * call changes the value, the host calls the fork's audio handler on the calling thread before
 * the call returns; a call with the value that is already in force changes nothing and calls no
 * handler. A value may be set with or without a session, and a session reads what is set.
 *
 * Thread rule: [main], and it needs a running host (pp_init()).
 *
 * @param active 1 to resume, 0 to pause.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for another value; PP_E_WRONG_THREAD elsewhere than on
 *         the main thread; PP_E_NOT_INITIALIZED without a running host. A call that fails
 *         changes nothing and calls no handler.
 */
PP_EXPORT pp_status_t pp_audio_set_active(uint8_t active);

PP_EXTERN_C_END

#endif /* PP_AUDIO_H */
