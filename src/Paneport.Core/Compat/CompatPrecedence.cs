// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using Paneport.Core.Input;
using Paneport.Core.Library;

namespace Paneport.Core.Compat;

/// <summary>
/// The precedence rules of C-0008 section 1: the effective settings are the schema defaults, then
/// the bundled entry, then the device layer, with two exceptions. A <c>drm</c> value set in the
/// bundled entry wins over a computed one, and over the user's declaration of <c>ceg</c>, while the
/// device runs the reviewed program, and the device
/// layer can never turn the launch path into Direct for a title whose classification requires the
/// Dock path.
/// </summary>
/// <remarks>
/// <para>
/// A value the higher layer sets replaces the lower layer's. Lists, and <c>executable</c> as a
/// whole, are replaced; the members of <c>graphics</c> and <c>helperPolicy</c> are replaced one by
/// one; the keys of <c>translator</c> and <c>environment</c> are replaced key by key. Their
/// allow-lists are enforced where an entry is read or written (<see cref="TitleEntryJson"/>), not in
/// the merge, which takes checked entries as <see cref="CompatDatabase"/> passes them.
/// </para>
/// <para>
/// The device layer never states the launch path: <c>launch</c> follows from the merged
/// <c>drm</c> (<see cref="LaunchRule"/>), and the bundled entry's members win. From the device
/// layer's <c>ceg</c> the merge takes <c>unknown</c>, and for a local title also the user's
/// declaration of <c>no</c> while the device entry lists exactly one hash, whatever else an
/// unchecked entry holds. A Steam title can therefore
/// take the Direct path only when a reviewed entry sets <c>ceg</c> to <c>no</c>; a local title
/// when a reviewed entry or the user does, and no marker is set.
/// </para>
/// <para>
/// The bundled entry's <c>drm</c> describes the program that was reviewed, so it counts only while
/// the device runs that program. For a Steam title, the device layer names no other
/// <c>executable.path</c>. For a local title, whose reviewed builds are its <c>exeSha256</c> values,
/// the device layer has an entry that lists only those, whatever path it names. Otherwise only the
/// computed classification and the user's declaration count, which gives the Dock path or a refusal once the title is
/// classified, and <see cref="EffectiveTitleSettings.ReviewedClassification"/> says why.
/// </para>
/// <para>
/// The Direct path starts the program that an entry names (C-0007 section 5). Where no layer names
/// one, the Direct path has nothing to start, so the title takes the Dock path or is refused even
/// when its classification allows the Direct path.
/// </para>
/// </remarks>
public static class CompatPrecedence
{
    private static readonly IReadOnlyDictionary<string, string> s_noKeys = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Merges the layers of a title.</summary>
    /// <param name="id">The title's identity.</param>
    /// <param name="bundled">
    /// The bundled entry, checked against the bundled layer's rules; null when there is none.
    /// </param>
    /// <param name="device">
    /// The device entry, checked against the device layer's rules; null when there is none.
    /// </param>
    /// <returns>The settings the title runs with. Without entries, they are the schema defaults.</returns>
    /// <exception cref="ArgumentException">An entry belongs to another title.</exception>
    public static EffectiveTitleSettings Merge(TitleId id, TitleEntry? bundled, TitleEntry? device)
    {
        ArgumentNullException.ThrowIfNull(id);
        CheckBelongs(id, bundled, nameof(bundled));
        CheckBelongs(id, device, nameof(device));

        var reviewed = UseOfReviewedClassification(id, bundled, device);
        var drm = MergeDrm(
            id.Source, reviewed == ReviewedClassificationUse.Used ? bundled?.Drm : null, device);
        var executable = device?.Executable ?? bundled?.Executable;
        var launch = LaunchRule.Decide(id.Source, drm);
        return new EffectiveTitleSettings
        {
            Id = id,
            Name = device?.Name ?? bundled?.Name,
            Executable = executable is null ? null : executable with { Arguments = executable.Arguments ?? [] },
            Architecture = device?.Architecture ?? bundled?.Architecture,
            Drm = drm,
            ReviewedClassification = reviewed,
            Launch = launch == LaunchDecision.Direct && executable is null ? LaunchRule.Closed(id.Source) : launch,
            GraphicsApi = device?.GraphicsApi ?? bundled?.GraphicsApi ?? [],
            Runtimes = device?.Runtimes ?? bundled?.Runtimes ?? [],
            MemoryEstimateMiB = device?.MemoryEstimateMiB ?? bundled?.MemoryEstimateMiB,
            JitPoolMiB = device?.JitPoolMiB ?? bundled?.JitPoolMiB,
            Translator = MergeKeys(bundled?.Translator, device?.Translator),
            RenderScale = device?.Graphics?.RenderScale ?? bundled?.Graphics?.RenderScale ?? 1.0,
            MetalFx = device?.Graphics?.MetalFx ?? bundled?.Graphics?.MetalFx ?? MetalFxMode.Off,
            FrameRateCap = device?.Graphics?.FrameRateCap ?? bundled?.Graphics?.FrameRateCap,
            Environment = MergeKeys(bundled?.Environment, device?.Environment),
            BlockedExecutables =
                device?.HelperPolicy?.BlockedExecutables ?? bundled?.HelperPolicy?.BlockedExecutables ?? [],
            HelperExecutables =
                device?.HelperPolicy?.HelperExecutables ?? bundled?.HelperPolicy?.HelperExecutables ?? [],
            Prefix = device?.Prefix ?? bundled?.Prefix ?? PrefixMode.Shared,
            TouchLayout = device?.TouchLayout ?? bundled?.TouchLayout ?? PadLayout.StandardName,

            // Only reviewed entries hold ratings and reports, so the device layer adds none.
            Rating = bundled?.Rating ?? CompatRating.Untested,
            Reports = bundled?.Reports ?? [],
        };
    }

    // Whether the device runs the program that the bundled entry was reviewed for. For a Steam title
    // that is the program at the entry's path, so a device executable with another path, or with one
    // where the entry names none, is another program. Where neither names one, the reviewed values
    // still count, but the Direct path has nothing to start (Merge). A local title's reviewed builds
    // are its hashes, and only its device entry shows which build the device runs.
    private static ReviewedClassificationUse UseOfReviewedClassification(
        TitleId id, TitleEntry? bundled, TitleEntry? device)
    {
        if (bundled?.Drm is null or { SteamApi: null, SteamStub: null, SteamAppIdFile: null, Ceg: null })
        {
            return ReviewedClassificationUse.None;
        }

        if (id.Source == TitleSource.Steam)
        {
            var reviewedProgram = device?.Executable is not { } executable
                || (executable.Path is not null && executable.Path == bundled.Executable?.Path);
            return reviewedProgram ? ReviewedClassificationUse.Used : ReviewedClassificationUse.OtherProgram;
        }

        var reviewedBuild = device?.Id.ExeSha256 is { Count: > 0 } builds
            && bundled.Id.ExeSha256 is { } reviewed
            && builds.All(reviewed.Contains);
        return reviewedBuild ? ReviewedClassificationUse.Used : ReviewedClassificationUse.UnreviewedBuild;
    }

    // The device layer's ceg counts only as unknown, or, for a local title whose device entry lists
    // exactly one hash, as the user's declaration of no; a reviewed value wins over both, and the
    // markers of the other members still block the Direct path (LaunchRule).
    private static DrmClassification? MergeDrm(TitleSource source, DrmClassification? bundled, TitleEntry? entry)
    {
        var device = entry?.Drm;
        CegStatus? declared = device?.Ceg switch
        {
            CegStatus.Unknown => CegStatus.Unknown,
            CegStatus.No when source == TitleSource.Local && entry?.Id.ExeSha256 is { Count: 1 } => CegStatus.No,
            _ => null,
        };
        var merged = new DrmClassification
        {
            SteamApi = bundled?.SteamApi ?? device?.SteamApi,
            SteamStub = bundled?.SteamStub ?? device?.SteamStub,
            SteamAppIdFile = bundled?.SteamAppIdFile ?? device?.SteamAppIdFile,
            Ceg = bundled?.Ceg ?? declared,
        };

        return merged is { SteamApi: null, SteamStub: null, SteamAppIdFile: null, Ceg: null } ? null : merged;
    }

    private static IReadOnlyDictionary<string, string> MergeKeys(
        IReadOnlyDictionary<string, string>? lower, IReadOnlyDictionary<string, string>? upper)
    {
        if (upper is null || lower is null)
        {
            return upper ?? lower ?? s_noKeys;
        }

        var merged = new Dictionary<string, string>(lower, StringComparer.Ordinal);
        foreach (var (key, value) in upper)
        {
            merged[key] = value;
        }

        return merged;
    }

    private static void CheckBelongs(TitleId id, TitleEntry? entry, string parameterName)
    {
        if (entry is not null && entry.Id.ToTitleId() != id)
        {
            throw new ArgumentException("The entry belongs to another title.", parameterName);
        }
    }
}
