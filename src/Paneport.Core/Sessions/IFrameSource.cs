// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// The times of the presents that the host keeps (<c>pp_frames_read</c>) and the pace that it holds
/// them to (<c>pp_frames_get_cap</c>). The iOS head implements it over Paneport.Interop.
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
}

/// <summary>The frame rate limit of a running session.</summary>
/// <param name="FramesPerSecond">The limit that counts, or 0 for none.</param>
/// <param name="ThermalFramesPerSecond">
/// The limit that the host's governor sets while the device is hot, or 0 for none
/// (docs/design/memory.md section 4).
/// </param>
public readonly record struct FrameLimit(int FramesPerSecond, int ThermalFramesPerSecond)
{
    /// <summary>
    /// Gets the title's own cap, or 0 for none. The host does not report it; <see cref="SessionMonitor"/>
    /// adds it from the session's config.
    /// </summary>
    public int TitleFramesPerSecond { get; init; }

    /// <summary>
    /// Gets whether the heat of the device, and not the title's own cap, sets the limit. A title that holds
    /// itself to the same rate is not limited by the heat.
    /// </summary>
    public bool IsThermal => ThermalFramesPerSecond > 0
        && FramesPerSecond == ThermalFramesPerSecond
        && (TitleFramesPerSecond == 0 || TitleFramesPerSecond > ThermalFramesPerSecond);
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
