// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>
/// The frame rate cap of each thermal state, as the host takes them (<c>pp_frames_set_heat_caps</c>).
/// Each is in frames per second, with 0 for no cap.
/// </summary>
/// <param name="Nominal">The cap in the nominal state.</param>
/// <param name="Fair">The cap in the fair state.</param>
/// <param name="Serious">The cap in the serious state.</param>
/// <param name="Critical">The cap in the critical state.</param>
public readonly record struct HeatCaps(int Nominal, int Fair, int Serious, int Critical);
