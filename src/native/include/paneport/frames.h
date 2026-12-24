// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The frame group of the host interface: the times of the presents of the session's programs
 * (C-0005 sections 2 and 3), and the frame rate cap. Version 1.12 of the interface added it.
 *
 * The host keeps the newest PP_FRAMES_CAPACITY presents in a ring. Each present has a sequence
 * number, counted from 0 over the life of the app, and the time of the host's monotonic clock at
 * which the present was reported. The runtime reports each present of a guest's swapchain through
 * the Wine bridge (report_present of paneport/wine_bridge.h); the images that the driver composes
 * of windows are not counted (docs/design/session-flow.md section 6).
 */

#ifndef PP_FRAMES_H
#define PP_FRAMES_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** How many presents the host keeps: more than two minutes at 60 frames per second. */
#define PP_FRAMES_CAPACITY 8192U

/** The largest frame rate cap that pp_frames_set_cap() takes, in frames per second. */
#define PP_FRAMES_MAX_CAP 1000U

/**
 * Copies the times of presents, the oldest first, starting at a sequence number. A reader passes
 * 0 at first, and first + count from then on.
 *
 * Thread rule: [any]. Memory: the caller owns the array and the out values. It never blocks, and
 * a present recorded during the call appears in this call or in the next.
 *
 * @param from The sequence number of the first present wanted.
 * @param times_ns An array of capacity times, in nanoseconds of a monotonic clock whose start
 *                 is not defined; or NULL when capacity is 0.
 * @param capacity How many times the array holds.
 * @param count How many times were written.
 * @param first The sequence number of the first time written, which is greater than from when
 *              the presents from from on were no longer kept; from, or the oldest kept present,
 *              when count is 0.
 * @param total How many presents were recorded since the app started.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL count, first or total, or a NULL array with a
 *         capacity.
 */
PP_EXPORT pp_status_t pp_frames_read(uint64_t from, uint64_t *times_ns, uint32_t capacity,
                                     uint32_t *count, uint64_t *first, uint64_t *total);

/**
 * Sets the frame rate cap of the session. From the next present on, the host holds the thread of a
 * guest's swapchain, before it takes the image that it presents into, until one period of the cap
 * has passed since the turn before, so that the program draws no more frames than the cap allows,
 * with any graphics API. A present that is late by less than a period does not move the ones after
 * it. The times that pp_frames_read() gives are those at which the presents went out. Version 1.19
 * added it.
 *
 * The app chooses a cap that divides the refresh rate of the screen, which the host does not
 * check (docs/design/graphics-dxmt.md section 5). A cap holds until the next call, across sessions.
 *
 * Thread rule: [any]. Memory: none.
 *
 * @param frames_per_second The cap, at most PP_FRAMES_MAX_CAP; or 0 for none, as at the start.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a larger cap.
 */
PP_EXPORT pp_status_t pp_frames_set_cap(uint32_t frames_per_second);

/**
 * Tells how the host paces the session's presents now: under the session's own cap if one is set,
 * and otherwise under the heat cap of pp_frames_set_heat_caps() for the thermal state that the
 * governor's limit answers (docs/design/memory.md section 4). The governor never raises the
 * session's cap, and it never slows the session below it either. Version 1.20 added the function,
 * and version 1.25 the heat caps and this rule.
 *
 * Thread rule: [any]. Memory: the caller owns the out values. It never blocks.
 *
 * @param effective The cap that counts now, in frames per second; 0 for none.
 * @param thermal The heat cap of the thermal state now, in any state and also while the session's
 * own cap paces; 0 for none.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL effective or thermal.
 */
PP_EXPORT pp_status_t pp_frames_get_cap(uint32_t *effective, uint32_t *thermal);

/**
 * Sets the heat caps: the frame rate cap that applies in each thermal state. A session without a
 * cap of its own is paced to the cap of the state that the governor's limit answers: a hotter state
 * at once, a cooler one after the device has stayed cooler for a minute. A session with a cap of
 * its own (pp_frames_set_cap()) keeps it, whatever the heat caps say. The new caps take effect at
 * once for the state that the limit answers now, and hold until the next call, across sessions.
 * Until the first call they are 0, 0, 40 and 30. Version 1.25 added it.
 *
 * While the host is not initialized, before pp_init() and after pp_shutdown(), the caps are only
 * stored: nothing reads the thermal state then, so no heat cap paces, and pp_init() starts with
 * them.
 *
 * Thread rule: [any], before and during a session. Memory: none.
 *
 * @param nominal The cap in the nominal state, at most PP_FRAMES_MAX_CAP; 0 for none.
 * @param fair The cap in the fair state, not above nominal's.
 * @param serious The cap in the serious state, not above fair's.
 * @param critical The cap in the critical state, not above serious's.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a cap above PP_FRAMES_MAX_CAP, or for a hotter state's
 * cap above a cooler one's, where 0 counts as the highest. Nothing changes then.
 */
PP_EXPORT pp_status_t pp_frames_set_heat_caps(uint32_t nominal, uint32_t fair, uint32_t serious,
                                              uint32_t critical);

PP_EXTERN_C_END

#endif /* PP_FRAMES_H */
