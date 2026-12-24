// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Classification;
using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.Core.Launch;

/// <summary>
/// The launch decision of a Steam title with its reasons (docs/design/steam-classification.md
/// section 8): C-0008 sections 1 and 5 through <see cref="LaunchRule"/>, after the install state.
/// </summary>
/// <param name="Verdict">What the title may do.</param>
/// <param name="Reasons">Why it does not take the Direct path; empty for <see cref="SteamLaunchVerdict.Direct"/>.</param>
public sealed record SteamLaunchDecision(SteamLaunchVerdict Verdict, IReadOnlyList<SteamLaunchReason> Reasons)
{
    /// <summary>Gets whether the title may start now.</summary>
    public bool CanLaunch => Verdict == SteamLaunchVerdict.Direct;

    /// <summary>Decides a title's launch path.</summary>
    /// <param name="installed">Whether the title is installed, with no download of it unfinished.</param>
    /// <param name="updatePending">Whether an update of it is pending.</param>
    /// <param name="title">The title as the compatibility database merges it.</param>
    /// <param name="scan">The latest scan of this run, or null.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentException">The title is not a Steam title.</exception>
    public static SteamLaunchDecision Decide(bool installed, bool updatePending, CompatTitle title, SteamScan? scan)
    {
        ArgumentNullException.ThrowIfNull(title);
        var settings = title.Effective;
        if (settings.Id.Source != TitleSource.Steam)
        {
            throw new ArgumentException("The title is not a Steam title.", nameof(title));
        }

        if (!installed)
        {
            return Of(SteamLaunchVerdict.NotInstalled, SteamLaunchReason.NotInstalled);
        }

        if (updatePending)
        {
            return Of(SteamLaunchVerdict.UpdatePending, SteamLaunchReason.UpdatePending);
        }

        if (scan is { Failed: true })
        {
            return Of(SteamLaunchVerdict.NotClassified, SteamLaunchReason.FilesUnreadable);
        }

        switch (settings.Launch)
        {
            case LaunchDecision.Unclassified:
                return Of(
                    SteamLaunchVerdict.NotClassified,
                    scan is { DeviceEntryRejected: true } ? SteamLaunchReason.DeviceEntryRejected : SteamLaunchReason.NotClassified);
            case LaunchDecision.Direct:
                return new SteamLaunchDecision(SteamLaunchVerdict.Direct, []);
            case LaunchDecision.Dock:
                return new SteamLaunchDecision(SteamLaunchVerdict.Dock, DockReasons(title, scan));
            default:
                // A Steam title is never refused (C-0008 section 5).
                throw new ArgumentException("The title's launch decision is not one of a Steam title.", nameof(title));
        }
    }

    /// <summary>The line for the user that says one reason.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>One sentence, in the language of the texts.</returns>
    public static string TextOf(SteamLaunchReason reason) => reason switch
    {
        SteamLaunchReason.NotInstalled => LaunchTexts.NotInstalled,
        SteamLaunchReason.UpdatePending => LaunchTexts.UpdatePending,
        SteamLaunchReason.FilesUnreadable => LaunchTexts.FilesUnreadable,
        SteamLaunchReason.NotClassified => LaunchTexts.NotClassifiedFilesYet,
        SteamLaunchReason.DeviceEntryRejected => LaunchTexts.DeviceEntryRejected,
        SteamLaunchReason.SteamApiFound => LaunchTexts.SteamApiFound,
        SteamLaunchReason.SteamApiNotRuledOut => LaunchTexts.SteamApiNotRuledOut,
        SteamLaunchReason.SteamStubFound => LaunchTexts.SteamStubFound,
        SteamLaunchReason.SteamStubNotRuledOut => LaunchTexts.SteamStubNotRuledOut,
        SteamLaunchReason.NoMainProgram => LaunchTexts.NoProgram,
        SteamLaunchReason.CegYes => LaunchTexts.UsesCeg,
        SteamLaunchReason.CegUnknown => LaunchTexts.CegNotRecorded,
        SteamLaunchReason.OtherProgram => LaunchTexts.OtherProgram,
        SteamLaunchReason.NeedsDockPath => LaunchTexts.NeedsSteamSoftware,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The reason is not defined."),
    };

    private static SteamLaunchDecision Of(SteamLaunchVerdict verdict, SteamLaunchReason reason) =>
        new(verdict, [reason]);

    private static List<SteamLaunchReason> DockReasons(CompatTitle title, SteamScan? scan)
    {
        var settings = title.Effective;
        var reviewed = settings.ReviewedClassification == ReviewedClassificationUse.Used
            ? title.Bundled.Entry?.Drm
            : null;
        var reasons = new List<SteamLaunchReason>();
        if (settings.Drm?.SteamApi == true)
        {
            reasons.Add(
                Uncertain(scan, ClassificationMarker.SteamApi, reviewed?.SteamApi)
                    ? SteamLaunchReason.SteamApiNotRuledOut
                    : SteamLaunchReason.SteamApiFound);
        }

        if (settings.Drm?.SteamStub == true)
        {
            reasons.Add(
                Uncertain(scan, ClassificationMarker.SteamStub, reviewed?.SteamStub)
                    ? SteamLaunchReason.SteamStubNotRuledOut
                    : SteamLaunchReason.SteamStubFound);
        }

        if (settings.Executable is null)
        {
            reasons.Add(SteamLaunchReason.NoMainProgram);
        }

        switch (settings.Drm?.Ceg)
        {
            case CegStatus.Yes:
                reasons.Add(SteamLaunchReason.CegYes);
                break;
            case CegStatus.No:
                break;
            default:
                reasons.Add(SteamLaunchReason.CegUnknown);
                break;
        }

        if (settings.ReviewedClassification == ReviewedClassificationUse.OtherProgram)
        {
            reasons.Add(SteamLaunchReason.OtherProgram);
        }

        reasons.Add(SteamLaunchReason.NeedsDockPath);
        return reasons;
    }

    // Whether the marker is true only because this run's scan could not rule it out, and no reviewed
    // member stands for the value: every finding of the marker is uncertain, and there is one.
    private static bool Uncertain(SteamScan? scan, ClassificationMarker marker, bool? reviewedValue)
    {
        if (reviewedValue is not null || scan?.Result is not { } result)
        {
            return false;
        }

        var findings = result.Findings.Where(finding => finding.Marker == marker).ToList();
        return findings.Count > 0 && findings.All(finding => !finding.Certain);
    }
}
