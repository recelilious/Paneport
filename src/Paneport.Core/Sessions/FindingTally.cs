// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// Counts what scans found, in the two ways that the status line and the diagnostics export both
/// give: the findings summed over the scans, and the distinct mappings. The same mapping seen again
/// by a later scan is one mapping; a scan that kept no ranges still counts as many mappings as it
/// has findings. The one definition of "distinct" lives here.
/// </summary>
public sealed class FindingTally
{
    private readonly HashSet<(ulong Address, ulong Size)> _ranges = [];
    private ulong _mostInOneScan;

    /// <summary>Gets the findings of all scans added, summed.</summary>
    public ulong Total { get; private set; }

    /// <summary>Gets the number of distinct mappings that the scans found.</summary>
    public ulong Distinct => Math.Max((ulong)_ranges.Count, _mostInOneScan);

    /// <summary>Gets the first range that a scan kept, or null while none did.</summary>
    public RegionRange? First { get; private set; }

    /// <summary>Makes the tally of the scans of some entries; a failed scan has no findings.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The tally.</returns>
    public static FindingTally Of(IEnumerable<ScanEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var tally = new FindingTally();
        foreach (var entry in entries)
        {
            if (entry.Scan is { } scan)
            {
                tally.Add(scan);
            }
        }

        return tally;
    }

    /// <summary>Adds what a scan found.</summary>
    /// <param name="scan">The scan.</param>
    public void Add(RegionScan scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        Total += scan.Findings;
        if (scan.Findings == 0)
        {
            return;
        }

        _mostInOneScan = Math.Max(_mostInOneScan, scan.Findings);
        foreach (var range in scan.Ranges)
        {
            _ranges.Add((range.Address, range.Size));
            First ??= range;
        }
    }
}
