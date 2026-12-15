// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;

namespace Paneport.Core.Sessions;

/// <summary>
/// Says why the app does not start a title, naming the value that blocks it (C-0007 section 5,
/// C-0008 section 5).
/// </summary>
public static class LaunchRefusal
{
    /// <summary>The reasons that block a title, one line each; empty for a title that may start.</summary>
    /// <param name="title">The title as the compatibility database reads it.</param>
    /// <returns>The lines for the user.</returns>
    public static IReadOnlyList<string> Reasons(CompatTitle title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var settings = title.Effective;
        if (settings.Launch == LaunchDecision.Direct)
        {
            return [];
        }

        if (settings.Id.Source == TitleSource.Steam)
        {
            // The compatibility side of a Steam title's decision: what its classification and its
            // entries say. The install state and this run's scan come from the library; a page that has
            // them passes the whole decision to the overload below (steam-classification.md section 8).
            return Reasons(SteamLaunchDecision.Decide(installed: true, updatePending: false, title, scan: null));
        }

        var reasons = new List<string>();
        var drm = settings.Drm;
        if (settings.Launch == LaunchDecision.Unclassified)
        {
            reasons.Add("Paneport has not classified this game's files.");
        }

        if (drm?.SteamApi == true)
        {
            reasons.Add("steamApi is true: the game's files hold or import the Steam API, or this could not be ruled out.");
        }

        if (drm?.SteamStub == true)
        {
            reasons.Add("steamStub is true: the main program carries a wrapper, or this could not be ruled out.");
        }

        if (drm?.Ceg == CegStatus.Yes)
        {
            reasons.Add("ceg is yes: the game uses Steam's copy protection.");
        }
        else if (settings.Launch != LaunchDecision.Unclassified && drm?.Ceg != CegStatus.No)
        {
            reasons.Add("ceg is unknown: files cannot show Steam's copy protection (CEG).");
        }

        if (settings.Executable is null)
        {
            reasons.Add("No program is chosen for this game.");
        }

        if (settings.ReviewedClassification == ReviewedClassificationUse.UnreviewedBuild)
        {
            reasons.Add("The reviewed record is for another build of this game, so its classification does not count.");
        }

        return reasons;
    }

    /// <summary>The reasons of a Steam title's launch decision, one line each; empty on the Direct path.</summary>
    /// <param name="decision">The decision of the title (docs/design/steam-classification.md section 8).</param>
    /// <returns>The lines for the user.</returns>
    public static IReadOnlyList<string> Reasons(SteamLaunchDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return [.. decision.Reasons.Select(SteamLaunchDecision.TextOf)];
    }

    /// <summary>
    /// Whether the user may declare that this title carries no CEG: a local title whose only open
    /// value is <c>ceg</c>, which no reviewed entry sets for its build.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>True when the declaration would let the title start.</returns>
    public static bool CanDeclareNoCeg(CompatTitle title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var settings = title.Effective;
        var reviewedCeg = settings.ReviewedClassification == ReviewedClassificationUse.Used
            && title.Bundled.Entry?.Drm?.Ceg is not null;
        return settings.Id.Source == TitleSource.Local
            && settings.Executable is not null
            && settings.Drm is { SteamApi: false, SteamStub: false, Ceg: CegStatus.Unknown }
            && !reviewedCeg;
    }

    /// <summary>Whether the user's own declaration is what lets the title start.</summary>
    /// <param name="title">The title.</param>
    /// <returns>True when the user may take the declaration back.</returns>
    public static bool IsDeclared(CompatTitle title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return title.Device.Entry?.Drm?.Ceg == CegStatus.No
            && !(title.Effective.ReviewedClassification == ReviewedClassificationUse.Used
                && title.Bundled.Entry?.Drm?.Ceg is not null);
    }
}
