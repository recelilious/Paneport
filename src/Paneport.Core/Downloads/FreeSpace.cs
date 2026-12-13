// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Downloads;

// The rule of free space (docs/design/library-and-downloads.md section 7). The margin is the only
// place where its number is written.
internal static class FreeSpace
{
    // What must stay free beyond the bytes that a download still has to write: the prefix, the
    // shader cache and room for iOS itself, which do not grow with the size of the game.
    internal const long SpaceMargin = 2L * 1024 * 1024 * 1024;

    private const double BytesPerGigabyte = 1_000_000_000.0;

    // The bytes that have to be free to write this many bytes.
    internal static long Needed(long bytesToWrite) =>
        bytesToWrite > long.MaxValue - SpaceMargin ? long.MaxValue : bytesToWrite + SpaceMargin;

    // True when a volume with this much free space may start a download. An unknown free space
    // does not stop a download, as it does not stop an import.
    internal static bool IsEnough(long? free, long bytesToWrite) => free is not { } known || known >= Needed(bytesToWrite);

    // The sentence that a page shows, with both numbers in GB with one decimal.
    internal static string NotEnoughText(long needed, long free) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"There is not enough free space: {Gigabytes(needed)} GB are needed and {Gigabytes(free)} GB are free.");

    private static string Gigabytes(long bytes) =>
        (Math.Max(bytes, 0) / BytesPerGigabyte).ToString("0.0", CultureInfo.InvariantCulture);
}
