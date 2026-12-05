// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// The times of the presents that the host keeps (<c>pp_frames_read</c>). The iOS head implements it
/// over Paneport.Interop.
/// </summary>
public interface IFrameSource
{
    /// <summary>Copies the times of presents from a sequence number on, the oldest first.</summary>
    /// <param name="from">The first sequence number wanted.</param>
    /// <param name="timesNs">Receives the times, in nanoseconds of a monotonic clock.</param>
    /// <returns>How many were copied, from which number, and how many presents there were.</returns>
    /// <exception cref="Hosting.NativeHostException">The host refused the call.</exception>
    FrameRead Read(ulong from, ulong[] timesNs);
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
