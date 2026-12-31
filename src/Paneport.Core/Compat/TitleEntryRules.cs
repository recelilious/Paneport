// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Paneport.Core.Controls;
using Paneport.Core.Library;
using Paneport.Core.Settings;

namespace Paneport.Core.Compat;

// The rules of a title entry that the app checks in code (C-0008 sections 2, 4 and 5), the same
// for an entry read from a file and one made in code. compat/schema/title.schema.json states the
// same rules for CI, and docs/design/compat-db.md maps each rule to its clause. Patterns end in \z,
// because $ in .NET also matches before a final line break.
internal static partial class TitleEntryRules
{
    // The characters that Windows forbids in file names besides the slash: the backslash, the colon,
    // the wildcards, the quote, the angle brackets, the bar and the controls U+0000 to U+001F.
    private static readonly SearchValues<char> s_forbiddenInFileNames = SearchValues.Create(
        "\\:*?\"<>|" + new string([.. Enumerable.Range(0, 0x20).Select(code => (char)code)]));

    // The most characters a layout's name holds, as the schema's $defs/layoutName says.
    internal const int MaxLayoutNameLength = 64;

    private const string RelativePathRule =
        "The path is relative to the install folder, with forward slashes: no leading or trailing slash, no empty, "
        + ". or .. segment, no segment that ends in a dot or a space, and none of the characters that Windows "
        + "forbids in file names.";

    public static void Check(TitleEntry entry, CompatLayer layer, List<CompatProblem> problems)
    {
        CheckId(entry.Id, problems);

        if (entry.Name is null)
        {
            if (layer == CompatLayer.Bundled)
            {
                problems.Add(Missing("$.name", "A reviewed entry names its title."));
            }
        }
        else if (IsBlank(entry.Name))
        {
            problems.Add(Invalid("$.name", "The name holds a character other than white space."));
        }
        else
        {
            CheckText(entry.Name, "$.name", problems);
        }

        if (entry.Executable is { } executable)
        {
            CheckExecutable(executable, problems);
        }

        CheckNamed(entry.Architecture, CompatNames.Architecture, "$.architecture", problems);
        CheckNamed(entry.Drm?.Ceg, CompatNames.Ceg, "$.drm.ceg", problems);
        CheckNamed(entry.Launch, CompatNames.Launch, "$.launch", problems);
        CheckList(entry.GraphicsApi, "$.graphicsApi", problems, (api, path) =>
            CheckNamed(api, CompatNames.GraphicsApi, path, problems));
        CheckSettings(entry, problems);
        CheckRange(entry.MemoryEstimateMiB, IntRange.MemoryEstimateMiB, "$.memoryEstimateMiB", problems);
        CheckMap(entry.Environment, "$.environment", CompatLists.EnvironmentKeys, "environment variable", problems);
        CheckPrograms(entry.HelperPolicy?.BlockedExecutables, "$.helperPolicy.blockedExecutables", problems);
        CheckPrograms(entry.HelperPolicy?.HelperExecutables, "$.helperPolicy.helperExecutables", problems);
        CheckNamed(entry.Rating, CompatNames.Rating, "$.rating", problems);

        if (entry.Reports is { } reports)
        {
            for (var i = 0; i < reports.Count; i++)
            {
                CheckReport(reports[i], CompatPath.Index("$.reports", i), entry.Id.SteamAppId is not null, problems);
            }
        }

        if (layer == CompatLayer.Bundled)
        {
            CheckStatedLaunch(entry, problems);
            CheckReviewedLayer(entry, problems);
        }
        else
        {
            CheckDeviceLayer(entry, problems);
        }
    }

    // The fields that the user's defaults may hold as well as an entry (C-0008 section 1), with the same
    // rules in both.
    public static void CheckSettings(TitleEntry entry, List<CompatProblem> problems)
    {
        CheckList(entry.Runtimes, "$.runtimes", problems, (runtime, path) =>
        {
            if (runtime is null || !CompatLists.RuntimeIds.Contains(runtime))
            {
                problems.Add(Invalid(path, "The runtime is not on the schema's fixed list."));
            }
        });
        CheckRange(entry.JitPoolMiB, IntRange.JitPoolMiB, "$.jitPoolMiB", problems);
        CheckMap(
            entry.Translator, "$.translator", CompatLists.TranslatorKeys, "translator option", problems, TranslatorValueProblem);

        if (entry.Graphics is { } graphics)
        {
            if (graphics.RenderScale is { } scale && !(double.IsFinite(scale) && scale > 0 && scale <= 1))
            {
                problems.Add(Invalid("$.graphics.renderScale", "renderScale must be greater than 0 and at most 1."));
            }

            CheckNamed(graphics.MetalFx, CompatNames.MetalFx, "$.graphics.metalFx", problems);
            CheckRange(graphics.FrameRateCap, IntRange.FrameRateCap, "$.graphics.frameRateCap", problems);
            CheckNamed(graphics.HeatPreset, CompatNames.HeatPreset, "$.graphics.heatPreset", problems);
            CheckNamed(graphics.AspectRatio, CompatNames.AspectRatio, "$.graphics.aspectRatio", problems);
        }

        CheckNamed(entry.Prefix, CompatNames.Prefix, "$.prefix", problems);
        CheckLayoutName(entry.TouchLayout, "$.touchLayout", problems);
        if (entry.ControlPresets is { } presets)
        {
            CheckNamed(presets.Kind, CompatNames.ControlPresetKind, "$.controlPresets.kind", problems);
            CheckPresetName(presets.Gamepad?.Preset, "$.controlPresets.gamepad.preset", problems);
            CheckPresetName(presets.KeyboardMouse?.Preset, "$.controlPresets.keyboardMouse.preset", problems);
        }

        if (entry.Play is { } play)
        {
            CheckNamed(play.Display, CompatNames.Display, "$.play.display", problems);
            CheckNamed(play.Controls, CompatNames.Controls, "$.play.controls", problems);
            CheckNamed(play.Touch, CompatNames.Touch, "$.play.touch", problems);
            if (play.Locale is { } locale && LocaleOption.Find(locale)?.Tag != locale)
            {
                problems.Add(Invalid("$.play.locale", "The locale is one of the languages that the app offers."));
            }
        }
    }

    // A list of programs of the title, by their paths relative to the install folder.
    private static void CheckPrograms(IReadOnlyList<string>? programs, string listPath, List<CompatProblem> problems) =>
        CheckList(programs, listPath, problems, (program, path) =>
        {
            if (CheckText(program, path, problems) && !IsRelativePath(program))
            {
                problems.Add(Invalid(path, RelativePathRule));
            }
        });

    // A path relative to the install folder, the same rule as the schema's $defs/relativePath.
    public static bool IsRelativePath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        foreach (var segment in path.Split('/'))
        {
            // Windows trims a final dot or space from a name, so such a segment could name another file.
            if (segment.Length == 0 || segment is "." or ".." || segment[^1] is '.' or ' '
                || segment.AsSpan().ContainsAny(s_forbiddenInFileNames))
            {
                return false;
            }
        }

        return true;
    }

    private static void CheckId(TitleEntryId id, List<CompatProblem> problems)
    {
        if ((id.SteamAppId is null) == (id.ExeSha256 is null))
        {
            problems.Add(new CompatProblem(
                CompatRule.Identity,
                "$.id",
                "An id has either steamAppId, for a Steam title, or exeSha256, for a local title."));
        }

        if (id.SteamAppId is { } appId && !IntRange.SteamAppId.Contains(appId))
        {
            problems.Add(Invalid("$.id.steamAppId", IntRange.SteamAppId.Message));
        }

        if (id.ExeSha256 is { Count: 0 })
        {
            problems.Add(Invalid("$.id.exeSha256", "exeSha256 lists at least one value."));
        }

        CheckList(id.ExeSha256, "$.id.exeSha256", problems, (hash, path) =>
        {
            if (hash is null || !Sha256Pattern().IsMatch(hash))
            {
                problems.Add(Invalid(path, "A SHA-256 value is 64 lowercase hexadecimal digits."));
            }
        });

        if (!TitleId.IsValidSlug(id.Slug))
        {
            problems.Add(Invalid(
                "$.id.slug",
                "A slug is lowercase ASCII letters and digits joined by single hyphens, at most 64 characters long."));
        }
    }

    private static void CheckExecutable(ExecutableSpec executable, List<CompatProblem> problems)
    {
        if (CheckText(executable.Path, "$.executable.path", problems) && !IsRelativePath(executable.Path))
        {
            problems.Add(Invalid("$.executable.path", RelativePathRule));
        }

        const string WorkingDirectory = "$.executable.workingDirectory";
        if (executable.WorkingDirectory is { } directory && CheckText(directory, WorkingDirectory, problems)
            && directory != "." && !IsRelativePath(directory))
        {
            problems.Add(Invalid(
                WorkingDirectory,
                "The working directory is . for the install folder, or a relative path. " + RelativePathRule));
        }

        // Duplicate arguments are allowed: a command line may repeat a switch.
        if (executable.Arguments is { } arguments)
        {
            for (var i = 0; i < arguments.Count; i++)
            {
                var path = CompatPath.Index("$.executable.arguments", i);
                if (arguments[i] is null || arguments[i].Contains('\0', StringComparison.Ordinal))
                {
                    problems.Add(Invalid(path, "An argument holds no NUL character."));
                }
                else
                {
                    CheckText(arguments[i], path, problems);
                }
            }
        }
    }

    private static void CheckReport(TestReport? report, string path, bool steamTitle, List<CompatProblem> problems)
    {
        if (report is null)
        {
            problems.Add(new CompatProblem(CompatRule.Type, path, "A report is an object."));
            return;
        }

        if (!DevicePattern().IsMatch(report.Device ?? string.Empty))
        {
            problems.Add(Invalid(path + ".device", "The device is a model identifier such as iPhone18,1."));
        }

        if (!IosVersionPattern().IsMatch(report.IosVersion ?? string.Empty))
        {
            problems.Add(Invalid(
                path + ".iosVersion", "The iOS version is written with its build, such as 27.2 (24B119)."));
        }

        var version = report.PaneportVersion ?? string.Empty;
        if (!ReleaseTagPattern().IsMatch(version) && !CommitHashPattern().IsMatch(version))
        {
            problems.Add(Invalid(
                path + ".paneportVersion", "The version is a release tag such as v0.1.0, or a full commit hash."));
        }

        var build = report.GameBuild ?? string.Empty;
        if (steamTitle ? !SteamBuildPattern().IsMatch(build) : !Sha256Pattern().IsMatch(build))
        {
            problems.Add(Invalid(
                path + ".gameBuild",
                steamTitle
                    ? "A Steam title's game build is its Steam build ID."
                    : "A local title's game build is the SHA-256 of its program file."));
        }

        CheckNamed<CompatRating>(report.Rating, CompatNames.Rating, path + ".rating", problems);
        if (report.Rating == CompatRating.Untested)
        {
            problems.Add(Invalid(path + ".rating", "A report observes a rating; untested is not one."));
        }

        if (!EvidencePattern().IsMatch(report.Evidence ?? string.Empty))
        {
            problems.Add(Invalid(
                path + ".evidence", "The evidence is the path of a record docs/evidence/YYYY-MM-DD-<topic>.md."));
        }

        CheckFrameRate(report.FpsMedian, path + ".fpsMedian", problems);
        CheckFrameRate(report.FpsLow1, path + ".fpsLow1", problems);
        CheckRange(report.PeakMemoryMiB, IntRange.PeakMemoryMiB, path + ".peakMemoryMiB", problems);
        CheckNamed(report.ThermalState, CompatNames.ThermalState, path + ".thermalState", problems);
        CheckText(report.Notes, path + ".notes", problems);

        if (report.Rating is CompatRating.Perfect or CompatRating.Playable or CompatRating.Runs)
        {
            const string Measured = "A rating of runs or better comes with the frame rates and the peak memory.";
            if (report.FpsMedian is null)
            {
                problems.Add(Missing(path + ".fpsMedian", Measured));
            }

            if (report.FpsLow1 is null)
            {
                problems.Add(Missing(path + ".fpsLow1", Measured));
            }

            if (report.PeakMemoryMiB is null)
            {
                problems.Add(Missing(path + ".peakMemoryMiB", Measured));
            }
        }
    }

    // C-0008 section 5, for a reviewed entry: a stated direct follows from the entry's own drm,
    // whatever the device's classification adds, and the entry names the program that the Direct
    // path starts (C-0007 section 5). A stated dock is what the rule derives from any other drm,
    // unless that drm sets ceg to no and no marker to true, which the device's classification could
    // still turn into direct. A local title shows no Steam marker.
    private static void CheckStatedLaunch(TitleEntry entry, List<CompatProblem> problems)
    {
        if (entry.Launch == LaunchPath.Direct && !(LaunchRule.AllowsDirect(entry.Drm) && entry.Executable is not null))
        {
            problems.Add(new CompatProblem(
                CompatRule.Launch,
                "$.launch",
                "An entry that states direct names its executable and has steamApi and steamStub false and ceg no "
                + "in its own drm."));
        }

        if (entry.Launch == LaunchPath.Dock
            && entry.Drm is { Ceg: CegStatus.No, SteamApi: not true, SteamStub: not true })
        {
            problems.Add(new CompatProblem(
                CompatRule.Launch,
                "$.launch",
                "An entry whose own drm has ceg no states dock only with steamApi or steamStub true there, "
                + "because the device's classification could otherwise allow the Direct path."));
        }

        // Only a well-formed local id counts; an id with both members is reported as such alone.
        if (entry.Id.ExeSha256 is null || entry.Id.SteamAppId is not null)
        {
            return;
        }

        const string Marker = "A local title shows no Steam marker (C-0008 section 5).";
        if (entry.Drm?.SteamApi == true)
        {
            problems.Add(new CompatProblem(CompatRule.Launch, "$.drm.steamApi", Marker));
        }

        if (entry.Drm?.SteamStub == true)
        {
            problems.Add(new CompatProblem(CompatRule.Launch, "$.drm.steamStub", Marker));
        }

        if (entry.Drm?.Ceg == CegStatus.Yes)
        {
            problems.Add(new CompatProblem(CompatRule.Launch, "$.drm.ceg", Marker));
        }

        if (entry.Launch == LaunchPath.Dock)
        {
            problems.Add(new CompatProblem(
                CompatRule.Launch, "$.launch", "A local title is launched only on the Direct path."));
        }

        if (entry.Executable is null)
        {
            problems.Add(Missing("$.executable", "A local title names the program that its exeSha256 values hash."));
        }
    }

    // What only the user chooses, which no reviewed entry states (C-0008 section 2).
    private static void CheckReviewedLayer(TitleEntry entry, List<CompatProblem> problems)
    {
        if (entry.WithoutSteam is not null)
        {
            problems.Add(new CompatProblem(
                CompatRule.BundledLayer,
                "$.withoutSteam",
                "Starting without Steam is the user's choice, which only the device layer holds (C-0008 section 2)."));
        }

        if (entry.Graphics?.HeatPreset is not null)
        {
            problems.Add(new CompatProblem(
                CompatRule.BundledLayer,
                "$.graphics.heatPreset",
                "A title's heat preset is the user's choice, which only the device layer holds (C-0008 section 2)."));
        }

        CheckShipped(entry.ControlPresets?.Gamepad?.Preset, "$.controlPresets.gamepad.preset", problems);
        CheckShipped(entry.ControlPresets?.KeyboardMouse?.Preset, "$.controlPresets.keyboardMouse.preset", problems);
    }

    // A preset of the user's own lies on one device, so only a layer of that device can name it.
    private static void CheckShipped(string? preset, string path, List<CompatProblem> problems)
    {
        if (ControlPresetNames.IsOwn(preset))
        {
            problems.Add(new CompatProblem(
                CompatRule.BundledLayer,
                path,
                "A reviewed entry names no preset of the user's own (C-0008 section 2)."));
        }
    }

    // The device layer holds the computed classification and the user's overrides (C-0008 section 1).
    private static void CheckDeviceLayer(TitleEntry entry, List<CompatProblem> problems)
    {
        if (entry.Launch is not null)
        {
            problems.Add(new CompatProblem(
                CompatRule.DeviceLayer, "$.launch", "The device layer never holds launch, which follows from drm."));
        }

        if (entry.Rating is not null)
        {
            problems.Add(new CompatProblem(
                CompatRule.DeviceLayer, "$.rating", "Only a reviewed entry holds a rating."));
        }

        if (entry.Reports is not null)
        {
            problems.Add(new CompatProblem(
                CompatRule.DeviceLayer, "$.reports", "Only a reviewed entry holds reports."));
        }

        // The choice is about a game from Steam. A program that the user added is refused as soon
        // when a file of Steam's is in it, and nothing says that the user owns it (C-0008 section 5).
        if (entry.WithoutSteam is not null && entry.Id.SteamAppId is null)
        {
            problems.Add(new CompatProblem(
                CompatRule.DeviceLayer, "$.withoutSteam", "Only a Steam title can be started without Steam."));
        }

        // An older version let the user declare that a local title's main program has no CEG, and stored
        // no with that program's hash alone in exeSha256. Nothing writes it now, and it decides nothing,
        // but an entry that holds it is still read (C-0008 section 2). Nothing else sets ceg here.
        var local = entry.Id.SteamAppId is null && entry.Id.ExeSha256 is { Count: 1 };
        if (entry.Drm?.Ceg is { } ceg && ceg != CegStatus.Unknown && !(local && ceg == CegStatus.No))
        {
            problems.Add(new CompatProblem(
                CompatRule.DeviceLayer,
                "$.drm.ceg",
                "The device's classification cannot detect CEG, so its ceg is unknown, or no in a local title's "
                + "entry from an older version; only a reviewed entry sets it otherwise (C-0007 section 5)."));
        }
    }

    private static void CheckNamed<TEnum>(
        TEnum? value, JsonNames<TEnum> names, string path, List<CompatProblem> problems)
        where TEnum : struct, Enum
    {
        if (value is { } named && !names.HasName(named))
        {
            problems.Add(Invalid(path, names.Expected));
        }
    }

    // The form of a layout's name, the schema's $defs/layoutName. Whether the app ships a layout of
    // that name is no rule of a file: an unknown name shows the standard layout, so that an older app
    // reads a newer entry (docs/design/input.md section 10).
    private static void CheckLayoutName(string? name, string path, List<CompatProblem> problems)
    {
        if (name is not null && !(name.Length <= MaxLayoutNameLength && LayoutNamePattern().IsMatch(name)))
        {
            problems.Add(Invalid(
                path,
                "A layout name is lowercase ASCII letters and digits joined by single hyphens, at most 64 characters long."));
        }
    }

    private static void CheckPresetName(string? name, string path, List<CompatProblem> problems)
    {
        if (name is not null && !ControlPresetNames.IsName(name))
        {
            problems.Add(Invalid(
                path,
                "A preset's name is lowercase ASCII letters and digits joined by single hyphens, "
                + "at most 64 characters long."));
        }
    }

    private static void CheckRange(int? value, IntRange range, string path, List<CompatProblem> problems)
    {
        if (value is { } number && !range.Contains(number))
        {
            problems.Add(Invalid(path, range.Message));
        }
    }

    private static void CheckFrameRate(double? value, string path, List<CompatProblem> problems)
    {
        if (value is { } rate && !(double.IsFinite(rate) && rate > 0))
        {
            problems.Add(Invalid(path, "A frame rate is greater than 0."));
        }
    }

    // Checks each item, and that no item appears twice: the schema's lists are sets.
    private static void CheckList<T>(
        IReadOnlyList<T>? items, string path, List<CompatProblem> problems, Action<T, string> checkItem)
    {
        if (items is null)
        {
            return;
        }

        var seen = new HashSet<T>();
        for (var i = 0; i < items.Count; i++)
        {
            var itemPath = CompatPath.Index(path, i);
            checkItem(items[i], itemPath);
            if (items[i] is not null && !seen.Add(items[i]))
            {
                problems.Add(Invalid(itemPath, "The item appears twice in the list."));
            }
        }
    }

    // Checks that each key is on the allow-list and each value is text. A list that gives its keys values
    // to choose from has checkValue say why a value is not one of them.
    private static void CheckMap(
        IReadOnlyDictionary<string, string>? map,
        string path,
        IReadOnlySet<string> allowed,
        string kind,
        List<CompatProblem> problems,
        Func<string, string, string?>? checkValue = null)
    {
        if (map is null)
        {
            return;
        }

        foreach (var key in map.Keys.Order(StringComparer.Ordinal))
        {
            var keyPath = CompatPath.Property(path, key);
            if (!allowed.Contains(key))
            {
                problems.Add(new CompatProblem(
                    CompatRule.NotAllowed, keyPath, $"The {kind} is not on the schema's allow-list."));
            }
            else if (map[key] is not { } value || value.Contains('\0', StringComparison.Ordinal))
            {
                problems.Add(Invalid(keyPath, "The value is a string without a NUL character."));
            }
            else if (CheckText(value, keyPath, problems) && checkValue?.Invoke(key, value) is { } message)
            {
                problems.Add(Invalid(keyPath, message));
            }
        }
    }

    // Why a value is not one that its translator option takes, or null.
    private static string? TranslatorValueProblem(string key, string value) =>
        TranslatorOptions.Find(key) is { } option && !option.Accepts(value)
            ? $"The option takes {string.Join(" or ", option.Values)}."
            : null;

    // Only white space, as the schema's name pattern reads in each dialect of regular expression.
    // char.IsWhiteSpace counts the units of .NET's \s, U+0085 among them, and the code adds U+FEFF,
    // which only ECMA-262's \s counts. The pattern names both, and every other unit outside ASCII
    // that .NET's ECMAScript option leaves out of \s (docs/design/compat-db.md section 9).
    internal static bool IsBlank(string text) =>
        text.All(character => char.IsWhiteSpace(character) || character == (char)0xFEFF);

    // Text that a file can hold, where every surrogate is half of a pair. The writer would replace an
    // unpaired one with U+FFFD, and the file would hold another value than the one checked. A file
    // that is read holds none, so only an entry made in code can break this.
    private static bool CheckText(string? text, string path, List<CompatProblem> problems)
    {
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var length) != OperationStatus.Done)
            {
                problems.Add(Invalid(path, "The text holds a UTF-16 surrogate without its pair."));
                return false;
            }

            rest = rest[length..];
        }

        return true;
    }

    private static CompatProblem Invalid(string path, string message) => new(CompatRule.InvalidValue, path, message);

    private static CompatProblem Missing(string path, string message) => new(CompatRule.MissingField, path, message);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*\\z")]
    private static partial Regex LayoutNamePattern();

    [GeneratedRegex("^[0-9a-f]{64}\\z")]
    internal static partial Regex Sha256Pattern();

    [GeneratedRegex("^[A-Za-z]+[0-9]+,[0-9]+\\z")]
    private static partial Regex DevicePattern();

    [GeneratedRegex("^[0-9]+\\.[0-9]+(\\.[0-9]+)? \\([0-9]+[A-Z][0-9]+[a-z]?\\)\\z")]
    private static partial Regex IosVersionPattern();

    [GeneratedRegex("^v(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\\.[0-9A-Za-z-]+)*)?\\z")]
    private static partial Regex ReleaseTagPattern();

    [GeneratedRegex("^[0-9a-f]{40}\\z")]
    private static partial Regex CommitHashPattern();

    [GeneratedRegex("^[1-9][0-9]{0,19}\\z")]
    private static partial Regex SteamBuildPattern();

    [GeneratedRegex("^docs/evidence/[0-9]{4}-[0-9]{2}-[0-9]{2}-[a-z0-9]+(-[a-z0-9]+)*\\.md\\z")]
    private static partial Regex EvidencePattern();
}
