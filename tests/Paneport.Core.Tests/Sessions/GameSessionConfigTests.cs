// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.4: what a session starts with, from the effective settings and the app's locale.
public sealed class GameSessionConfigTests
{
    private static readonly TitleId s_id = TitleId.Local("orchard");

    [Fact]
    public void TheConfigurationFollowsTheEntryAndTheLocale()
    {
        var (config, problem) = Create(Settings(), "de-DE", refreshRate: 120);

        Assert.Null(problem);
        Assert.Equal(
            [
                new("DXMT_CONFIG", "d3d11.preferredMaxFrameRate=60"),
                new("LANG", "de_DE.UTF-8"),
                new("LC_ALL", "de_DE.UTF-8"),
                new("WINEDLLOVERRIDES", "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"),
            ],
            config!.Environment);
        Assert.Equal("shared", config.PrefixName);
        Assert.Equal("bin/game.exe", config.Program);
        Assert.Equal(["--fullscreen", "two words"], config.Arguments);
        Assert.Equal(Path.Combine("/caches", "local-orchard"), config.ShaderCacheFolder);
        Assert.Equal(640u, config.JitPoolMiB);
        Assert.Equal(900, config.MemoryEstimateMiB);
        Assert.Equal(60, config.Graphics.FrameRateCap);
    }

    // The allow list of an entry is empty today; whatever it lets through later, these three are the app's.
    [Fact]
    public void AnEntryCannotReplaceTheVariablesOfTheApp()
    {
        var settings = Settings() with
        {
            Environment = new Dictionary<string, string>
            {
                ["LANG"] = "C",
                ["LC_ALL"] = "C",
                ["OTHER"] = "kept",
                ["WINEDLLOVERRIDES"] = "xinput1_3=n",
            },
        };

        var (config, problem) = Create(settings, "de-DE");

        Assert.Null(problem);
        Assert.Equal(
            [
                new("LANG", "de_DE.UTF-8"),
                new("LC_ALL", "de_DE.UTF-8"),
                new("OTHER", "kept"),
                new("WINEDLLOVERRIDES", "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"),
            ],
            config!.Environment);
    }

    [Fact]
    public void TheTouchLayoutOfTheEntryReachesTheConfiguration()
    {
        // An entry that names none gives the standard layout; one that names a layout keeps its name,
        // whether or not this build ships it, and the overlay decides what it shows (input.md section 10).
        var (silent, _) = Create(Settings(), "en-US");
        var (named, problem) = Create(Settings() with { TouchLayout = "wide-left" }, "en-US");

        Assert.Equal(PadLayout.StandardName, silent!.TouchLayout);
        Assert.Null(problem);
        Assert.Equal("wide-left", named!.TouchLayout);
    }

    [Fact]
    public void AnIsolatedPrefixIsNamedAfterTheTitle()
    {
        var (config, _) = Create(Settings() with { Prefix = PrefixMode.Isolated }, "en-US");

        Assert.Equal("local-orchard", config!.PrefixName);
    }

    [Theory]
    [InlineData("zh-CN", "zh_CN.UTF-8")]
    [InlineData("pt-BR", "pt_BR.UTF-8")]
    [InlineData("xx-XX", "en_US.UTF-8")]
    public void ALocaleTagBecomesAUnixName(string tag, string expected) =>
        Assert.Equal(expected, GameSessionConfig.UnixLocaleOf(tag));

    [Fact]
    public void AProgramThatTheRuntimeCannotStartIsRefused()
    {
        var plain = Settings();
        foreach (var settings in new[]
        {
            plain with { Executable = null },
            plain with { Architecture = null },
        })
        {
            var (config, problem) = Create(settings, "en-US");

            Assert.Null(config);
            Assert.NotNull(problem);
        }
    }

    [Theory]
    [InlineData(TitleArchitecture.X64)]
    [InlineData(TitleArchitecture.X86)]
    public void ATitleOfEitherArchitectureStartsAsItIs(TitleArchitecture architecture)
    {
        var (config, problem) = Create(Settings() with { Architecture = architecture }, "en-US");

        Assert.Null(problem);
        Assert.NotNull(config);
        Assert.Equal(architecture, config.Architecture);
    }

    // Program bin/game.exe: only its own folder, or none, is a working directory (steam-classification.md section 10).
    [Theory]
    [InlineData(null, true)]
    [InlineData("bin", true)]
    [InlineData("bin/", true)]
    [InlineData(".", false)]
    [InlineData("", false)]
    [InlineData("other", false)]
    [InlineData("bin/sub", false)]
    [InlineData("..", false)]
    public void AProgramInASubfolderStartsInItsOwnFolder(string? workingDirectory, bool accepted)
    {
        var plain = Settings();
        var (config, problem) = Create(
            plain with { Executable = plain.Executable! with { WorkingDirectory = workingDirectory } }, "en-US");

        Assert.Equal(accepted, config is not null);
        Assert.Equal(accepted, problem is null);
    }

    // Program game.exe in the install folder.
    [Theory]
    [InlineData(null, true)]
    [InlineData(".", true)]
    [InlineData("", true)]
    [InlineData("./", true)]
    [InlineData("bin", false)]
    [InlineData("other", false)]
    public void AProgramInTheInstallFolderStartsThere(string? workingDirectory, bool accepted)
    {
        var plain = Settings();
        var (config, _) = Create(
            plain with { Executable = new ExecutableSpec { Path = "game.exe", WorkingDirectory = workingDirectory } }, "en-US");

        Assert.Equal(accepted, config is not null);
    }

    // S6.6.2: the entry's translator options reach FEX as the variables that FEX reads.
    [Fact]
    public void TranslatorOptionsBecomeTheVariablesThatFexReads()
    {
        var settings = Settings() with
        {
            Translator = new Dictionary<string, string>
            {
                ["TSOEnabled"] = "1",
                ["VectorTSOEnabled"] = "1",
                ["MemcpySetTSOEnabled"] = "0",
            },
        };

        var (config, problem) = Create(settings, "en-US");

        Assert.Null(problem);
        Assert.Equal(
            [
                new("FEX_MEMCPYSETTSOENABLED", "0"),
                new("FEX_TSOENABLED", "1"),
                new("FEX_VECTORTSOENABLED", "1"),
                new("LANG", "en_US.UTF-8"),
                new("LC_ALL", "en_US.UTF-8"),
                new("WINEDLLOVERRIDES", "xinput1_1,xinput1_2,xinput1_3,xinput1_4,xinput9_1_0=b"),
            ],
            config!.Environment);
    }

    [Fact]
    public void EveryOptionOfTheTableMakesItsOwnVariable()
    {
        // The variable is FEX_ and the key in capitals, which is how FEX names its options.
        Assert.All(TranslatorOptions.All, option =>
        {
            Assert.Equal("FEX_" + option.Key.ToUpperInvariant(), option.Variable);
            var settings = Settings() with
            {
                Translator = new Dictionary<string, string> { [option.Key] = option.Values[0] },
            };

            var (config, problem) = Create(settings, "en-US");

            Assert.Null(problem);
            Assert.Contains(new KeyValuePair<string, string>(option.Variable, option.Values[0]), config!.Environment);
        });
    }

    // The loader allows the table's options and values only, and the allow list of the environment
    // holds no FEX variable; if settings still bring one, the option's own value wins.
    [Fact]
    public void ATranslatorOptionWinsOverAnEnvironmentVariableOfTheSameName()
    {
        var settings = Settings() with
        {
            Environment = new Dictionary<string, string> { ["FEX_TSOENABLED"] = "0" },
            Translator = new Dictionary<string, string> { ["TSOEnabled"] = "1" },
        };

        var (config, problem) = Create(settings, "en-US");

        Assert.Null(problem);
        Assert.Contains(new KeyValuePair<string, string>("FEX_TSOENABLED", "1"), config!.Environment);
        Assert.Single(config.Environment, pair => pair.Key == "FEX_TSOENABLED");
    }

    [Theory]
    [InlineData("SMCChecks", "0")]
    [InlineData("tsoenabled", "1")]
    [InlineData("TSOEnabled", "true")]
    [InlineData("TSOEnabled", "2")]
    [InlineData("TSOEnabled", "")]
    public void ATranslatorOptionOrValueThatTheTableDoesNotHoldIsRefused(string key, string value)
    {
        var settings = Settings() with { Translator = new Dictionary<string, string> { [key] = value } };

        var (config, problem) = Create(settings, "en-US");

        Assert.Null(config);
        Assert.Contains("translator option", problem, StringComparison.Ordinal);
    }

    // S6.6.3: the frame rate cap is DXMT's own option, passed in DXMT's configuration variable, when it
    // divides the refresh rate of the screen.
    [Theory]
    [InlineData(120.0, 60)]
    [InlineData(120.0, 30)]
    [InlineData(120.0, 40)]
    [InlineData(120.0, 120)]
    [InlineData(60.0, 60)]
    [InlineData(60.0, 20)]
    public void ACapThatDividesTheRefreshRateIsPassedToDxmt(double refreshRate, int cap)
    {
        var (config, problem) = Create(Settings() with { FrameRateCap = cap }, "en-US", refreshRate);

        Assert.Null(problem);
        Assert.Contains(
            new KeyValuePair<string, string>("DXMT_CONFIG", $"d3d11.preferredMaxFrameRate={cap}"), config!.Environment);
        Assert.Equal(cap, config.Graphics.FrameRateCap);
    }

    // A cap that does not divide the rate would make the frames uneven; one that cannot be checked
    // is left out too, and the game then runs uncapped.
    [Theory]
    [InlineData(120.0, 50)]
    [InlineData(120.0, 7)]
    [InlineData(60.0, 45)]
    [InlineData(60.0, 120)]
    [InlineData(0.0, 60)]
    [InlineData(-60.0, 30)]
    [InlineData(double.NaN, 60)]
    [InlineData(double.PositiveInfinity, 60)]
    public void ACapThatDoesNotDivideTheRefreshRateIsLeftOut(double refreshRate, int cap)
    {
        var (config, problem) = Create(Settings() with { FrameRateCap = cap }, "en-US", refreshRate);

        Assert.Null(problem);
        Assert.DoesNotContain(config!.Environment, pair => pair.Key == "DXMT_CONFIG");
        Assert.Null(config.Graphics.FrameRateCap);
    }

    [Fact]
    public void NoCapSetsNoDxmtConfiguration()
    {
        var (config, problem) = Create(Settings() with { FrameRateCap = null }, "en-US", refreshRate: 120);

        Assert.Null(problem);
        Assert.DoesNotContain(config!.Environment, pair => pair.Key == "DXMT_CONFIG");
        Assert.Null(config.Graphics.FrameRateCap);
    }

    // The allow list of an entry's environment holds no DXMT_CONFIG, so settings that hold one did not
    // come from a reader of this build. DXMT reads the variable as entries apart by semicolons and keeps
    // the last entry of a name, so the cap goes after what is there and wins over an entry of its name.
    [Theory]
    [InlineData("d3d11.preferredMaxFrameRate=60", "d3d11.preferredMaxFrameRate=60;d3d11.preferredMaxFrameRate=40")]
    [InlineData("other.option=1", "other.option=1;d3d11.preferredMaxFrameRate=40")]
    [InlineData("other.option=1;", "other.option=1;d3d11.preferredMaxFrameRate=40")]
    [InlineData("a=1; b=2 ;; ", "a=1; b=2;d3d11.preferredMaxFrameRate=40")]
    [InlineData("", "d3d11.preferredMaxFrameRate=40")]
    [InlineData(" ; ", "d3d11.preferredMaxFrameRate=40")]
    public void TheCapIsAddedToADxmtConfigurationThatTheSettingsAlreadyHold(string held, string expected)
    {
        var settings = Settings() with
        {
            Environment = new Dictionary<string, string> { ["DXMT_CONFIG"] = held },
            FrameRateCap = 40,
        };

        var (config, problem) = Create(settings, "en-US", refreshRate: 120);

        Assert.Null(problem);
        var variable = Assert.Single(config!.Environment, pair => pair.Key == "DXMT_CONFIG");
        Assert.Equal(expected, variable.Value);
        Assert.Equal(40, config.Graphics.FrameRateCap);
    }

    // A cap that is left out, or that the entry does not have, changes nothing in what the settings hold.
    [Theory]
    [InlineData(null, 120.0)]
    [InlineData(50, 120.0)]
    [InlineData(30, 0.0)]
    public void ADxmtConfigurationOfTheSettingsStaysAsItIsWhenNoCapIsPassed(int? cap, double refreshRate)
    {
        var settings = Settings() with
        {
            Environment = new Dictionary<string, string> { ["DXMT_CONFIG"] = "other.option=1;" },
            FrameRateCap = cap,
        };

        var (config, problem) = Create(settings, "en-US", refreshRate);

        Assert.Null(problem);
        Assert.Contains(new KeyValuePair<string, string>("DXMT_CONFIG", "other.option=1;"), config!.Environment);
        Assert.Null(config.Graphics.FrameRateCap);
    }

    // S8.4.1: MetalFX upscales to the screen's own pixels, whatever the render scale is, and its option
    // stands beside the cap's.
    [Theory]
    [InlineData(0.75)]
    [InlineData(1.0)]
    public void MetalFxUpscalesToTheScreensPixels(double scale)
    {
        var settings = Settings() with { RenderScale = scale, MetalFx = MetalFxMode.Spatial };

        var (config, _) = Create(settings, "en-US", refreshRate: 120, new ScreenPixels(2622, 1206));

        Assert.Equal(scale, config!.Graphics.RenderScale);
        Assert.Equal(MetalFxMode.Spatial, config.Graphics.MetalFx);
        Assert.Contains(new KeyValuePair<string, string>("DXMT_METALFX_SPATIAL_SWAPCHAIN", "1"), config.Environment);
        Assert.Contains(
            new KeyValuePair<string, string>(
                "DXMT_CONFIG", "d3d11.preferredMaxFrameRate=60;d3d11.metalSpatialUpscaleSize=2622x1206"),
            config.Environment);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2622, 0)]
    [InlineData(-1, 1206)]
    [InlineData(16385, 1206)]
    public void MetalFxIsLeftOutWhenTheScreensSizeIsNotKnown(int width, int height)
    {
        var settings = Settings() with { MetalFx = MetalFxMode.Spatial, FrameRateCap = null };

        var (config, problem) = Create(settings, "en-US", refreshRate: 120, new ScreenPixels(width, height));

        Assert.Null(problem);
        Assert.Equal(MetalFxMode.Off, config!.Graphics.MetalFx);
        Assert.DoesNotContain(config.Environment, pair => pair.Key.StartsWith("DXMT_", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutMetalFxDxmtIsNotToldTheScreensSize()
    {
        var (config, _) = Create(
            Settings() with { FrameRateCap = null }, "en-US", refreshRate: 120, new ScreenPixels(2622, 1206));

        Assert.DoesNotContain(config!.Environment, pair => pair.Key.StartsWith("DXMT_", StringComparison.Ordinal));
    }

    // The host rounds the monitor's size the same way (display.c), so that at full scale the two are equal.
    [Theory]
    [InlineData(874, 402, 3, 2622, 1206)]
    [InlineData(100.5, 100.4, 1, 101, 100)]
    [InlineData(0.1, 402, 3, 0, 0)]
    [InlineData(double.NaN, 402, 3, 0, 0)]
    [InlineData(20000, 402, 1, 0, 0)]
    public void TheScreensPixelsAreItsPointsTimesItsScale(double width, double height, double scale, int across, int down) =>
        Assert.Equal(new ScreenPixels(across, down), ScreenPixels.Of(width, height, scale));

    // The host takes a scale from 0.5 to 8 (display.c), and the picture is the screen's pixels times
    // the render scale.
    [Theory]
    [InlineData(3.0, 1.0, 3.0)]
    [InlineData(3.0, 0.5, 1.5)]
    [InlineData(2.0, 0.75, 1.5)]
    [InlineData(2.0, 0.1, 0.5)]
    [InlineData(1.0, 0.25, 0.5)]
    [InlineData(10.0, 1.0, 8.0)]
    public void TheHostScaleIsTheScreensScaleTimesTheRenderScaleWithinTheHostsLimits(
        double screenScale, double renderScale, double expected) =>
        Assert.Equal(expected, new GameGraphics(renderScale, MetalFxMode.Off, null).HostScale(screenScale));

    [Theory]
    [InlineData(120.0, 60, true)]
    [InlineData(120.0, 1, true)]
    [InlineData(119.6, 60, true)]
    [InlineData(120.0, 0, false)]
    [InlineData(120.0, -60, false)]
    [InlineData(120.0, 121, false)]
    [InlineData(0.0, 1, false)]
    [InlineData(double.NaN, 1, false)]
    public void ACapDividesARefreshRateOnlyWhenTheRateIsAWholeMultiple(double refreshRate, int cap, bool divides) =>
        Assert.Equal(divides, GameGraphics.CapDivides(cap, refreshRate));

    // A screen that cannot be asked, as when the game view is in no window, gives 0, and that is not a rate.
    [Theory]
    [InlineData(120.0, true)]
    [InlineData(60.0, true)]
    [InlineData(1.0, true)]
    [InlineData(0.5, false)]
    [InlineData(0.0, false)]
    [InlineData(-60.0, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void ARefreshRateIsKnownOnlyWhenItIsAtLeastOneHertz(double refreshRate, bool known) =>
        Assert.Equal(known, GameGraphics.RateIsKnown(refreshRate));

    private static (GameSessionConfig? Config, string? Problem) Create(
        EffectiveTitleSettings settings, string locale, double refreshRate = 0, ScreenPixels pixels = default) =>
        GameSessionConfig.Create(settings, "/library/local-orchard", locale, "/caches", refreshRate, pixels);

    private static EffectiveTitleSettings Settings() => CompatPrecedence.Merge(s_id, null, new TitleEntry
    {
        Id = new TitleEntryId { Slug = "orchard", ExeSha256 = [new string('a', 64)] },
        Executable = new ExecutableSpec { Path = "bin/game.exe", Arguments = ["--fullscreen", "two words"] },
        Architecture = TitleArchitecture.X64,
        JitPoolMiB = 640,
        MemoryEstimateMiB = 900,
        Graphics = new GraphicsSettings { FrameRateCap = 60 },
    });
}
