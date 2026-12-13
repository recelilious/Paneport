// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>A mapping that a scan found writable and executable by its current protection.</summary>
/// <param name="Address">Where the mapping starts.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="Protection">Its current protection as <c>rwx</c>, with a dash for each bit that is not set.</param>
/// <param name="MaximumProtection">The most that the system would allow it, in the same form.</param>
public readonly record struct HostRegionRange(ulong Address, ulong Size, string Protection, string MaximumProtection);

/// <summary>
/// What <see cref="HostTestExports.ScanRegions"/> saw: one walk of every region of the process
/// (<c>pp_test_scan_regions</c>).
/// </summary>
/// <param name="Regions">How many regions the walk saw.</param>
/// <param name="Findings">How many of them are writable and executable by their current protection; the true count, also past the capacity.</param>
/// <param name="Ranges">The first findings in address order, as many as the capacity allowed.</param>
/// <param name="MaximumAllowsBoth">How many regions have a maximum protection that allows both, a measure and no finding.</param>
/// <param name="MaximumAllowsBothBytes">The size of those regions in bytes.</param>
public sealed record HostRegionScan(
    ulong Regions,
    ulong Findings,
    IReadOnlyList<HostRegionRange> Ranges,
    ulong MaximumAllowsBoth,
    ulong MaximumAllowsBothBytes);
