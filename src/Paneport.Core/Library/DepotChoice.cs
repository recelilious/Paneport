// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// Which depots of an app an install takes (docs/design/library-and-downloads.md section 4). A
// pure function, so that the table is tested without Steam.
internal static class DepotChoice
{
    private const int Bits32 = 32;
    private const int Bits64 = 64;

    /// <summary>Chooses the depots to install.</summary>
    /// <param name="app">The owned app.</param>
    /// <param name="language">Steam's name for the wanted language, such as <c>schinese</c>.</param>
    /// <param name="isFolderName">Tells whether a text is one plain folder name.</param>
    /// <returns>The depots in the app's order, or the reason why there are none.</returns>
    public static DepotChoiceResult Choose(SteamOwnedApp app, string language, Func<string, bool> isFolderName)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(isFolderName);

        var wanted = string.IsNullOrWhiteSpace(language) ? SteamLanguages.Fallback : language.Trim();
        if (string.IsNullOrWhiteSpace(app.InstallFolder))
        {
            return Failed(DepotChoiceProblem.NoFolderName, wanted);
        }

        if (!isFolderName(app.InstallFolder))
        {
            return Failed(DepotChoiceProblem.FolderNameNotPlain, wanted);
        }

        // The depots that no other depot's presence changes: what is owned, public and Windows,
        // and neither a DLC, a low-violence variant nor a shared install.
        var candidates = new List<SteamAppDepot>();
        var seen = new HashSet<uint>();
        foreach (var depot in app.Depots)
        {
            if (depot is { ManifestId: not null, IsOwned: true, IsWindows: true, DlcAppId: null }
                && !depot.IsLowViolence
                && !depot.IsSharedInstall
                && seen.Add(depot.DepotId))
            {
                candidates.Add(depot);
            }
        }

        // A depot limited to 32-bit systems counts only when none is for 64-bit systems. A word
        // size other than 32 and 64 is not known, and the depot stays out.
        var has64 = candidates.Exists(depot => depot.Architecture == Bits64);
        var byArchitecture = candidates
            .Where(depot => depot.Architecture is null or Bits64 || (depot.Architecture == Bits32 && !has64))
            .ToList();

        var hasWantedLanguage = byArchitecture.Exists(depot => HasLanguage(depot, wanted));
        var used = hasWantedLanguage || !byArchitecture.Exists(depot => HasLanguage(depot))
            ? wanted
            : SteamLanguages.Fallback;

        var chosen = new List<ChosenDepot>();
        ulong? total = 0;
        foreach (var depot in byArchitecture)
        {
            if (HasLanguage(depot) && !string.Equals(depot.Language!.Trim(), used, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            chosen.Add(new ChosenDepot(new DepotVersion(depot.ContentAppId, depot.DepotId, depot.ManifestId!.Value), depot.Size));
            total = depot.Size is { } size && total is { } sum ? Add(sum, size) : null;
        }

        return chosen.Count == 0
            ? Failed(DepotChoiceProblem.NoDepot, used)
            : new DepotChoiceResult(DepotChoiceProblem.None, chosen, used, total);
    }

    private static DepotChoiceResult Failed(DepotChoiceProblem problem, string language) =>
        new(problem, [], language, null);

    private static bool HasLanguage(SteamAppDepot depot) => !string.IsNullOrWhiteSpace(depot.Language);

    private static bool HasLanguage(SteamAppDepot depot, string language) =>
        HasLanguage(depot) && string.Equals(depot.Language!.Trim(), language, StringComparison.OrdinalIgnoreCase);

    // A sum that does not fit is as unknown as a missing size.
    private static ulong? Add(ulong left, ulong right) => ulong.MaxValue - left < right ? null : left + right;
}
