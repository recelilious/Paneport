// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// One scan of the process's memory regions (S5.0.1). A finding is a mapping whose current
/// protection is both writable and executable (C-0012 section 3). A mapping whose maximum
/// protection allows both is a measure and no finding.
/// </summary>
/// <param name="Regions">How many regions the scan saw.</param>
/// <param name="Findings">How many of them are findings.</param>
/// <param name="Ranges">The findings' ranges, the first ones when there are more than the scanner keeps.</param>
/// <param name="MaximumAllowsBoth">How many regions have a maximum protection that allows both.</param>
/// <param name="MaximumAllowsBothBytes">The size of those regions in bytes.</param>
public sealed record RegionScan(
    ulong Regions,
    ulong Findings,
    IReadOnlyList<RegionRange> Ranges,
    ulong MaximumAllowsBoth,
    ulong MaximumAllowsBothBytes);
