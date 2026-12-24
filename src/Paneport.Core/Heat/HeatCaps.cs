// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Sessions;

namespace Paneport.Core.Heat;

/// <summary>
/// The frame rate cap of each thermal state, as the host takes them (<c>pp_frames_set_heat_caps</c>).
/// Each is in frames per second, with 0 for no cap.
/// </summary>
/// <param name="Nominal">The cap in the nominal state.</param>
/// <param name="Fair">The cap in the fair state.</param>
/// <param name="Serious">The cap in the serious state.</param>
/// <param name="Critical">The cap in the critical state.</param>
public readonly record struct HeatCaps(int Nominal, int Fair, int Serious, int Critical)
{
    /// <summary>Gets the cap of a thermal state.</summary>
    /// <param name="state">The state.</param>
    public int For(ThermalState state) => state switch
    {
        ThermalState.Nominal => Nominal,
        ThermalState.Fair => Fair,
        ThermalState.Serious => Serious,
        _ => Critical,
    };

    /// <summary>
    /// Raises each cap to at least a rate. No cap stays no cap, and a cap that reaches the screen's rate
    /// becomes none.
    /// </summary>
    /// <param name="rate">The rate, in frames per second.</param>
    /// <param name="refreshRate">The screen's refresh rate, in Hz, or 0 when it is not known.</param>
    public HeatCaps AtLeast(int rate, double refreshRate) => new(
        Raised(Nominal, rate, refreshRate),
        Raised(Fair, rate, refreshRate),
        Raised(Serious, rate, refreshRate),
        Raised(Critical, rate, refreshRate));

    private static int Raised(int cap, int rate, double refreshRate)
    {
        var raised = cap == 0 ? 0 : Math.Max(cap, rate);
        var unlimited = GameGraphics.RateIsKnown(refreshRate) ? raised >= refreshRate : raised >= HeatPoints.Maximum;
        return unlimited ? 0 : raised;
    }
}
