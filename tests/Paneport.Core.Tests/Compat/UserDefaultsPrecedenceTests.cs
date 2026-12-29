// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// The order of C-0008 section 1 with the user's defaults: for each field of both groups and each
// combination of the layers that set it, the layer that the contract's table puts last wins.
public sealed class UserDefaultsPrecedenceTests
{
    // Each field with the value that the winning layer gets, which is not the schema default, and the
    // value of every other layer that sets it.
    private static readonly Dictionary<string, Field> s_fields = new(StringComparer.Ordinal)
    {
        ["runtimes"] = new(
            Compatibility: true,
            (entry, wins) => entry with { Runtimes = [wins ? "vcredist-v14-x64" : "vcredist-v14-x86"] },
            (user, wins) => user with { Runtimes = [wins ? "vcredist-v14-x64" : "vcredist-v14-x86"] },
            effective => string.Join(',', effective.Runtimes),
            "vcredist-v14-x64",
            string.Empty),
        ["jitPoolMiB"] = new(
            Compatibility: true,
            (entry, wins) => entry with { JitPoolMiB = wins ? 300 : 400 },
            (user, wins) => user with { JitPoolMiB = wins ? 300 : 400 },
            effective => $"{effective.JitPoolMiB}",
            "300",
            string.Empty),
        ["translator"] = new(
            Compatibility: true,
            (entry, wins) => entry with { Translator = Option(wins ? "0" : "1") },
            (user, wins) => user with { Translator = Option(wins ? "0" : "1") },
            effective => effective.Translator.GetValueOrDefault("TSOEnabled") ?? string.Empty,
            "0",
            string.Empty),
        ["prefix"] = new(
            Compatibility: true,
            (entry, wins) => entry with { Prefix = wins ? PrefixMode.Isolated : PrefixMode.Shared },
            (user, wins) => user with { Prefix = wins ? PrefixMode.Isolated : PrefixMode.Shared },
            effective => $"{effective.Prefix}",
            "Isolated",
            "Shared"),
        ["renderScale"] = Graphics(
            wins => new() { RenderScale = wins ? 0.5 : 0.75 }, effective => $"{effective.RenderScale * 100}", "50", "100"),
        ["metalFx"] = Graphics(
            wins => new() { MetalFx = wins ? MetalFxMode.Spatial : MetalFxMode.Off },
            effective => $"{effective.MetalFx}",
            "Spatial",
            "Off"),
        ["frameRateCap"] = Graphics(
            wins => new() { FrameRateCap = wins ? 30 : 60 }, effective => $"{effective.FrameRateCap}", "30", string.Empty),
        ["aspectRatio"] = Graphics(
            wins => new() { AspectRatio = wins ? AspectRatio.Ratio4x3 : AspectRatio.Ratio16x9 },
            effective => $"{effective.AspectRatio}",
            "Ratio4x3",
            "Screen"),
        ["touchLayout"] = new(
            Compatibility: false,
            (entry, wins) => entry with { TouchLayout = wins ? "winner" : "other" },
            (user, wins) => user with { TouchLayout = wins ? "winner" : "other" },
            effective => effective.TouchLayout,
            "winner",
            "standard"),
        ["kind"] = Presets(
            wins => new() { Kind = wins ? ControlPresetKind.KeyboardMouse : ControlPresetKind.Gamepad },
            effective => $"{effective.ControlPresets.Kind}",
            "KeyboardMouse",
            "Gamepad"),
        ["gamepad.preset"] = Presets(
            wins => new() { Gamepad = new() { Preset = wins ? "winner" : "other" } },
            effective => effective.ControlPresets.Gamepad.Names is [var first, ..] ? first : string.Empty,
            "winner",
            string.Empty),
        ["gamepad.touchMouse"] = Presets(
            wins => new() { Gamepad = new() { TouchMouse = wins } },
            effective => $"{effective.ControlPresets.Gamepad.TouchMouse}",
            "True",
            "False"),
        ["keyboardMouse.preset"] = Presets(
            wins => new() { KeyboardMouse = new() { Preset = wins ? "winner" : "other" } },
            effective => effective.ControlPresets.KeyboardMouse.Names is [var first, ..] ? first : string.Empty,
            "winner",
            string.Empty),
        ["keyboardMouse.touchMouse"] = Presets(
            wins => new() { KeyboardMouse = new() { TouchMouse = !wins } },
            effective => $"{effective.ControlPresets.KeyboardMouse.TouchMouse}",
            "False",
            "True"),
        ["display"] = Play(
            wins => new() { Display = wins ? DisplayMode.Side : DisplayMode.Full },
            effective => $"{effective.Play.Display}",
            "Side"),
        ["controls"] = Play(
            wins => new() { Controls = wins ? ControlsMode.Controller : ControlsMode.Auto },
            effective => $"{effective.Play.Controls}",
            "Controller"),
        ["touch"] = Play(
            wins => new() { Touch = wins ? TouchMouseMode.Off : TouchMouseMode.Trackpad },
            effective => $"{effective.Play.Touch}",
            "Off"),
        ["locale"] = Play(
            wins => new() { Locale = wins ? "ja-JP" : "de-DE" }, effective => effective.Play.Locale ?? string.Empty, "ja-JP"),
    };

    public static TheoryData<string, bool, bool, bool> Combinations()
    {
        var data = new TheoryData<string, bool, bool, bool>();
        foreach (var field in s_fields.Keys)
        {
            for (var set = 0; set < 8; set++)
            {
                data.Add(field, (set & 1) != 0, (set & 2) != 0, (set & 4) != 0);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void TheLastLayerOfTheFieldsOrderWins(string name, bool bundled, bool user, bool device)
    {
        var field = s_fields[name];
        var winner = device ? "device"
            : field.Compatibility ? bundled ? "bundled" : user ? "user" : null
            : user ? "user" : bundled ? "bundled" : null;

        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            bundled ? field.Entry(TestEntries.Steam(), winner == "bundled") : null,
            device ? field.Entry(TestEntries.Steam(), winner == "device") : null,
            user ? field.User(UserDefaults.Empty, winner == "user") : null);

        Assert.Equal(winner is null ? field.Unset : field.Winning, field.Read(effective));
    }

    // A default that the user chose counts also where it is the app's own value, and one never changed does not.
    [Theory]
    [InlineData(null, AspectRatio.Ratio16x9)]
    [InlineData(AspectRatio.Screen, AspectRatio.Screen)]
    [InlineData(AspectRatio.Ratio4x3, AspectRatio.Ratio4x3)]
    public void OnlyADefaultThatWasChosenGoesBeforeTheReviewedShape(AspectRatio? chosen, AspectRatio expected)
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Graphics = new() { AspectRatio = AspectRatio.Ratio16x9 } },
            null,
            new UserDefaults { Graphics = new() { AspectRatio = chosen } });

        Assert.Equal(expected, effective.AspectRatio);
    }

    // No reviewed entry states a heat preset, so there are two layers to combine.
    [Theory]
    [InlineData(false, false, null)]
    [InlineData(true, false, HeatPreset.Saving)]
    [InlineData(false, true, HeatPreset.Performance)]
    [InlineData(true, true, HeatPreset.Performance)]
    public void TheHeatPresetIsTheDevicesOverTheUsersDefault(bool user, bool device, HeatPreset? expected)
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            null,
            device ? TestEntries.Steam() with { Graphics = new() { HeatPreset = HeatPreset.Performance } } : null,
            user ? new UserDefaults { Graphics = new() { HeatPreset = HeatPreset.Saving } } : null);

        Assert.Equal(expected, effective.HeatPreset);
    }

    [Fact]
    public void GraphicsMembersThatOneLayerSetsAreKeptBesideTheOthers()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Graphics = new() { FrameRateCap = 30 } },
            TestEntries.Steam() with { Graphics = new() { RenderScale = 0.5 } },
            new UserDefaults { Graphics = new() { MetalFx = MetalFxMode.Spatial } });

        Assert.Equal(
            (30, 0.5, MetalFxMode.Spatial), (effective.FrameRateCap, effective.RenderScale, effective.MetalFx));
    }

    [Fact]
    public void PlayMembersThatOneLayerSetsAreKeptBesideTheOthers()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Play = new() { Display = DisplayMode.Side } },
            TestEntries.Steam() with { Play = new() { Controls = ControlsMode.Controller } },
            new UserDefaults { Play = new() { Locale = "ko-KR" } });

        Assert.Equal(
            new PlaySettings { Display = DisplayMode.Side, Controls = ControlsMode.Controller, Locale = "ko-KR" },
            effective.Play);
    }

    [Fact]
    public void ControlPresetMembersThatOneLayerSetsAreKeptBesideTheOthers()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            Named(new() { Gamepad = new() { Preset = "reviewed" } }),
            Named(new() { Gamepad = new() { TouchMouse = true } }),
            new UserDefaults { ControlPresets = new() { Kind = ControlPresetKind.KeyboardMouse } });

        Assert.Equal(ControlPresetKind.KeyboardMouse, effective.ControlPresets.Kind);
        Assert.Equal(["reviewed"], effective.ControlPresets.Gamepad.Names);
        Assert.True(effective.ControlPresets.Gamepad.TouchMouse);
    }

    [Theory]
    [InlineData("mine", "chosen", "reviewed", "mine,chosen,reviewed")]
    [InlineData("reviewed", "chosen", "reviewed", "reviewed,chosen")]
    [InlineData(null, "chosen", "chosen", "chosen")]
    [InlineData(null, null, null, "")]
    public void TheNamedPresetsAreListedFromTheHighestLayerDownEachOnce(
        string? device, string? user, string? bundled, string expected)
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            Named(new() { KeyboardMouse = new() { Preset = bundled } }),
            Named(new() { KeyboardMouse = new() { Preset = device } }),
            new UserDefaults { ControlPresets = new() { KeyboardMouse = new() { Preset = user } } });

        Assert.Equal(expected, string.Join(',', effective.ControlPresets.Of(ControlPresetKind.KeyboardMouse).Names));
        Assert.Empty(effective.ControlPresets.Of(ControlPresetKind.Gamepad).Names);
    }

    [Fact]
    public void WithoutAnyLayerTheTouchMouseIsOnForKeyboardAndMouseAlone()
    {
        var presets = CompatPrecedence.Merge(TestEntries.SteamId, null, null).ControlPresets;

        Assert.Equal(ControlPresetKind.Gamepad, presets.Kind);
        Assert.False(presets.Gamepad.TouchMouse);
        Assert.True(presets.KeyboardMouse.TouchMouse);
    }

    [Fact]
    public void TranslatorOptionsMergeKeyByKeyOverThreeLayers()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Translator = Option("0", "VectorTSOEnabled") },
            TestEntries.Steam() with { Translator = Option("1", "MemcpySetTSOEnabled") },
            new UserDefaults { Translator = Option("1") });

        Assert.Equal(
            ["MemcpySetTSOEnabled=1", "TSOEnabled=1", "VectorTSOEnabled=0"],
            effective.Translator.Select(pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AReviewedDrmValueStillWinsBesideTheUsersDefaults()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Drm = new() { SteamApi = true } },
            TestEntries.Steam() with { Drm = TestEntries.Clean },
            new UserDefaults { Prefix = PrefixMode.Isolated });

        Assert.True(effective.Drm?.SteamApi);
    }

    [Fact]
    public void TheDeviceStillCannotMakeABlockedTitleDirectBesideTheUsersDefaults()
    {
        var effective = CompatPrecedence.Merge(
            TestEntries.SteamId,
            TestEntries.Steam() with { Drm = new() { SteamApi = true }, Executable = new() { Path = "Orchard.exe" } },
            TestEntries.Steam() with { Drm = TestEntries.Clean },
            new UserDefaults { Play = new() { Locale = "ja-JP" } });

        Assert.Equal(LaunchDecision.Dock, effective.Launch);
    }

    private static Dictionary<string, string> Option(string value, string key = "TSOEnabled") => new() { [key] = value };

    private static Field Graphics(
        Func<bool, GraphicsSettings> set, Func<EffectiveTitleSettings, string> read, string winning, string unset) => new(
        Compatibility: false,
        (entry, wins) => entry with { Graphics = set(wins) },
        (user, wins) => user with { Graphics = set(wins) },
        read,
        winning,
        unset);

    private static TitleEntry Named(ControlPresetSettings presets) =>
        TestEntries.Steam() with { ControlPresets = presets };

    private static Field Presets(
        Func<bool, ControlPresetSettings> set,
        Func<EffectiveTitleSettings, string> read,
        string winning,
        string unset) => new(
        Compatibility: false,
        (entry, wins) => entry with { ControlPresets = set(wins) },
        (user, wins) => user with { ControlPresets = set(wins) },
        read,
        winning,
        unset);

    private static Field Play(Func<bool, PlaySettings> set, Func<EffectiveTitleSettings, string> read, string winning) => new(
        Compatibility: false,
        (entry, wins) => entry with { Play = set(wins) },
        (user, wins) => user with { Play = set(wins) },
        read,
        winning,
        string.Empty);

    private sealed record Field(
        bool Compatibility,
        Func<TitleEntry, bool, TitleEntry> Entry,
        Func<UserDefaults, bool, UserDefaults> User,
        Func<EffectiveTitleSettings, string> Read,
        string Winning,
        string Unset);
}
