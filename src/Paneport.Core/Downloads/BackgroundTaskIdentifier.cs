// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// The identifier of the downloads' background task
/// (<c>docs/design/library-and-downloads.md</c> section 13). Apple wants it to begin with the bundle
/// identifier of the installed app, which a sideloading tool changes, so it is made at run time.
/// </summary>
public static class BackgroundTaskIdentifier
{
    private const string Name = ".download";
    private const string Wildcard = ".*";

    /// <summary>Makes the identifier for the installed app and checks it against Info.plist.</summary>
    /// <param name="bundleIdentifier">The bundle identifier that the app is installed with.</param>
    /// <param name="permitted">
    /// The entries of <c>BGTaskSchedulerPermittedIdentifiers</c>. One that ends with <c>.*</c> stands
    /// for every identifier that begins with the rest of it.
    /// </param>
    /// <returns>The identifier, or null when no entry covers it: the system would refuse it.</returns>
    public static string? ForApp(string? bundleIdentifier, IEnumerable<string> permitted)
    {
        ArgumentNullException.ThrowIfNull(permitted);
        if (string.IsNullOrWhiteSpace(bundleIdentifier))
        {
            return null;
        }

        var identifier = bundleIdentifier + Name;
        return permitted.Any(entry => Covers(entry, identifier)) ? identifier : null;
    }

    private static bool Covers(string entry, string identifier) =>
        entry.EndsWith(Wildcard, StringComparison.Ordinal)
            ? entry.Length > Wildcard.Length
                && identifier.Length > entry.Length - 1
                && identifier.StartsWith(entry[..^1], StringComparison.Ordinal)
            : string.Equals(entry, identifier, StringComparison.Ordinal);
}
