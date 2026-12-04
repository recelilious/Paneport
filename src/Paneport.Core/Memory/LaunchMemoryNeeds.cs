// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Memory;

/// <summary>The memory that a launch needs, part by part, in bytes.</summary>
/// <param name="FootprintBytes">The app's footprint when the check ran.</param>
/// <param name="JitPoolBytes">The JIT pool that the launch will still request; 0 when it is mapped and so in the footprint.</param>
/// <param name="SessionStartBytes">What the session itself adds before the game's first process starts.</param>
/// <param name="EstimateBytes">The title's memory estimate (<c>memoryEstimateMiB</c>, C-0008 section 2).</param>
/// <param name="MarginBytes">The safety margin.</param>
public readonly record struct LaunchMemoryNeeds(
    ulong FootprintBytes, ulong JitPoolBytes, ulong SessionStartBytes, ulong EstimateBytes, ulong MarginBytes)
{
    /// <summary>Gets the sum of the parts.</summary>
    public ulong TotalBytes => FootprintBytes + JitPoolBytes + SessionStartBytes + EstimateBytes + MarginBytes;
}
