// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// What the canary of the memory tier saw, as <c>pp_test_memory_tier_canary</c> reports it
/// (docs/design/memory.md section 9). Sizes are in bytes.
/// </summary>
/// <param name="Commits">The commits that went to the tier, of 64 MiB at most.</param>
/// <param name="Bytes">The bytes written through the tier.</param>
/// <param name="MismatchedPages">The pages of 16 KiB in which a word did not read back what was written.</param>
/// <param name="FootprintBeforeBytes">The app's footprint before the first commit.</param>
/// <param name="FootprintFilledBytes">The app's footprint with every byte written.</param>
/// <param name="FootprintAfterBytes">The app's footprint after every page was given back.</param>
/// <param name="AllocatedBytes">What the tier's file took on the volume with every byte written.</param>
/// <param name="MappedAfterBytes">What the tier still backed afterwards: 0 when all went back.</param>
public readonly record struct TierCanaryResult(
    uint Commits,
    ulong Bytes,
    ulong MismatchedPages,
    ulong FootprintBeforeBytes,
    ulong FootprintFilledBytes,
    ulong FootprintAfterBytes,
    ulong AllocatedBytes,
    ulong MappedAfterBytes)
{
    /// <summary>
    /// Gets how much the footprint grew while the bytes were written, or 0 when it did not grow.
    /// </summary>
    public ulong FootprintGrowthBytes =>
        FootprintFilledBytes > FootprintBeforeBytes ? FootprintFilledBytes - FootprintBeforeBytes : 0;

    /// <summary>
    /// Gets whether the tier passed: the footprint was read before and with every byte written, it
    /// grew by less than an eighth of the bytes written, every page read back, and nothing stayed
    /// in the tier (the L6 brief, M6.3). A footprint of 0 means that the system did not report it.
    /// </summary>
    public bool Passed =>
        Bytes > 0
        && FootprintBeforeBytes > 0
        && FootprintFilledBytes > 0
        && FootprintGrowthBytes < Bytes / 8
        && MismatchedPages == 0
        && MappedAfterBytes == 0;
}
