// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Settings;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// S6.4.1: compat/schema/title.schema.json read as plain JSON. It implements C-0008 section 2 and
// agrees with the lists, defaults and names that the code checks.
public sealed partial class TitleSchemaTests
{
    private static readonly JsonNode s_schema = JsonNode.Parse(
        File.ReadAllText(CompatTestFiles.Repository("compat", "schema", "title.schema.json")))!;

    private static JsonNode Properties => s_schema["properties"]!;

    [Fact]
    public void SchemaIsJsonOfDraft202012()
    {
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", (string?)s_schema["$schema"]);
        Assert.Equal("object", (string?)s_schema["type"]);
    }

    [Fact]
    public void SchemaDefinesTheFieldsOfC0008AndNoOthers()
    {
        // C-0008 section 2, in its order, and section 4 for the reports. helperExecutables is an optional
        // field that S8.1.6 added by the rule of C-0008 section 5 (docs/design/pseudo-processes.md
        // section 10.2), and so is graphics.aspectRatio of S8.4.7 (docs/design/compat-db.md).
        Assert.Equal(
            [
                "schemaVersion", "id", "name", "executable", "architecture", "drm", "launch",
                "withoutSteam", "graphicsApi",
                "runtimes", "memoryEstimateMiB", "jitPoolMiB", "translator", "graphics", "environment",
                "helperPolicy", "prefix", "touchLayout", "controlPresets", "play", "rating",
                "reports",
            ],
            PropertyNames(s_schema));
        Assert.Equal(["steamAppId", "exeSha256", "slug"], PropertyNames(Definition("id")));
        Assert.Equal(["path", "workingDirectory", "arguments"], PropertyNames(Definition("executable")));
        Assert.Equal(["steamApi", "steamStub", "steamAppIdFile", "ceg"], PropertyNames(Definition("drm")));
        Assert.Equal(
            ["renderScale", "metalFx", "frameRateCap", "aspectRatio", "heatPreset"],
            PropertyNames(Definition("graphics")));
        Assert.Equal(["kind", "gamepad", "keyboardMouse"], PropertyNames(Definition("controlPresets")));
        Assert.Equal(["preset", "touchMouse"], PropertyNames(Definition("controlPreset")));
        Assert.Equal(["display", "controls", "touch", "locale"], PropertyNames(Definition("play")));
        Assert.Equal(["blockedExecutables", "helperExecutables"], PropertyNames(Definition("helperPolicy")));
        Assert.Equal(
            [
                "date", "device", "iosVersion", "paneportVersion", "gameBuild", "rating", "evidence", "fpsMedian",
                "fpsLow1", "peakMemoryMiB", "thermalState", "notes",
            ],
            PropertyNames(Definition("report")));
        Assert.Equal(
            ["date", "device", "iosVersion", "paneportVersion", "gameBuild", "rating", "evidence"],
            Strings(Definition("report")["required"]));

        string[] objects =
        [
            "id", "executable", "drm", "graphics", "controlPresets", "controlPreset", "helperPolicy", "report",
        ];
        Assert.False((bool)s_schema["additionalProperties"]!);
        Assert.All(objects, name => Assert.False((bool)Definition(name)["additionalProperties"]!));
    }

    [Fact]
    public void SchemaNamesTheFieldsTheCodeWrites()
    {
        // An entry that sets every field, written by the code, has the schema's names at each level.
        // A Steam title's id and a local title's id together name every member of id.
        var written = JsonNode.Parse(TitleEntryJson.Write(FullEntry(), CompatLayer.Bundled))!;
        var localId = JsonNode.Parse(TitleEntryJson.Write(TestEntries.Local(), CompatLayer.Bundled))!["id"]!;

        var chosenAlone = JsonNode.Parse(TitleEntryJson.Write(
            TestEntries.Steam() with { WithoutSteam = true }, CompatLayer.Device))!;

        // withoutSteam is the one field of the root that only the device layer holds.
        Assert.Equal(PropertyNames(s_schema).Where(name => name != "withoutSteam"), PropertyNames(written));
        Assert.Contains("withoutSteam", PropertyNames(chosenAlone));
        Assert.Equal(
            PropertyNames(Definition("id")).Order(StringComparer.Ordinal),
            PropertyNames(written["id"]!).Union(PropertyNames(localId)).Order(StringComparer.Ordinal));
        Assert.Equal(PropertyNames(Definition("executable")), PropertyNames(written["executable"]!));
        Assert.Equal(PropertyNames(Definition("drm")), PropertyNames(written["drm"]!));

        // heatPreset is the one field that only the device layer holds.
        var chosen = TestEntries.Steam() with { Graphics = new GraphicsSettings { HeatPreset = HeatPreset.Saving } };
        var device = JsonNode.Parse(TitleEntryJson.Write(chosen, CompatLayer.Device))!;
        Assert.Equal(
            PropertyNames(Definition("graphics")),
            PropertyNames(written["graphics"]!).Union(PropertyNames(device["graphics"]!)));
        var presets = written["controlPresets"]!;
        Assert.Equal(PropertyNames(Definition("controlPresets")), PropertyNames(presets));
        Assert.Equal(PropertyNames(Definition("controlPreset")), PropertyNames(presets["gamepad"]!));
        Assert.Equal(PropertyNames(Definition("controlPreset")), PropertyNames(presets["keyboardMouse"]!));
        Assert.Equal(PropertyNames(Definition("play")), PropertyNames(written["play"]!));
        Assert.Equal(PropertyNames(Definition("helperPolicy")), PropertyNames(written["helperPolicy"]!));
        Assert.Equal(PropertyNames(Definition("report")), PropertyNames(written["reports"]![0]!));
    }

    [Fact]
    public void EnvironmentAllowListHoldsNoSteamVariable()
    {
        var environment = Properties["environment"]!;

        // Only the listed names are allowed, and none of them is one that steam_api reads
        // (C-0008 section 5). Windows reads environment names in any letter case.
        Assert.False((bool)environment["additionalProperties"]!);
        Assert.DoesNotContain(
            PropertyNames(environment), name => name.StartsWith("steam", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ListsMatchTheCode()
    {
        Assert.False((bool)Properties["translator"]!["additionalProperties"]!);
        Assert.Equal(Sorted(CompatLists.EnvironmentKeys), Sorted(PropertyNames(Properties["environment"]!)));
        Assert.Equal(Sorted(CompatLists.TranslatorKeys), Sorted(PropertyNames(Properties["translator"]!)));
        Assert.Equal(Sorted(CompatLists.RuntimeIds), Sorted(Strings(Definition("runtime")["enum"])));
    }

    [Fact]
    public void TranslatorOptionsMatchTheTable()
    {
        // S6.6.2: each option of the table is a property of the schema, and it takes the table's values
        // as an enum, so the schema refuses the values that the code refuses and no others.
        var translator = Properties["translator"]!["properties"]!;

        Assert.All(TranslatorOptions.All, option =>
        {
            Assert.NotNull(translator[option.Key]);
            Assert.Equal(option.Values, Strings(translator[option.Key]!["enum"]));
            Assert.False(string.IsNullOrWhiteSpace((string?)translator[option.Key]!["description"]));
        });
    }

    [Fact]
    public void TheSessionOwnsTheVariablesThatItSetsItself()
    {
        // The session sets the locale, the DLL overrides and DXMT's cache and configuration, and it makes
        // FEX's variables from the translator table. An entry's environment holds none of them, so no
        // entry can name a variable that the session then overwrites or that overwrites the session's.
        string[] owned =
        [
            "LANG", "LC_ALL", "WINEDLLOVERRIDES", "DXMT_CONFIG", "DXMT_METALFX_SPATIAL_SWAPCHAIN", "DXMT_SHADER_CACHE", "DXMT_SHADER_CACHE_PATH",
        ];

        Assert.All(owned, name => Assert.DoesNotContain(name, CompatLists.EnvironmentKeys));
        Assert.DoesNotContain(
            CompatLists.EnvironmentKeys, name => name.StartsWith("FEX_", StringComparison.OrdinalIgnoreCase));
        Assert.All(
            TranslatorOptions.All,
            option => Assert.DoesNotContain(option.Variable, CompatLists.EnvironmentKeys));
    }

    [Fact]
    public void RangesMatchTheCode()
    {
        // The model keeps these integers in an int, or a uint for the app ID, and the code checks the
        // same bounds. The slug's length is TitleId's.
        (JsonNode Clause, IntRange Range)[] integers =
        [
            (Definition("id")["properties"]!["steamAppId"]!, IntRange.SteamAppId),
            (Properties["memoryEstimateMiB"]!, IntRange.MemoryEstimateMiB),
            (Properties["jitPoolMiB"]!, IntRange.JitPoolMiB),
            (Definition("graphics")["properties"]!["frameRateCap"]!, IntRange.FrameRateCap),
            (Definition("report")["properties"]!["peakMemoryMiB"]!, IntRange.PeakMemoryMiB),
        ];

        Assert.All(integers, integer =>
        {
            Assert.Equal(integer.Range.Minimum, (long)integer.Clause["minimum"]!);
            Assert.Equal(integer.Range.Maximum, (long)integer.Clause["maximum"]!);
        });
        Assert.Equal(TitleId.MaxSlugLength, (int)Definition("slug")["maxLength"]!);
        Assert.Equal(TitleEntryRules.MaxLayoutNameLength, (int)Definition("layoutName")["maxLength"]!);
    }

    [Fact]
    public void LayoutNameFormAgreesWithTheCode()
    {
        // The schema checks the form of a layout name, and the code checks the same form. The names of
        // the layouts that the app ships are of that form. The samples hold no line feed: .NET's $
        // also matches before a final one, as for the slug, and the code ends the pattern with \z.
        var pattern = (string)Definition("layoutName")["pattern"]!;
        var maxLength = (int)Definition("layoutName")["maxLength"]!;
        Regex[] dialects = [new(pattern), new(pattern, RegexOptions.ECMAScript)];
        string[] samples =
        [
            PadLayout.StandardName, "a", "7", "left-handed", "left-handed-2", "a1-b2-c3", new('a', maxLength),
            new('a', maxLength + 1), string.Empty, "Standard", "STANDARD", "left_handed", "left handed", "-left",
            "left-", "left--handed", "left.handed", "left/handed", " standard", "standard ", "caf" + (char)0xE9,
            ((char)0x661).ToString(), "standard" + (char)0x0 + "x",
        ];

        var disagreements = new List<string>();
        var accepted = new List<string>();
        foreach (var sample in samples)
        {
            var entry = TestEntries.Steam() with { TouchLayout = sample };
            var readsInCode = !TitleEntryJson.Validate(entry, CompatLayer.Bundled)
                .Any(problem => problem.Path == "$.touchLayout");
            if (readsInCode)
            {
                accepted.Add(sample);
            }

            foreach (var dialect in dialects)
            {
                var readsInSchema = sample.Length <= maxLength && dialect.IsMatch(sample);
                if (readsInSchema != readsInCode)
                {
                    disagreements.Add($"'{sample}' ({dialect.Options}): schema {readsInSchema}, code {readsInCode}");
                }
            }
        }

        Assert.Empty(disagreements);

        // The agreement is not an empty one: both accept these samples and refuse the others.
        Assert.Equal(
            [PadLayout.StandardName, "a", "7", "left-handed", "left-handed-2", "a1-b2-c3", new string('a', maxLength)],
            accepted);
    }

    [Fact]
    public void PresetNameFormAgreesWithTheCode()
    {
        // As for the layout name, for a reviewed entry, which names no preset of the user's own.
        var clause = Definition("presetName");
        var pattern = (string)clause["pattern"]!;
        var forbidden = (string)clause["not"]!["pattern"]!;
        var maxLength = (int)clause["maxLength"]!;
        RegexOptions[] dialects = [RegexOptions.None, RegexOptions.ECMAScript];
        string[] samples =
        [
            "a", "standard", "left-handed-2", "own", "owner", "my-own-keys", new('a', maxLength),
            new('a', maxLength + 1), string.Empty, "Standard", "left_handed", "left handed", "-left", "left-",
            "own-", "own-keys", "own-0123456789abcdef0123456789abcdef",
        ];

        var disagreements = new List<string>();
        var accepted = new List<string>();
        foreach (var sample in samples)
        {
            var entry = TestEntries.Steam() with
            {
                ControlPresets = new() { Gamepad = new() { Preset = sample } },
            };
            var readsInCode = TitleEntryJson.Validate(entry, CompatLayer.Bundled).Count == 0;
            if (readsInCode)
            {
                accepted.Add(sample);
            }

            foreach (var dialect in dialects)
            {
                var readsInSchema = sample.Length <= maxLength && Regex.IsMatch(sample, pattern, dialect)
                    && !Regex.IsMatch(sample, forbidden, dialect);
                if (readsInSchema != readsInCode)
                {
                    disagreements.Add($"'{sample}' ({dialect}): schema {readsInSchema}, code {readsInCode}");
                }
            }
        }

        Assert.Empty(disagreements);
        Assert.Equal(
            ["a", "standard", "left-handed-2", "own", "owner", "my-own-keys", new string('a', maxLength)], accepted);
    }

    [Fact]
    public void NamePatternFindsTheSameBlankNamesAsTheCode()
    {
        // Besides \s, the pattern names each white-space unit outside ASCII, so that .NET's dialect and
        // its ECMAScript option, whose \s is ASCII only, read it as the code does (compat-db.md
        // section 9). JsonSchema.Net, which PowerShell's Test-Json is built on, uses the ECMAScript
        // option; tools/CheckCompat.cs reads \s as ECMA-262 does.
        var pattern = (string)Properties["name"]!["pattern"]!;
        Regex[] dialects = [new(pattern), new(pattern, RegexOptions.ECMAScript)];

        var disagreements = new List<string>();
        for (var code = 0; code <= char.MaxValue; code++)
        {
            var name = ((char)code).ToString();
            foreach (var dialect in dialects)
            {
                if (dialect.IsMatch(name) == TitleEntryRules.IsBlank(name))
                {
                    disagreements.Add($"U+{code:X4} ({dialect.Options})");
                }
            }
        }

        Assert.Empty(disagreements);
    }

    [Fact]
    public void TargetDevicesMatchTheDesignDocument()
    {
        // The rows of the target device table in docs/design/compat-db.md, up to the next heading.
        var document = File.ReadAllLines(CompatTestFiles.Repository("docs", "design", "compat-db.md"));
        var start = Array.FindIndex(
            document, line => line.StartsWith('#') && line.EndsWith("Target devices", StringComparison.Ordinal));
        Assert.True(start >= 0, "The design document has no Target devices section.");
        var documented = document
            .Skip(start + 1)
            .TakeWhile(line => !line.StartsWith('#'))
            .Where(line => line.StartsWith('|'))
            .SelectMany(line => ModelIdentifier().Matches(line).Select(match => match.Groups[1].Value))
            .ToArray();

        Assert.NotEmpty(documented);
        Assert.Equal(Sorted(documented), Sorted(Strings(Definition("targetDevices")["enum"])));
    }

    [Fact]
    public void DefaultsMatchWhatTheMergeGivesWithoutEntries()
    {
        var defaults = CompatPrecedence.Merge(TestEntries.SteamId, null, null);
        var graphics = Definition("graphics")["properties"]!;

        Assert.Equal("shared", (string?)Properties["prefix"]!["default"]);
        Assert.Equal(PrefixMode.Shared, defaults.Prefix);
        Assert.Equal(PadLayout.StandardName, (string?)Properties["touchLayout"]!["default"]);
        Assert.Equal(PadLayout.StandardName, defaults.TouchLayout);
        Assert.Equal("untested", (string?)Properties["rating"]!["default"]);
        Assert.Equal(CompatRating.Untested, defaults.Rating);
        Assert.Equal(1.0, (double)graphics["renderScale"]!["default"]!);
        Assert.Equal(1.0, defaults.RenderScale);
        Assert.Equal("off", (string?)graphics["metalFx"]!["default"]);
        Assert.Equal(MetalFxMode.Off, defaults.MetalFx);
        Assert.Equal("screen", (string?)graphics["aspectRatio"]!["default"]);
        Assert.Equal(AspectRatio.Screen, defaults.AspectRatio);

        JsonNode[] lists =
        [
            Properties["graphicsApi"]!,
            Properties["runtimes"]!,
            Properties["reports"]!,
            Definition("executable")["properties"]!["arguments"]!,
            Definition("helperPolicy")["properties"]!["blockedExecutables"]!,
            Definition("helperPolicy")["properties"]!["helperExecutables"]!,
        ];
        Assert.All(lists, list => Assert.Empty(list["default"]!.AsArray()));
        Assert.Empty(Properties["translator"]!["default"]!.AsObject());
        Assert.Empty(Properties["environment"]!["default"]!.AsObject());
        Assert.Empty(defaults.GraphicsApi);
        Assert.Empty(defaults.Runtimes);
        Assert.Empty(defaults.Reports);
        Assert.Empty(defaults.BlockedExecutables);
        Assert.Empty(defaults.HelperExecutables);
        Assert.Empty(defaults.Translator);
        Assert.Empty(defaults.Environment);
        Assert.Empty(CompatPrecedence.Merge(TestEntries.LocalId, TestEntries.Local(), null).Executable!.Arguments!);
    }

    [Fact]
    public void NothingThatAllowsALaunchHasADefault()
    {
        // drm has no default that would allow a launch, and launch follows from drm (C-0008 section 1).
        Assert.Null(Properties["launch"]!["default"]);
        Assert.Null(Definition("drm")["default"]);
        Assert.All(
            PropertyNames(Definition("drm")),
            member => Assert.Null(Definition("drm")["properties"]![member]!["default"]));

        var defaults = CompatPrecedence.Merge(TestEntries.SteamId, null, null);
        Assert.Null(defaults.Drm);
        Assert.Equal(LaunchDecision.Unclassified, defaults.Launch);
    }

    // Each value the schema lists reads, and each value of the model that the code writes is one the
    // schema lists. A value of the model without a name, such as LaunchPath.Unclassified, fails the
    // check of an entry instead.
    [Fact]
    public void ArchitecturesAgree() => AssertAgree(
        Strings(Properties["architecture"]!["enum"]),
        value => $"\"architecture\": \"{value}\"",
        Enum.GetValues<TitleArchitecture>().Select(value => TestEntries.Steam() with { Architecture = value }),
        written => (string?)written["architecture"]);

    [Fact]
    public void CegValuesAgree() => AssertAgree(
        Strings(Definition("drm")["properties"]!["ceg"]!["enum"]),
        value => $"\"drm\": {{ \"ceg\": \"{value}\" }}",
        Enum.GetValues<CegStatus>().Select(value => TestEntries.Steam() with { Drm = new() { Ceg = value } }),
        written => (string?)written["drm"]!["ceg"]);

    [Fact]
    public void LaunchPathsAgree() => AssertAgree(
        Strings(Properties["launch"]!["enum"]),
        value => $$"""
            "launch": "{{value}}", "executable": { "path": "Orchard.exe" },
            "drm": { "steamApi": {{(value == "dock" ? "true" : "false")}}, "steamStub": false, "ceg": "no" }
            """,
        Enum.GetValues<LaunchPath>().Select(value => TestEntries.Steam() with
        {
            Launch = value,
            Executable = new ExecutableSpec { Path = "Orchard.exe" },
            Drm = new() { SteamApi = value == LaunchPath.Dock, SteamStub = false, Ceg = CegStatus.No },
        }),
        written => (string?)written["launch"]);

    [Fact]
    public void GraphicsApisAgree() => AssertAgree(
        Strings(Properties["graphicsApi"]!["items"]!["enum"]),
        value => $"\"graphicsApi\": [\"{value}\"]",
        Enum.GetValues<GraphicsApi>().Select(value => TestEntries.Steam() with { GraphicsApi = [value] }),
        written => (string?)written["graphicsApi"]![0]);

    [Fact]
    public void MetalFxModesAgree() => AssertAgree(
        Strings(Definition("graphics")["properties"]!["metalFx"]!["enum"]),
        value => $"\"graphics\": {{ \"metalFx\": \"{value}\" }}",
        Enum.GetValues<MetalFxMode>().Select(value => TestEntries.Steam() with { Graphics = new() { MetalFx = value } }),
        written => (string?)written["graphics"]!["metalFx"]);

    [Fact]
    public void AspectRatiosAgree() => AssertAgree(
        Strings(Definition("graphics")["properties"]!["aspectRatio"]!["enum"]),
        value => $"\"graphics\": {{ \"aspectRatio\": \"{value}\" }}",
        Enum.GetValues<AspectRatio>().Select(value => TestEntries.Steam() with { Graphics = new() { AspectRatio = value } }),
        written => (string?)written["graphics"]!["aspectRatio"]);

    [Fact]
    public void HeatPresetsAgree() => AssertAgree(
        Strings(Definition("graphics")["properties"]!["heatPreset"]!["enum"]),
        value => $"\"graphics\": {{ \"heatPreset\": \"{value}\" }}",
        Enum.GetValues<HeatPreset>().Select(value => TestEntries.Steam() with { Graphics = new() { HeatPreset = value } }),
        written => (string?)written["graphics"]!["heatPreset"],
        CompatLayer.Device);

    [Fact]
    public void ControlPresetKindsAgree() => AssertAgree(
        Strings(Definition("controlPresets")["properties"]!["kind"]!["enum"]),
        value => $"\"controlPresets\": {{ \"kind\": \"{value}\" }}",
        Enum.GetValues<ControlPresetKind>().Select(
            value => TestEntries.Steam() with { ControlPresets = new() { Kind = value } }),
        written => (string?)written["controlPresets"]!["kind"]);

    [Fact]
    public void DisplayModesAgree() => AssertAgree(
        Strings(Definition("play")["properties"]!["display"]!["enum"]),
        value => $"\"play\": {{ \"display\": \"{value}\" }}",
        Enum.GetValues<DisplayMode>().Select(value => TestEntries.Steam() with { Play = new() { Display = value } }),
        written => (string?)written["play"]!["display"]);

    [Fact]
    public void ControlsModesAgree() => AssertAgree(
        Strings(Definition("play")["properties"]!["controls"]!["enum"]),
        value => $"\"play\": {{ \"controls\": \"{value}\" }}",
        Enum.GetValues<ControlsMode>().Select(value => TestEntries.Steam() with { Play = new() { Controls = value } }),
        written => (string?)written["play"]!["controls"]);

    [Fact]
    public void TouchModesAgree() => AssertAgree(
        Strings(Definition("play")["properties"]!["touch"]!["enum"]),
        value => $"\"play\": {{ \"touch\": \"{value}\" }}",
        Enum.GetValues<TouchMouseMode>().Select(value => TestEntries.Steam() with { Play = new() { Touch = value } }),
        written => (string?)written["play"]!["touch"]);

    [Fact]
    public void LocalesAreThoseTheAppOffers() => AssertAgree(
        Strings(Definition("play")["properties"]!["locale"]!["enum"]),
        value => $"\"play\": {{ \"locale\": \"{value}\" }}",
        LocaleOption.Supported.Select(option => TestEntries.Steam() with { Play = new() { Locale = option.Tag } }),
        written => (string?)written["play"]!["locale"]);

    [Fact]
    public void PrefixModesAgree() => AssertAgree(
        Strings(Properties["prefix"]!["enum"]),
        value => $"\"prefix\": \"{value}\"",
        Enum.GetValues<PrefixMode>().Select(value => TestEntries.Steam() with { Prefix = value }),
        written => (string?)written["prefix"]);

    [Fact]
    public void RatingsAgree() => AssertAgree(
        Strings(Definition("rating")["enum"]),
        value => $"\"rating\": \"{value}\"",
        Enum.GetValues<CompatRating>().Select(value => TestEntries.Steam() with { Rating = value }),
        written => (string?)written["rating"]);

    [Fact]
    public void ObservedRatingsAgree() => AssertAgree(
        Strings(Definition("report")["properties"]!["rating"]!["enum"]),
        value => $"\"reports\": [{ReportJson(value, thermalState: null)}]",
        Enum.GetValues<CompatRating>().Select(value => TestEntries.Steam() with { Reports = [Report(value, null)] }),
        written => (string?)written["reports"]![0]!["rating"]);

    [Fact]
    public void ThermalStatesAgree() => AssertAgree(
        Strings(Definition("report")["properties"]!["thermalState"]!["enum"]),
        value => $"\"reports\": [{ReportJson("boots", value)}]",
        Enum.GetValues<ThermalState>().Select(value => TestEntries.Steam() with
        {
            Reports = [Report(CompatRating.Boots, value)],
        }),
        written => (string?)written["reports"]![0]!["thermalState"]);

    private static void AssertAgree(
        string[] schemaValues,
        Func<string, string> field,
        IEnumerable<TitleEntry> entries,
        Func<JsonNode, string?> writtenValue,
        CompatLayer layer = CompatLayer.Bundled)
    {
        foreach (var value in schemaValues)
        {
            var json = $$"""
                { "schemaVersion": 1, "id": { "steamAppId": 4100000310, "slug": "copper-orchard" },
                  "name": "Copper Orchard", {{field(value)}} }
                """;
            var result = TitleEntryJson.Read(Encoding.UTF8.GetBytes(json), layer);
            Assert.True(
                result.Status == TitleEntryStatus.Loaded, $"'{value}' did not read: {string.Join("; ", result.Problems)}");
        }

        var written = new List<string>();
        foreach (var entry in entries)
        {
            var problems = TitleEntryJson.Validate(entry, layer);
            if (problems.Count > 0)
            {
                Assert.All(problems, problem => Assert.Equal(CompatRule.InvalidValue, problem.Rule));
                continue;
            }

            written.Add(writtenValue(JsonNode.Parse(TitleEntryJson.Write(entry, layer))!)!);
        }

        Assert.Equal(Sorted(schemaValues), Sorted(written));
    }

    private static TestReport Report(CompatRating rating, ThermalState? thermalState) => new()
    {
        Date = new DateOnly(2026, 11, 2),
        Device = "iPhone18,1",
        IosVersion = "27.2 (24B119)",
        PaneportVersion = "v0.1.0",
        GameBuild = "12345678",
        Rating = rating,
        Evidence = "docs/evidence/2026-11-02-copper-orchard.md",
        FpsMedian = 30,
        FpsLow1 = 25,
        PeakMemoryMiB = 2000,
        ThermalState = thermalState,
    };

    private static string ReportJson(string rating, string? thermalState)
    {
        var thermal = thermalState is null ? string.Empty : $", \"thermalState\": \"{thermalState}\"";
        return $$"""
            { "date": "2026-11-02", "device": "iPhone18,1", "iosVersion": "27.2 (24B119)", "paneportVersion": "v0.1.0",
              "gameBuild": "12345678", "rating": "{{rating}}", "evidence": "docs/evidence/2026-11-02-copper-orchard.md",
              "fpsMedian": 30, "fpsLow1": 25, "peakMemoryMiB": 2000{{thermal}} }
            """;
    }

    // An entry with every field set, to compare the code's names with the schema's.
    private static TitleEntry FullEntry() => TestEntries.Steam() with
    {
        Executable = new ExecutableSpec { Path = "Orchard.exe", WorkingDirectory = ".", Arguments = ["-windowed"] },
        Architecture = TitleArchitecture.X64,
        Drm = new DrmClassification { SteamApi = true, SteamStub = false, SteamAppIdFile = false, Ceg = CegStatus.No },
        Launch = LaunchPath.Dock,
        GraphicsApi = [GraphicsApi.Direct3D11],
        Runtimes = ["vcredist-v14-x64"],
        MemoryEstimateMiB = 1000,
        JitPoolMiB = 512,
        Translator = new Dictionary<string, string>(),
        Graphics = new GraphicsSettings
        {
            RenderScale = 0.5,
            MetalFx = MetalFxMode.Spatial,
            FrameRateCap = 30,
            AspectRatio = AspectRatio.Ratio16x9,
        },
        Environment = new Dictionary<string, string>(),
        HelperPolicy = new HelperPolicy { BlockedExecutables = ["Reporter.exe"], HelperExecutables = ["Updater.exe"] },
        Prefix = PrefixMode.Isolated,
        TouchLayout = PadLayout.StandardName,
        ControlPresets = new ControlPresetSettings
        {
            Kind = ControlPresetKind.KeyboardMouse,
            Gamepad = new() { Preset = "beside-picture", TouchMouse = true },
            KeyboardMouse = new() { Preset = "orchard-keys", TouchMouse = false },
        },
        Play = new PlaySettings
        {
            Display = DisplayMode.Side,
            Controls = ControlsMode.OnScreen,
            Touch = TouchMouseMode.Trackpad,
            Locale = "zh-CN",
        },
        Rating = CompatRating.Runs,
        Reports = [Report(CompatRating.Runs, ThermalState.Fair) with { Notes = "Fictional." }],
    };

    private static JsonNode Definition(string name) => s_schema["$defs"]![name]!;

    // The names under "properties" of a schema, or the names of a written object.
    private static string[] PropertyNames(JsonNode node)
    {
        var properties = node["properties"] as JsonObject ?? node.AsObject();
        return [.. properties.Select(property => property.Key)];
    }

    private static string[] Strings(JsonNode? array) => [.. array!.AsArray().Select(item => (string)item!)];

    private static string[] Sorted(IEnumerable<string> values) => [.. values.Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"`(iPhone[0-9]+,[0-9]+)`")]
    private static partial Regex ModelIdentifier();
}
