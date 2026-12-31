// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;

namespace Paneport.Core.Compat;

/// <summary>
/// The precedence rules of C-0008 section 1: the effective settings are the schema defaults, then
/// the bundled entry, then the device layer, with two exceptions. A <c>drm</c> value set in the
/// bundled entry wins over a computed one, and over the user's declaration of <c>ceg</c>, while the
/// device runs the reviewed program (but a reviewed <c>ceg</c> of <c>no</c> never wins over the
/// file flag <c>CustomExecutable</c> of an installed manifest), and the device layer can never turn
/// the launch path into Direct for a title whose classification requires the Dock path.
/// </summary>
/// <remarks>
/// <para>
/// A value the higher layer sets replaces the lower layer's. Lists, and <c>executable</c> as a
/// whole, are replaced; the members of <c>graphics</c>, <c>controlPresets</c> (also inside each kind),
/// <c>play</c> and <c>helperPolicy</c> are replaced one by one; the keys of <c>translator</c> and
/// <c>environment</c> are replaced key by key. Their allow-lists are enforced where an entry is read or
/// written (<see cref="TitleEntryJson"/>), not in the merge, which takes checked entries as
/// <see cref="CompatDatabase"/> passes them.
/// </para>
/// <para>
/// The device entry of an imported title names the program that the user chose and nothing else. While a
/// local title runs a reviewed build, such an entry says only where the program lies, so the reviewed
/// arguments and working directory still apply to it. A device entry that sets either is taken as it is.
/// </para>
/// <para>
/// The device layer never states the launch path: <c>launch</c> follows from the merged
/// <c>drm</c> (<see cref="LaunchRule"/>), and the bundled entry's members win. From the device
/// layer's <c>ceg</c> the merge takes <c>unknown</c>, and for a local title also the user's
/// declaration of <c>no</c> while the device entry lists exactly one hash, whatever else an
/// unchecked entry holds. A Steam title can therefore
/// take the Direct path only when a reviewed entry, or what Steam says of the installed build, sets
/// <c>ceg</c> to <c>no</c>; a local title when a reviewed entry or the user does, and no marker is
/// set.
/// </para>
/// <para>
/// What the phone works out of Steam's data is a layer of its own (<see cref="CompatDatabase"/>):
/// its <c>ceg</c> counts where the reviewed entry states none, and its program only for a title
/// without a bundled entry. A Steam title for which the device layer names another program takes
/// the Dock path, whatever the values say.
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
    /// <param name="userDefaults">The user's defaults, checked against their rules; null when none are set.</param>
    /// <returns>The settings the title runs with. Without any layer, they are the schema defaults.</returns>
    /// <exception cref="ArgumentException">An entry belongs to another title.</exception>
    public static EffectiveTitleSettings Merge(
        TitleId id, TitleEntry? bundled, TitleEntry? device, UserDefaults? userDefaults = null) =>
        MergeWithSteamFacts(id, bundled, device, userDefaults, null);

    // The same with the layer of Steam's facts, which only a Steam title has.
    internal static EffectiveTitleSettings MergeWithSteamFacts(
        TitleId id, TitleEntry? bundled, TitleEntry? device, UserDefaults? userDefaults, SteamFactsLayer? steam)
    {
        ArgumentNullException.ThrowIfNull(id);
        steam = id.Source == TitleSource.Steam ? steam : null;
        CheckBelongs(id, bundled, nameof(bundled));
        CheckBelongs(id, device, nameof(device));

        var reviewed = UseOfReviewedClassification(id, bundled, device);
        var drm = MergeDrm(
            id.Source, reviewed == ReviewedClassificationUse.Used ? bundled?.Drm : null, device, steam);
        var executable = MergeExecutable(id, bundled, device, steam?.Program);
        var launch = LaunchRule.Decide(id.Source, drm);

        // Without a program there is nothing to start. A Steam title's program is the reviewed one
        // or Steam's, so one that the device layer names instead is never started directly.
        var closed = executable is null || (id.Source == TitleSource.Steam && NamesAnotherProgram(bundled, device));
        var user = userDefaults ?? UserDefaults.Empty;
        return new EffectiveTitleSettings
        {
            Id = id,
            Name = device?.Name ?? bundled?.Name,
            Executable = executable is null ? null : executable with { Arguments = executable.Arguments ?? [] },
            Architecture = device?.Architecture ?? bundled?.Architecture,
            Drm = drm,
            ReviewedClassification = reviewed,
            Launch = launch == LaunchDecision.Direct && closed ? LaunchRule.Closed(id.Source) : launch,
            WithoutSteam = id.Source == TitleSource.Steam && device?.WithoutSteam == true,
            GraphicsApi = device?.GraphicsApi ?? bundled?.GraphicsApi ?? [],
            Runtimes = device?.Runtimes ?? bundled?.Runtimes ?? user.Runtimes ?? [],
            MemoryEstimateMiB = device?.MemoryEstimateMiB ?? bundled?.MemoryEstimateMiB,
            JitPoolMiB = device?.JitPoolMiB ?? bundled?.JitPoolMiB ?? user.JitPoolMiB,
            Translator = MergeKeys(MergeKeys(user.Translator, bundled?.Translator), device?.Translator),
            RenderScale = device?.Graphics?.RenderScale
                ?? user.Graphics?.RenderScale ?? bundled?.Graphics?.RenderScale ?? 1.0,
            MetalFx = device?.Graphics?.MetalFx
                ?? user.Graphics?.MetalFx ?? bundled?.Graphics?.MetalFx ?? MetalFxMode.Off,
            FrameRateCap = device?.Graphics?.FrameRateCap
                ?? user.Graphics?.FrameRateCap ?? bundled?.Graphics?.FrameRateCap,
            AspectRatio = device?.Graphics?.AspectRatio
                ?? user.Graphics?.AspectRatio ?? bundled?.Graphics?.AspectRatio ?? AspectRatio.Screen,

            // No reviewed entry states a heat preset.
            HeatPreset = device?.Graphics?.HeatPreset ?? user.Graphics?.HeatPreset,
            ControlPresets = MergeControlPresets(device?.ControlPresets, user.ControlPresets, bundled?.ControlPresets),
            Play = new PlaySettings
            {
                Display = device?.Play?.Display ?? user.Play?.Display ?? bundled?.Play?.Display,
                Controls = device?.Play?.Controls ?? user.Play?.Controls ?? bundled?.Play?.Controls,
                Touch = device?.Play?.Touch ?? user.Play?.Touch ?? bundled?.Play?.Touch,
                Locale = device?.Play?.Locale ?? user.Play?.Locale ?? bundled?.Play?.Locale,
            },
            Environment = MergeKeys(bundled?.Environment, device?.Environment),
            BlockedExecutables =
                device?.HelperPolicy?.BlockedExecutables ?? bundled?.HelperPolicy?.BlockedExecutables ?? [],
            HelperExecutables =
                device?.HelperPolicy?.HelperExecutables ?? bundled?.HelperPolicy?.HelperExecutables ?? [],
            Prefix = device?.Prefix ?? bundled?.Prefix ?? user.Prefix ?? PrefixMode.Shared,
            TouchLayout = device?.TouchLayout ?? user.TouchLayout ?? bundled?.TouchLayout ?? PadLayout.StandardName,

            // Only reviewed entries hold ratings and reports, so the device layer adds none.
            Rating = bundled?.Rating ?? CompatRating.Untested,
            Reports = bundled?.Reports ?? [],
        };
    }

    // Whether the device layer of a Steam title names a program that the bundled entry does not.
    internal static bool NamesAnotherProgram(TitleEntry? bundled, TitleEntry? device) =>
        device?.Executable?.Path is { } named && named != bundled?.Executable?.Path;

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

        return RunsReviewedBuild(bundled, device)
            ? ReviewedClassificationUse.Used
            : ReviewedClassificationUse.UnreviewedBuild;
    }

    // Whether the device runs a build of a local title that the bundled entry was reviewed for.
    private static bool RunsReviewedBuild(TitleEntry bundled, TitleEntry? device) =>
        device?.Id.ExeSha256 is { Count: > 0 } builds
        && bundled.Id.ExeSha256 is { } reviewed
        && builds.All(reviewed.Contains);

    // The program that the title starts. The device layer's replaces the bundled entry's as a
    // whole, except that the entry of an imported title, which names the program alone, keeps the
    // reviewed arguments and working directory while its build is a reviewed one. Steam's program
    // counts only without a bundled entry: one that names no program leaves the title without one.
    private static ExecutableSpec? MergeExecutable(
        TitleId id, TitleEntry? bundled, TitleEntry? device, ExecutableSpec? fromSteam)
    {
        if (device?.Executable is not { } own)
        {
            return bundled is null ? fromSteam : bundled.Executable;
        }

        if (id.Source != TitleSource.Local
            || bundled?.Executable is not { Path: { } reviewedPath } reviewed
            || own is not { Path: { } path, WorkingDirectory: null, Arguments: null }
            || !RunsReviewedBuild(bundled, device))
        {
            return own;
        }

        return own with
        {
            Arguments = reviewed.Arguments,
            WorkingDirectory = reviewed.WorkingDirectory is { } directory
                ? DirectoryAt(path, reviewedPath, directory)
                : null,
        };
    }

    // Where a reviewed working directory lies on a device whose install folder may be another one than the
    // reviewed entry's, because the user imported the folder around it or one inside it: for the reviewed
    // program bin/game.exe, that is Orchard/bin/game.exe or game.exe on the device. Null, the program's
    // folder, when the two paths do not say so, or when the directory lies outside what was imported.
    private static string? DirectoryAt(string path, string reviewedPath, string directory)
    {
        if (path == reviewedPath)
        {
            return directory;
        }

        if (path.EndsWith("/" + reviewedPath, StringComparison.Ordinal))
        {
            var around = path[..^(reviewedPath.Length + 1)];
            return directory == "." ? around : around + "/" + directory;
        }

        if (reviewedPath.EndsWith("/" + path, StringComparison.Ordinal))
        {
            var outer = reviewedPath[..^path.Length];
            if (directory + "/" == outer)
            {
                return ".";
            }

            return directory.StartsWith(outer, StringComparison.Ordinal) ? directory[outer.Length..] : null;
        }

        return null;
    }

    // The device layer's ceg counts only as unknown, or, for a local title whose device entry lists
    // exactly one hash, as the user's declaration of no; a reviewed value wins over both, and the
    // markers of the other members still block the Direct path (LaunchRule). For a Steam title, a
    // yes or no from Steam's facts stands below a reviewed value, and the flag of an installed file
    // above it, because the entry may come from an older build.
    private static DrmClassification? MergeDrm(
        TitleSource source, DrmClassification? bundled, TitleEntry? entry, SteamFactsLayer? steam)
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
            Ceg = steam is { FileFlag: true }
                ? CegStatus.Yes
                : bundled?.Ceg ?? (steam is { Ceg: not CegStatus.Unknown } ? steam.Ceg : declared),
        };

        return merged is { SteamApi: null, SteamStub: null, SteamAppIdFile: null, Ceg: null } ? null : merged;
    }

    private static EffectiveControlPresets MergeControlPresets(
        ControlPresetSettings? device, ControlPresetSettings? user, ControlPresetSettings? bundled)
    {
        return new EffectiveControlPresets
        {
            Kind = device?.Kind ?? user?.Kind ?? bundled?.Kind ?? EffectiveControlPresets.Default.Kind,
            Gamepad = MergeControlPreset(ControlPresetKind.Gamepad, device, user, bundled),
            KeyboardMouse = MergeControlPreset(ControlPresetKind.KeyboardMouse, device, user, bundled),
        };
    }

    private static EffectiveControlPreset MergeControlPreset(
        ControlPresetKind kind,
        ControlPresetSettings? device,
        ControlPresetSettings? user,
        ControlPresetSettings? bundled)
    {
        var (top, middle, bottom) = (device?.Of(kind), user?.Of(kind), bundled?.Of(kind));
        string?[] names = [top?.Preset, middle?.Preset, bottom?.Preset];
        return new EffectiveControlPreset
        {
            Names = [.. names.OfType<string>().Distinct(StringComparer.Ordinal)],
            TouchMouse = top?.TouchMouse ?? middle?.TouchMouse ?? bottom?.TouchMouse
                ?? EffectiveControlPresets.Default.Of(kind).TouchMouse,
        };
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
