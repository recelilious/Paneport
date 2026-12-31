// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Dock;

// A fault that happened while a round ran, as a line of the report names it (docs/design/dock-host.md
// section 7.5). Module is the base name of the image that holds the instruction, or "none" or "unknown".
internal sealed record DockFault(uint Code, string Access, string Module, uint Offset)
{
    // The most that a report names.
    public const int Most = 8;

    // Behind an access to an address that a null pointer gives.
    private const string Low = "-low";

    // The words behind "fault " of a line that a reader has taken, its numbers within their range.
    public static DockFault Of(string words)
    {
        var parts = words.Split(' ');
        return new DockFault(
            uint.Parse(parts[0], CultureInfo.InvariantCulture), parts[1], parts[2], uint.Parse(parts[3], CultureInfo.InvariantCulture));
    }

    // The line of the record.
    public string Describe()
    {
        var isLow = Access.EndsWith(Low, StringComparison.Ordinal);
        var kind = isLow ? Access[..^Low.Length] : Access;
        var near = isLow ? " near address 0" : string.Empty;
        var what = kind switch
        {
            "run" => $"call of an address that holds no code{near}, ",
            "other" => string.Empty,
            _ => $"{kind}{near}, ",
        };

        // A call that led nowhere is placed where it was made.
        var from = kind == "run" ? "called from" : "in";
        var place = Module switch
        {
            "none" => "no module",
            "unknown" => string.Create(CultureInfo.InvariantCulture, $"an unnamed module at 0x{Offset:X}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{Module} at 0x{Offset:X}"),
        };
        return string.Create(CultureInfo.InvariantCulture, $"- fault: 0x{Code:X8}, {what}{from} {place}");
    }
}
