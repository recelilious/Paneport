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
/// <param name="Reasons">
/// Why its classification keeps it from the Direct path; empty for
/// <see cref="SteamLaunchVerdict.Direct"/>.
/// </param>
public sealed record SteamLaunchDecision(SteamLaunchVerdict Verdict, IReadOnlyList<SteamLaunchReason> Reasons)
{
    /// <summary>
    /// Gets whether the title may start now. A start without Steam has checks of its own besides,
    /// which its preparation makes (<see cref="SteamLaunchPreparation"/>).
    /// </summary>
    public bool CanLaunch => Verdict is SteamLaunchVerdict.Direct or SteamLaunchVerdict.WithoutSteam;

    /// <summary>
    /// Gets whether the player may choose to start the title without Steam (C-0007 section 5 (a)):
    /// the Steam API, found or not ruled out, is all that keeps it from the Direct path, and the
    /// scan saw no sign of a SteamStub wrapper. It stays true once they have chosen.
    /// </summary>
    public bool OffersWithoutSteam { get; init; }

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
                var reasons = DockReasons(title, scan);
                if (!OnlySteamApiInTheWay(title))
                {
                    return new SteamLaunchDecision(SteamLaunchVerdict.Dock, reasons);
                }

                if (!settings.WithoutSteam)
                {
                    return new SteamLaunchDecision(SteamLaunchVerdict.Dock, reasons) { OffersWithoutSteam = true };
                }

                // Nobody knows that a title that may be tried needs Steam's software, so a start
                // without Steam does not say so.
                reasons.Remove(SteamLaunchReason.NeedsDockPath);
                return new SteamLaunchDecision(SteamLaunchVerdict.WithoutSteam, reasons) { OffersWithoutSteam = true };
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
        SteamLaunchReason.NoProgramFromSteam => LaunchTexts.NoProgramFromSteam,
        SteamLaunchReason.CegYes => LaunchTexts.UsesCeg,
        SteamLaunchReason.CegUnknown => LaunchTexts.CegNotRecorded,
        SteamLaunchReason.CegNotRuledOutBySteam => LaunchTexts.CegNotRuledOutBySteam,
        SteamLaunchReason.NoSteamFacts => LaunchTexts.NoSteamFacts,
        SteamLaunchReason.OtherProgram => LaunchTexts.OtherProgram,
        SteamLaunchReason.NeedsDockPath => LaunchTexts.NeedsSteamSoftware,
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "The reason is not defined."),
    };

    // The line that says why a title of the Dock path does not start where that path cannot start
    // it, by the order of the table of start-without-steam.md section 6, or null where only its
    // Steam files stand in the way. The caller has had the files checked in this run, without which
    // a stored steamStub cannot be told from one that was only not ruled out.
    internal static string? StartLineOf(CompatTitle title, SteamScan? scan)
    {
        var settings = title.Effective;
        var stubFound = scan?.Result?.Findings.Any(static finding =>
            finding.Marker == ClassificationMarker.SteamStub && finding.Certain) == true;
        if (settings.Drm?.Ceg == CegStatus.Yes || stubFound)
        {
            return LaunchTexts.CopyProtection;
        }

        if (LacksSteamFacts(title))
        {
            return LaunchTexts.OlderDownload;
        }

        if (settings.Executable is null)
        {
            return LaunchTexts.NoKnownProgram;
        }

        return settings.Drm is { SteamStub: not true, Ceg: CegStatus.No } && ScannedStub(title) == false
            ? null
            : LaunchTexts.CopyProtection;
    }

    // C-0007 section 5 (a): with the Steam API taken away, the rule would start the title directly.
    // A sign of SteamStub or CEG, a marker that is missing and a program that is not known or not
    // the reviewed one all keep it closed. The scan is asked about the wrapper as well: a reviewed
    // steamStub of false describes the build that was reviewed, and an update can add one.
    private static bool OnlySteamApiInTheWay(CompatTitle title) =>
        title.Effective is { Drm: { SteamApi: true } drm, Executable: not null }
        && LaunchRule.AllowsDirect(drm with { SteamApi = false })
        && ScannedStub(title) == false
        && !CompatPrecedence.NamesAnotherProgram(title.Bundled.Entry, title.Device.Entry);

    // What the latest scan stored of the wrapper: false only where it read the folder and saw no
    // sign of one.
    private static bool? ScannedStub(CompatTitle title) => title.Device.Entry?.Drm?.SteamStub;

    private static SteamLaunchDecision Of(SteamLaunchVerdict verdict, SteamLaunchReason reason) =>
        new(verdict, [reason]);

    private static DrmClassification? ReviewedDrm(CompatTitle title) =>
        title.Effective.ReviewedClassification == ReviewedClassificationUse.Used ? title.Bundled.Entry?.Drm : null;

    // Whether CEG or the program is not known because there are no facts of Steam's, as after a
    // download by an older version. A reviewed entry that states ceg and names the program never
    // is.
    private static bool LacksSteamFacts(CompatTitle title) =>
        title.SteamFacts is null
        && (ReviewedDrm(title)?.Ceg is null
            || (title.Bundled.Status == TitleEntryStatus.Missing && title.Effective.Executable is null));

    private static List<SteamLaunchReason> DockReasons(CompatTitle title, SteamScan? scan)
    {
        var settings = title.Effective;
        var reviewed = ReviewedDrm(title);
        var reasons = new List<SteamLaunchReason>();
        if (settings.Drm?.SteamApi == true)
        {
            reasons.Add(
                Uncertain(scan, ClassificationMarker.SteamApi, reviewed?.SteamApi == true)
                    ? SteamLaunchReason.SteamApiNotRuledOut
                    : SteamLaunchReason.SteamApiFound);
        }

        // Where the Steam API is in the way, a wrapper that the scan saw closes the start without
        // Steam whatever the reviewed entry says, so it is a reason then too.
        if (settings.Drm?.SteamStub == true || (settings.Drm?.SteamApi == true && ScannedStub(title) == true))
        {
            reasons.Add(
                Uncertain(scan, ClassificationMarker.SteamStub, reviewed?.SteamStub == true)
                    ? SteamLaunchReason.SteamStubNotRuledOut
                    : SteamLaunchReason.SteamStubFound);
        }

        if (settings.Executable is null)
        {
            reasons.Add(title.Bundled.Status == TitleEntryStatus.Missing && title.SteamFacts is not null
                ? SteamLaunchReason.NoProgramFromSteam
                : SteamLaunchReason.NoMainProgram);
        }

        switch (settings.Drm?.Ceg)
        {
            case CegStatus.Yes:
                reasons.Add(SteamLaunchReason.CegYes);
                break;
            case CegStatus.No:
                break;
            default:
                reasons.Add(reviewed?.Ceg is null && title.SteamFacts is not null
                    ? SteamLaunchReason.CegNotRuledOutBySteam
                    : SteamLaunchReason.CegUnknown);
                break;
        }

        if (LacksSteamFacts(title))
        {
            reasons.Add(SteamLaunchReason.NoSteamFacts);
        }

        if (settings.ReviewedClassification == ReviewedClassificationUse.OtherProgram)
        {
            reasons.Add(SteamLaunchReason.OtherProgram);
        }

        reasons.Add(SteamLaunchReason.NeedsDockPath);
        return reasons;
    }

    // Whether the marker is true only because this run's scan could not rule it out, and no reviewed
    // member says that it is: every finding of the marker is uncertain, and there is one.
    private static bool Uncertain(SteamScan? scan, ClassificationMarker marker, bool reviewedSaysSo)
    {
        if (reviewedSaysSo || scan?.Result is not { } result)
        {
            return false;
        }

        var findings = result.Findings.Where(finding => finding.Marker == marker).ToList();
        return findings.Count > 0 && findings.All(finding => !finding.Certain);
    }
}
