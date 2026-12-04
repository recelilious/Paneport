// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// What a read of the present times gave (<c>pp_frames_read</c>, version 1.11 of the interface).
/// </summary>
/// <param name="Count">How many times were written.</param>
/// <param name="First">The sequence number of the first time written.</param>
/// <param name="Total">How many presents were recorded since the app started.</param>
public readonly record struct HostFrameRead(int Count, ulong First, ulong Total)
{
    /// <summary>Gets the sequence number to read from next.</summary>
    public ulong Next => First + (ulong)Count;
}
