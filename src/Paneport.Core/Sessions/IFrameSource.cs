// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;

namespace Paneport.Core.Sessions;

/// <summary>
/// The times of the presents that the host keeps (<c>pp_frames_read</c>), the pace that it holds them
/// to (<c>pp_frames_get_cap</c>) and the caps of the thermal states that it paces by
/// (<c>pp_frames_set_heat_caps</c>). The iOS head implements it over Paneport.Interop.
/// </summary>
public interface IFrameSource
{
    /// <summary>Copies the times of presents from a sequence number on, the oldest first.</summary>
    /// <param name="from">The first sequence number wanted.</param>
    /// <param name="timesNs">Receives the times, in nanoseconds of a monotonic clock.</param>
    /// <returns>How many were copied, from which number, and how many presents there were.</returns>
    /// <exception cref="Hosting.NativeHostException">The host refused the call.</exception>
    FrameRead Read(ulong from, ulong[] timesNs);

    /// <summary>Reads the frame rate limit that is in force.</summary>
    /// <returns>The limit.</returns>
    /// <exception cref="Hosting.NativeHostException">The host refused the call, or is too old for it.</exception>
    FrameLimit ReadLimit();

    /// <summary>
    /// Sets which frame rate cap applies in each thermal state. A session with a cap of its own keeps that.
    /// </summary>
    /// <param name="caps">The caps.</param>
    /// <exception cref="Hosting.NativeHostException">The host refused the call, or is too old for it.</exception>
    void SetHeatCaps(HeatCaps caps);
}

/// <summary>The frame rate limit of a running session.</summary>
/// <param name="FramesPerSecond">The limit that counts, or 0 for none.</param>
/// <param name="ThermalFramesPerSecond">
/// The heat cap of the thermal state now, or 0 for none (docs/design/memory.md section 4).
/// </param>
public readonly record struct FrameLimit(int FramesPerSecond, int ThermalFramesPerSecond)
{
    /// <summary>
    /// Gets the title's own cap, or 0 for none. The host does not report it; <see cref="SessionMonitor"/>
    /// adds it from the session's config.
    /// </summary>
    public int TitleFramesPerSecond { get; init; }

    /// <summary>
    /// Gets whether the heat cap, and not the title's own cap, sets the limit. The title's own cap goes
    /// before the heat cap, so a title that has one is never limited by it.
    /// </summary>
    public bool IsHeatCap => TitleFramesPerSecond == 0 && ThermalFramesPerSecond > 0
        && FramesPerSecond == ThermalFramesPerSecond;

    /// <summary>
    /// Gets whether the heat cap is that of a hot phone, serious or critical, or is still held after one.
    /// <see cref="SessionMonitor"/> adds it, from the thermal state and the caps that it set.
    /// </summary>
    public bool IsHot { get; init; }

    /// <summary>
    /// Gets whether the rate that the game holds by itself keeps the heat cap above the preset's.
    /// <see cref="SessionMonitor"/> adds it.
    /// </summary>
    public bool IsOwnRate { get; init; }
}

/// <summary>What a read of present times gave.</summary>
/// <param name="Count">How many times were written.</param>
/// <param name="First">The sequence number of the first time written.</param>
/// <param name="Total">How many presents there were.</param>
public readonly record struct FrameRead(int Count, ulong First, ulong Total)
{
    /// <summary>Gets the sequence number to read from next.</summary>
    public ulong Next => First + (ulong)Count;
}
