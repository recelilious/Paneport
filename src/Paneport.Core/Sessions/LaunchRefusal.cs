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
        if (settings.Launch == LaunchDecision.Unclassified)
        {
            reasons.Add(LaunchTexts.NotClassifiedFiles);
        }

        if (settings.Drm?.SteamApi == true)
        {
            reasons.Add(LaunchTexts.SteamApiTrue);
        }

        if (settings.Executable is null)
        {
            reasons.Add(LaunchTexts.NoProgram);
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
}
