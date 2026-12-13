// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Steam.Ports;

namespace Paneport.Steam.Apps;

// Reads the apps and depots that a package holds from its PICS information: a section named by
// the package ID with an appids and a depotids section, each a list of numbered entries whose
// values are IDs. Anything that does not read, such as text where a section is expected, is
// skipped and never throws.
internal static class PackageReader
{
    public static PackageContent Read(uint packageId, KeyValueNode? info) =>
        new(packageId, ReadIds(info?["appids"]), ReadIds(info?["depotids"]));

    private static List<uint> ReadIds(KeyValueNode? section)
    {
        var ids = new List<uint>();
        foreach (var entry in section?.Children ?? [])
        {
            if (uint.TryParse(entry.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0)
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
