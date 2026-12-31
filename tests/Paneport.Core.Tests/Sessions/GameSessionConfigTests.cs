// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Library;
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

    // C-0008 section 2, helperPolicy: the host compares the programs below the folder that the process sees as D:.
    [Fact]
    public void TheProgramsOfTheHelperPolicyStartFromTheProgramFoldersDrive()
    {
        var config = Create(
            Settings() with { BlockedExecutables = ["tools/Reporter.exe"], HelperExecutables = ["Updater.exe"] }, "en-US").Config!;

        Assert.Equal(["tools/Reporter.exe"], config.BlockedExecutables);
        Assert.Equal(["Updater.exe"], config.HelperExecutables);
        Assert.Equal(@"D:\", config.InstallFolder);
        Assert.Equal(ProgramRole.Title, config.Role);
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

    // Where a program starts (steam-classification.md section 10). None, and its own folder, are the
    // default, which the configuration writes as null and for which no file is looked at.
    [Theory]
    [InlineData("bin/game.exe", null)]
    [InlineData("bin/game.exe", "bin")]
    [InlineData("bin/game.exe", "bin/")]
    [InlineData("game.exe", null)]
    [InlineData("game.exe", ".")]
    [InlineData("game.exe", "")]
    [InlineData("game.exe", "./")]
    public void AProgramStartsInItsOwnFolder(string program, string? workingDirectory)
    {
        var (config, problem) = Create(StartingIn(program, workingDirectory), "en-US");

        Assert.Null(problem);
        Assert.Null(config!.WorkingFolder);
    }

    // The install folder holds bin/, bin/sub/ and data/en/, and a file.
    [Theory]
    [InlineData("bin/game.exe", ".", ".")]
    [InlineData("bin/game.exe", "", ".")]
    [InlineData("bin/game.exe", "./", ".")]
    [InlineData("bin/game.exe", "data", "data")]
    [InlineData("bin/game.exe", "data/en/", "data/en")]
    [InlineData("bin/game.exe", "bin/sub", "bin/sub")]
    [InlineData("game.exe", "bin", "bin")]
    [InlineData("bin/game.exe", "other", null)]
    [InlineData("bin/game.exe", "data/fr", null)]
    [InlineData("bin/game.exe", "file", null)]
    [InlineData("bin/game.exe", "file/data", null)]
    [InlineData("bin/game.exe", "..", null)]
    [InlineData("bin/game.exe", "../data", null)]
    [InlineData("bin/game.exe", "bin/../data", null)]
    [InlineData("bin/game.exe", "bin/.", null)]
    [InlineData("bin/game.exe", "data//en", null)]
    [InlineData("bin/game.exe", "/", null)]
    [InlineData("bin/game.exe", "/data", null)]
    [InlineData("bin/game.exe", "C:", null)]
    [InlineData("bin/game.exe", "data\\en", null)]
    public void AProgramStartsInAFolderOfItsTitleOnly(string program, string workingDirectory, string? expected)
    {
        var folder = Directory.CreateTempSubdirectory("paneport-tests-");
        try
        {
            folder.CreateSubdirectory("bin/sub");
            folder.CreateSubdirectory("data/en");
            File.WriteAllText(Path.Combine(folder.FullName, "file"), string.Empty);

            var (config, problem) = Create(StartingIn(program, workingDirectory), "en-US", installFolder: folder.FullName);

            Assert.Equal(expected, config?.WorkingFolder);
            Assert.Equal(expected is null, config is null);
            Assert.Equal(expected is null, problem is not null);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void AFolderBehindALinkIsRefused()
    {
        var folder = Directory.CreateTempSubdirectory("paneport-tests-");
        var link = Path.Combine(folder.FullName, "link");
        try
        {
            folder.CreateSubdirectory("data/en");
            ImportWorkspace.LinkFolder(link, Path.Combine(folder.FullName, "data"));

            foreach (var workingDirectory in new[] { "link", "link/en" })
            {
                var (config, problem) = Create(
                    StartingIn("bin/game.exe", workingDirectory), "en-US", installFolder: folder.FullName);

                Assert.Null(config);
                Assert.NotNull(problem);
            }
        }
        finally
        {
            // Windows does not delete a junction with the folder that holds it.
            Directory.Delete(link);
            folder.Delete(recursive: true);
        }
    }

    // Windows holds 260 UTF-16 units for a current folder, with the drive and the end.
    [Fact]
    public void AFolderThatWindowsCannotHoldIsRefused()
    {
        var folder = Directory.CreateTempSubdirectory("paneport-tests-");
        try
        {
            var longest = string.Join('/', new string('a', 85), new string('b', 85), new string('c', 83));
            folder.CreateSubdirectory(longest);
            folder.CreateSubdirectory(longest + "c");

            var (config, _) = Create(StartingIn("bin/game.exe", longest), "en-US", installFolder: folder.FullName);
            var (tooLong, problem) = Create(StartingIn("bin/game.exe", longest + "c"), "en-US", installFolder: folder.FullName);

            Assert.Equal(255, longest.Length);
            Assert.Equal(longest, config!.WorkingFolder);
            Assert.Null(tooLong);
            Assert.NotNull(problem);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static EffectiveTitleSettings StartingIn(string program, string? workingDirectory) =>
        Settings() with { Executable = new ExecutableSpec { Path = program, WorkingDirectory = workingDirectory } };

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

    // "No limit" over a reviewed limit is stored as the screen's refresh rate, and it is no limit: the
    // heat caps apply to such a session.
    [Theory]
    [InlineData(120.0, 120)]
    [InlineData(60.0, 60)]
    [InlineData(60.0, 120)]
    [InlineData(119.88, 120)]
    public void ACapAtTheRefreshRateOrAboveIsNoLimit(double refreshRate, int cap)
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

    // S8.4.7: a picture of another shape is what MetalFX upscales to, whatever the render scale is, and
    // the session carries the shape.
    [Theory]
    [InlineData(AspectRatio.Screen, 1.0, "2622x1206")]
    [InlineData(AspectRatio.Ratio16x9, 1.0, "2144x1206")]
    [InlineData(AspectRatio.Ratio16x9, 0.5, "2144x1206")]
    [InlineData(AspectRatio.Ratio4x3, 0.75, "1608x1206")]
    public void MetalFxUpscalesToThePicturesPixels(AspectRatio shape, double scale, string target)
    {
        var settings = Settings() with
        {
            AspectRatio = shape,
            RenderScale = scale,
            MetalFx = MetalFxMode.Spatial,
            FrameRateCap = null,
        };

        var (config, _) = Create(settings, "en-US", refreshRate: 120, new ScreenPixels(2622, 1206));

        Assert.Equal((shape, scale), (config!.Graphics.AspectRatio, config.Graphics.RenderScale));
        Assert.Contains(
            new KeyValuePair<string, string>("DXMT_CONFIG", "d3d11.metalSpatialUpscaleSize=" + target), config.Environment);
    }

    // S8.5.10: a smaller picture is 16:9 where the title would take the shape of the screen, and MetalFX
    // upscales to it in place of the whole screen.
    [Theory]
    [InlineData(AspectRatio.Screen, 80, AspectRatio.Ratio16x9, "1390x782")]
    [InlineData(AspectRatio.Screen, 100, AspectRatio.Ratio16x9, "1736x976")]
    [InlineData(AspectRatio.Screen, 120, AspectRatio.Ratio16x9, "2084x1172")]
    [InlineData(AspectRatio.Ratio4x3, 100, AspectRatio.Ratio4x3, "1302x976")]
    public void ASmallerPictureSetsTheShapeAndWhatMetalFxUpscalesTo(
        AspectRatio shape, int size, AspectRatio started, string target)
    {
        var settings = Settings() with { AspectRatio = shape, MetalFx = MetalFxMode.Spatial };
        var pixels = new ScreenPixels(2622, 1206);
        var (config, _) = Create(settings, "en-US", refreshRate: 120, pixels);

        var smaller = config!.WithPicture(new PresetPicture { IsBesideControls = true, Size = size }, pixels);

        Assert.Equal((started, shape), (smaller.Graphics.AspectRatio, smaller.Graphics.TitleShape));
        Assert.Equal(
            new KeyValuePair<string, string>(
                "DXMT_CONFIG", "d3d11.preferredMaxFrameRate=60;d3d11.metalSpatialUpscaleSize=" + target),
            Assert.Single(smaller.Environment, pair => pair.Key == "DXMT_CONFIG"));
        Assert.Equal(config.Environment.Select(pair => pair.Key), smaller.Environment.Select(pair => pair.Key));
    }

    // S8.5.26: a frame can have a shape of its own, which goes before the title's. The monitor of a small picture is
    // larger than the picture, and so is what MetalFX upscales to.
    [Theory]
    [InlineData(PictureShape.OfTheTitle, 81, "1302x976", "4:3")]
    [InlineData(PictureShape.Square, 80, "964x964", "1:1")]
    [InlineData(PictureShape.Square, 30, "724x724", "1:1")]
    [InlineData(PictureShape.Screen, 100, "2622x1206", "screen")]
    [InlineData(PictureShape.ScreenTurned, 100, "554x1206", "screenTurned")]
    public void AFrameGivesTheMonitorItsShape(PictureShape shape, int size, string target, string name)
    {
        var settings = Settings() with { AspectRatio = AspectRatio.Ratio4x3, MetalFx = MetalFxMode.Spatial };
        var pixels = new ScreenPixels(2622, 1206);
        var (config, _) = Create(settings, "en-US", refreshRate: 120, pixels);

        var framed = config!.WithPicture(
            new PresetPicture { IsBesideControls = true, Frame = new(shape, size, 0, 0) }, pixels);

        Assert.Equal(AspectRatio.Ratio4x3, framed.Graphics.AspectRatio);
        Assert.Equal(name, framed.Graphics.NameOfTheShape);
        Assert.EndsWith(
            ";d3d11.metalSpatialUpscaleSize=" + target,
            Assert.Single(framed.Environment, pair => pair.Key == "DXMT_CONFIG").Value,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutMetalFxASmallerPictureChangesTheShapeAloneAndAFullOneNothing()
    {
        var pixels = new ScreenPixels(2622, 1206);
        var (config, _) = Create(Settings(), "en-US", refreshRate: 120, pixels);

        var smaller = config!.WithPicture(new PresetPicture { IsBesideControls = true }, pixels);

        Assert.Equal(AspectRatio.Ratio16x9, smaller.Graphics.AspectRatio);
        Assert.Same(config.Environment, smaller.Environment);
        Assert.Same(config, config.WithPicture(new PresetPicture { Size = 80 }, pixels));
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
        EffectiveTitleSettings settings,
        string locale,
        double refreshRate = 0,
        ScreenPixels pixels = default,
        string installFolder = "/library/local-orchard") =>
        GameSessionConfig.Create(settings, installFolder, locale, "/caches", refreshRate, pixels);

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
