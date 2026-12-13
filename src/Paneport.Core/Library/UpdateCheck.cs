// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

// Whether Steam has other manifests than the installed ones (section 11), and the one rule that
// says who starts an update. Both are written here once, so that a change is small.
internal static class UpdateCheck
{
    // Nothing downloads without the user's tap, because the phone may be on a mobile connection
    // (recelilious, 2026-12-13). The queue handles downloads that the user did not start; today
    // nothing makes one. Setting this to true makes the library queue an update when it finds one.
    internal static bool StartsUpdatesByItself => false;

    // True when the app's depots now differ from the installed ones, false when they are the same,
    // and null when the app cannot be installed any more, so that the flag stays as it is.
    internal static bool? IsNeeded(AppManifest installed, SteamOwnedApp app)
    {
        var choice = DepotChoice.Choose(app, installed.Language, InstallPath.IsFolderName);
        return choice.CanInstall ? !SameDepots(choice.Depots, installed.Depots) : null;
    }

    internal static bool SameDepots(IReadOnlyList<ChosenDepot> chosen, IReadOnlyList<AppManifestDepot> installed)
    {
        if (chosen.Count != installed.Count)
        {
            return false;
        }

        var versions = installed.Select(static depot => (depot.DepotId, depot.ManifestId)).ToHashSet();
        return chosen.All(depot => versions.Contains((depot.Version.DepotId, depot.Version.ManifestId)));
    }
}
