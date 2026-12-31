// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Files;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Jit;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Compat;
using Paneport.Core.Tests.Launch;
using Paneport.Core.Tests.Library;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.4 and the order of S6.5.6's quit: the launch flow against a fake host and session, over a
// real importer and compatibility database in a temporary container.
public sealed class GameSessionControllerTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();
    private readonly FakeRuntimeHost _host = new() { JitStatus = new JitStatus { State = JitState.Ready } };
    private readonly FakeGameSession _session = new();
    private readonly FakePrefixInstaller _prefixes = new();
    private readonly FakeSettingsStore _settings = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly FakeSteamLaunchSource _steam = new();
    private readonly FakeValveClientCacheCleaner _valveCache = new();
    private readonly TemporaryFolder _steamFolder = new();
    private readonly GameSessionController _controller;
    private readonly JitFlow _jit;

    public GameSessionControllerTests()
    {
        _jit = new JitFlow(
            _host, new FakeUrlOpener(), VerifiedIosBuilds.Empty, "test.paneport", 1, TimeProvider.System, _workspace.Log);
        _controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            _jit,
            _prefixes,
            _session,
            _session,
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log,
            _steam,
            _valveCache,
            ownPresets: _workspace.Presets);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _workspace.Dispose();
        _steamFolder.Dispose();
    }

    [Fact]
    public async Task AStartedSessionIsRecordedAsAPlayOfItsTitle()
    {
        var id = await PlayableAsync();
        using var store = new FileLastUsedStore("synthetic", new FakeFileSystem(), new FakeTimeProvider(), new RecordingLog());
        _ = new LastUsedRecorder(store, controller: _controller);

        await _controller.LaunchAsync(id, Token);

        Assert.NotNull(store.Snapshot[id].Played);
    }

    [Fact]
    public async Task APlayableTitleRunsThroughToTheEndOfItsSession()
    {
        var id = await PlayableAsync();
        var finished = 0;
        _controller.Finished += (_, _) => finished++;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        Assert.Equal(["shared"], _prefixes.Installed);
        Assert.Equal(_workspace.Importer.InstallFolderOf(id), _session.Config!.ProgramFolder);
        Assert.Equal("game.exe", _session.Config.Program);
        Assert.True(_controller.SessionUsed);
        Assert.False(_controller.CanLaunch);

        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended with exit code 3.", _controller.Message);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal(1, finished);

        // No game starts in this run any more.
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(5, _session.Calls.Count);
    }

    // The game screen takes the touch mouse when it shows, after the Windows files are ready, so the record takes
    // the one of that time too.
    [Fact]
    public async Task ATouchMouseChangedDuringThePreparationIsTheOneOfTheSession()
    {
        var id = await PlayableAsync();
        _prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = _controller.LaunchAsync(id, Token);
        for (var tries = 0; _controller.Phase != GameLaunchPhase.Preparing; tries++)
        {
            Assert.True(tries < 1000, "The launch never prepared the prefix.");
            await Task.Delay(10, Token);
        }

        _workspace.UserDefaults.Saved = new() { ControlPresets = new() { Gamepad = new() { TouchMouse = true } } };
        _prefixes.Gate.SetResult();
        await launch;

        Assert.Equal(MouseMovement.Direct, _session.Config!.TouchMouse.Movement);
        Assert.Null(_session.Config.ScanCost);
        Assert.Null(_session.Config.LastDownload);
    }

    [Theory]
    [InlineData(null, null, "en_US.UTF-8")]
    [InlineData("ja-JP", null, "ja_JP.UTF-8")]
    [InlineData("ja-JP", "de-DE", "de_DE.UTF-8")]
    public async Task TheSessionTakesTheLanguageOfTheEffectiveSettings(string? all, string? title, string expected)
    {
        var id = await PlayableAsync();
        _workspace.UserDefaults.Saved = new() { Play = new() { Locale = all } };
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Play = new() { Locale = title } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Contains(new("LANG", expected), _session.Config!.Environment);
    }

    // S8.6.7: a title for which no language is chosen runs in the phone's, one of its own and one from Steam.
    // An English that the player named is a choice like any other.
    [Theory]
    [InlineData(false, null, "zh_CN.UTF-8")]
    [InlineData(true, null, "zh_CN.UTF-8")]
    [InlineData(false, "en-US", "en_US.UTF-8")]
    public async Task ATitleForWhichNoLanguageIsChosenRunsInThePhones(bool steam, string? chosen, string expected)
    {
        var id = steam ? TestEntries.SteamId : await PlayableAsync();
        if (steam)
        {
            _steam.Preparation = new SteamLaunchPreparation(
                new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), SteamTitle(), SteamInstallOf());
        }

        _workspace.UserDefaults.Saved = new() { Play = new() { Locale = chosen } };
        var controller = new GameSessionController(
            _workspace.CompatOnPhone("zh-Hans-AU"),
            _workspace.Importer,
            _host,
            _jit,
            _prefixes,
            _session,
            _session,
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log,
            _steam);

        await controller.LaunchAsync(id, Token);

        Assert.Contains(new("LANG", expected), _session.Config!.Environment);
    }

    [Fact]
    public async Task TheGameScreenGetsTheTitlesControlPresetsAndWhatThePlayerWasTold()
    {
        var id = await PlayableAsync();
        var preset = new OwnPreset(
            ControlPresetNames.NewOwn(), id, TitleControlPresets.Default.Gamepad.Preset with { Size = 80 });
        await _workspace.Presets.SaveAsync(preset, Token);
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with { ControlPresets = new() { Gamepad = new() { Preset = preset.Id, TouchMouse = true } } },
            Token);
        _settings.Saved = AppSettings.Default with { TouchMouseExplained = true };

        await _controller.LaunchAsync(id, Token);

        var used = _session.Config!.Presets.Gamepad;
        Assert.Equal((preset.Id, 80, true), (used.Name, used.Preset.Size, used.TouchMouse));
        Assert.True(_session.Config.IsTouchMouseExplained);
    }

    // S8.5.10: the game's monitor is made for the picture of the preset that the title uses, unless its controls are
    // turned off.
    [Theory]
    [InlineData(null, true)]
    [InlineData(ControlsMode.TouchOnly, false)]
    public async Task APresetBesideThePictureMakesTheSessionsPictureSmaller(ControlsMode? controls, bool isSmaller)
    {
        var id = await PlayableAsync();
        _session.Pixels = new ScreenPixels(2622, 1206);
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                Graphics = new GraphicsSettings { MetalFx = MetalFxMode.Spatial },
                Play = new() { Controls = controls },
                ControlPresets = new() { Gamepad = new() { Preset = ShippedPresets.BesidePicture } },
            },
            Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(isSmaller, _session.ShownWith!.Picture.IsBesideControls);
        Assert.Equal(isSmaller ? AspectRatio.Ratio16x9 : AspectRatio.Screen, _session.ShownWith.AspectRatio);
        Assert.Contains(
            new KeyValuePair<string, string>(
                "DXMT_CONFIG", "d3d11.metalSpatialUpscaleSize=" + (isSmaller ? "1736x976" : "2622x1206")),
            _session.Config!.Environment);
    }

    // The first touch of a game is right: the preset's mouse, which is off where the switch counts and is on.
    [Theory]
    [InlineData(ControlPresetKind.Gamepad, false, null, MouseMovement.Off)]
    [InlineData(ControlPresetKind.Gamepad, true, null, MouseMovement.Direct)]
    [InlineData(ControlPresetKind.Gamepad, false, ControlsMode.TouchOnly, MouseMovement.Direct)]
    [InlineData(ControlPresetKind.KeyboardMouse, false, null, MouseMovement.Trackpad)]
    public async Task TheGameScreenAndTheSessionGetTheTouchMouseOfThePresetAndTheTitlesHeatPreset(
        ControlPresetKind kind, bool touchMouse, ControlsMode? controls, MouseMovement movement)
    {
        var id = await PlayableAsync();
        _workspace.UserDefaults.Saved = new() { Graphics = new() { HeatPreset = HeatPreset.Saving } };
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                Play = new() { Controls = controls },
                ControlPresets = new()
                {
                    Kind = kind,
                    Gamepad = new() { TouchMouse = touchMouse },
                    KeyboardMouse = new() { Preset = ShippedPresets.Trackpad },
                },
                Graphics = new() { HeatPreset = HeatPreset.Performance },
            },
            Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(movement, _session.ShownTouch?.Movement);
        Assert.Same(_session.ShownTouch, _session.Config!.TouchMouse);
        Assert.Equal(HeatPreset.Performance, _session.Config.HeatPreset);
    }

    // C-0008 section 7: with the controls turned off a touch is the mouse from the first one on, also where the
    // preset's own mouse is off.
    [Theory]
    [InlineData(null, MouseMovement.Off)]
    [InlineData(ControlsMode.TouchOnly, MouseMovement.Direct)]
    public async Task AMouseThatThePresetHasOffIsTheMouseWithoutTheControls(
        ControlsMode? controls, MouseMovement movement)
    {
        var id = await PlayableAsync();
        var preset = new OwnPreset(
            ControlPresetNames.NewOwn(),
            id,
            ShippedPresets.Find(ShippedPresets.Direct)! with
            {
                Mouse = new() { Movement = MouseMovement.Off, Clicks = MouseClicks.ControlsOnly },
            });
        await _workspace.Presets.SaveAsync(preset, Token);
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                Play = new() { Controls = controls },
                ControlPresets = new()
                {
                    Kind = ControlPresetKind.KeyboardMouse,
                    KeyboardMouse = new() { Preset = preset.Id },
                },
            },
            Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(movement, _session.ShownTouch?.Movement);
    }

    [Theory]
    [InlineData(null, null, false, ControlsMode.Auto)]
    [InlineData(ControlsMode.TouchOnly, null, true, ControlsMode.TouchOnly)]
    [InlineData(ControlsMode.TouchOnly, ControlsMode.Controller, false, ControlsMode.Controller)]
    public async Task TheSessionTakesTheTitlesControlsAndTheDeveloperMode(
        ControlsMode? all, ControlsMode? title, bool developer, ControlsMode expected)
    {
        var id = await PlayableAsync();
        _workspace.UserDefaults.Saved = new() { Play = new() { Controls = all } };
        await _workspace.Device.UpdateAsync(id, entry => entry! with { Play = new() { Controls = title } }, Token);
        _settings.Saved = AppSettings.Default with { DeveloperMode = developer };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(expected, _session.Config!.Controls);
        Assert.Equal(developer, _session.Config.IsDeveloperModeOn);
    }

    // C-0007 section 3: Valve's cached login state in the session's prefix goes once the session has
    // stopped, never while it runs.
    [Fact]
    public async Task TheSessionsPrefixIsCleanedOnceAfterTheSessionStopped()
    {
        var id = await PlayableAsync();
        var stoppedWhenCleaned = false;
        _valveCache.OnCall = () => stoppedWhenCleaned = _session.Calls.Contains("Stop");

        await _controller.LaunchAsync(id, Token);
        Assert.Empty(_valveCache.Calls);
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        Assert.Empty(_valveCache.Calls);
        _dispatcher.RunPending();

        Assert.Equal(["prefix " + _session.PrefixFolder], _valveCache.Calls);
        Assert.Equal(Path.Combine("/prefixes", "shared"), _session.PrefixFolder);
        Assert.True(stoppedWhenCleaned);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    [Fact]
    public async Task ASessionThatCouldNotBeStoppedMayStillRunSoItsPrefixIsLeftToTheNextLaunch()
    {
        var id = await PlayableAsync();
        _session.StopFailure = "SystemFailure";

        await _controller.LaunchAsync(id, Token);
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Empty(_valveCache.Calls);
    }

    [Fact]
    public async Task ACleanupThatFailsDoesNotChangeHowTheSessionEnds()
    {
        var id = await PlayableAsync();
        _valveCache.Failure = new InvalidOperationException("C:/private/path");
        var finished = 0;
        _controller.Finished += (_, _) => finished++;

        await _controller.LaunchAsync(id, Token);
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 3, 7, 0));
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended with exit code 3.", _controller.Message);
        Assert.Equal(1, finished);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Single(_valveCache.Calls);
        var line = Assert.Single(_workspace.Log.Lines, line => line.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        Assert.DoesNotContain("private", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALaunchThatNeverStartedASessionCleansNothing()
    {
        _session.StartFailure = "InvalidArgument";
        var id = await PlayableAsync();

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Empty(_valveCache.Calls);
    }

    // S6.6.6: the on-screen layout that the entry names reaches the session's configuration.
    [Fact]
    public async Task ATitleThatNamesNoTouchLayoutGetsTheStandardOneWithoutAWarning()
    {
        var id = await PlayableAsync();

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(PadLayout.StandardName, _session.Config!.TouchLayout);
        Assert.Empty(LayoutWarnings());
    }

    [Fact]
    public async Task ATouchLayoutThatThisBuildShipsStartsWithoutAWarning()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { TouchLayout = PadLayout.StandardName }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(PadLayout.StandardName, _session.Config!.TouchLayout);
        Assert.Empty(LayoutWarnings());
    }

    [Fact]
    public async Task ATouchLayoutThatThisBuildDoesNotShipStillLaunchesAndIsLoggedWithoutItsName()
    {
        const string Name = "not-shipped-yet";
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { TouchLayout = Name }, Token);

        await _controller.LaunchAsync(id, Token);

        // The launch goes on, the overlay shows the standard layout, and the log says so once. The name
        // comes from a file, so the line does not hold it.
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(Name, _session.Config!.TouchLayout);
        Assert.Same(PadLayout.Standard, PadLayout.Find(_session.Config.TouchLayout));
        var warning = Assert.Single(LayoutWarnings());
        Assert.DoesNotContain(Name, warning.Message, StringComparison.Ordinal);
        Assert.Contains("standard layout", warning.Message, StringComparison.Ordinal);
    }

    // S6.6.2: a translator option of the entry is a variable of the session's environment.
    [Fact]
    public async Task ATranslatorOptionOfTheEntryReachesTheSessionsEnvironment()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with { Translator = new Dictionary<string, string> { ["TSOEnabled"] = "0" } },
            Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Contains(new KeyValuePair<string, string>("FEX_TSOENABLED", "0"), _session.Config!.Environment);
    }

    // S6.6.3: the frame rate cap reaches DXMT when it divides the screen's refresh rate, and the game
    // screen is shown with the same graphics settings that the configuration holds.
    [Fact]
    public async Task AFrameRateCapThatDividesTheRefreshRateReachesTheSessionAndTheScreen()
    {
        var id = await PlayableAsync();
        _session.RefreshRate = 120;
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { FrameRateCap = 40 } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Contains(
            new KeyValuePair<string, string>("DXMT_CONFIG", "d3d11.preferredMaxFrameRate=40"), _session.Config!.Environment);
        Assert.Equal(40, _session.Config.Graphics.FrameRateCap);
        Assert.Equal(_session.Config.Graphics, _session.ShownWith);
        Assert.Empty(CapWarnings());
    }

    [Fact]
    public async Task AFrameRateCapThatDoesNotDivideTheRefreshRateIsLeftOutWithOneWarning()
    {
        var id = await PlayableAsync();
        _session.RefreshRate = 120;
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { FrameRateCap = 50 } }, Token);

        await _controller.LaunchAsync(id, Token);

        // The launch goes on without the cap, and the log says so once.
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.DoesNotContain(_session.Config!.Environment, pair => pair.Key == "DXMT_CONFIG");
        Assert.Null(_session.Config.Graphics.FrameRateCap);
        Assert.Null(_session.ShownWith!.FrameRateCap);
        var warning = Assert.Single(CapWarnings());
        Assert.Contains("does not divide", warning.Message, StringComparison.Ordinal);
    }

    // The screen gives no rate when the game view is in no window (IGameScreen.RefreshRate), so the cap
    // cannot be checked and is left out. The line says that the rate was not known, and does not blame
    // the cap for a rate that nobody read.
    [Fact]
    public async Task AFrameRateCapIsLeftOutWithOneWarningWhenTheScreenHasNoRefreshRate()
    {
        var id = await PlayableAsync();
        _session.RefreshRate = 0;
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { FrameRateCap = 30 } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.DoesNotContain(_session.Config!.Environment, pair => pair.Key == "DXMT_CONFIG");
        Assert.Null(_session.Config.Graphics.FrameRateCap);
        Assert.Null(_session.ShownWith!.FrameRateCap);
        var warning = Assert.Single(CapWarnings());
        Assert.Contains("not known", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("does not divide", warning.Message, StringComparison.Ordinal);
    }

    // S8.4.1: MetalFX needs the screen's size, and the launch goes on without it and says so once.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MetalFxReachesTheSessionWhenTheScreensSizeIsKnown(bool known)
    {
        var id = await PlayableAsync();
        _session.Pixels = known ? new ScreenPixels(2622, 1206) : ScreenPixels.Unknown;
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { RenderScale = 0.5, MetalFx = MetalFxMode.Spatial } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(
            known ? ["DXMT_CONFIG", "DXMT_METALFX_SPATIAL_SWAPCHAIN"] : [],
            _session.Config!.Environment.Select(pair => pair.Key).Where(name => name.StartsWith("DXMT_", StringComparison.Ordinal)));
        Assert.Equal(known ? MetalFxMode.Spatial : MetalFxMode.Off, _session.ShownWith!.MetalFx);
        Assert.Equal(0.5, _session.ShownWith.RenderScale);
        Assert.Equal(known ? 0 : 1, _workspace.Log.Lines.Count(line =>
            line.Level == LogLevel.Warning && line.Message.Contains("MetalFX", StringComparison.Ordinal)));
    }

    // S8.4.7: the screen gets the shape with the other graphics settings. A phone that is still upright
    // counts as turned, so MetalFX's target is the picture of the landscape screen.
    [Theory]
    [InlineData(2622, 1206)]
    [InlineData(1206, 2622)]
    public async Task TheShapeOfThePictureReachesTheScreenAndMetalFx(int width, int height)
    {
        var id = await PlayableAsync();
        _session.Pixels = new ScreenPixels(width, height);
        await _workspace.Device.UpdateAsync(
            id,
            entry => entry! with
            {
                Graphics = new GraphicsSettings { AspectRatio = AspectRatio.Ratio16x9, MetalFx = MetalFxMode.Spatial },
            },
            Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(AspectRatio.Ratio16x9, _session.ShownWith!.AspectRatio);
        Assert.Contains(
            _session.Config!.Environment,
            pair => pair is { Key: "DXMT_CONFIG" } && pair.Value.Contains("metalSpatialUpscaleSize=2144x1206", StringComparison.Ordinal));
    }

    // A game is always landscape: a launch with the phone upright turns the screen first, so MetalFX and the
    // game's monitor get one size.
    [Fact]
    public async Task ALaunchWithThePhoneUprightGivesTheGameTheTurnedScreen()
    {
        var id = await PlayableAsync();
        _session.Pixels = new ScreenPixels(1206, 2622);
        _session.DuringHold = async cancellationToken =>
        {
            await Task.Delay(20, cancellationToken);
            _session.Pixels = new ScreenPixels(2622, 1206);
        };
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { MetalFx = MetalFxMode.Spatial } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Contains(
            new KeyValuePair<string, string>("DXMT_CONFIG", "d3d11.metalSpatialUpscaleSize=2622x1206"), _session.Config!.Environment);
        Assert.Equal(new ScreenPixels(2622, 1206), _session.ShownAt);
        Assert.True(_session.HoldsLandscape);

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.False(_session.HoldsLandscape);
    }

    // A return to the app during a long preparation can show the screen upright for a moment, and the size
    // of that moment must not become the game's monitor.
    [Fact]
    public async Task AScreenThatIsUprightAfterThePreparationIsTurnedBeforeTheGameShows()
    {
        var id = await PlayableAsync();
        _session.DuringHold = _ =>
        {
            _session.Pixels = new ScreenPixels(2622, 1206);
            return Task.CompletedTask;
        };
        _prefixes.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = _controller.LaunchAsync(id, Token);
        for (var tries = 0; _prefixes.Installed.Count == 0; tries++)
        {
            Assert.True(tries < 1000, "The launch never prepared the prefix.");
            await Task.Delay(10, Token);
        }

        _session.Pixels = new ScreenPixels(1206, 2622);
        _prefixes.Gate.SetResult();
        await launch;

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(new ScreenPixels(2622, 1206), _session.ShownAt);
        Assert.Equal(2, _session.LandscapeHolds);
    }

    // A launch that ends at a refusal or at the JIT setup leaves the page as the phone is held.
    [Fact]
    public async Task ALaunchThatIsNotReadyDoesNotTurnTheScreen()
    {
        var id = await PlayableAsync();
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);

        await _controller.LaunchAsync(await _workspace.ImportAsync("Marked", "steam-api-file"), Token);
        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);

        Assert.Equal(0, _session.LandscapeHolds);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task ALaunchThatWaitsForJitIsForgottenAndNothingElseIs()
    {
        var id = await PlayableAsync();
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        await _controller.LaunchAsync(id, Token);

        _controller.ForgetWaitingLaunch();

        Assert.Equal((GameLaunchPhase.Idle, string.Empty), (_controller.Phase, _controller.Message));

        await _controller.LaunchAsync(await _workspace.ImportAsync("Marked", "steam-api-file"), Token);
        var refused = _controller.Message;
        _controller.ForgetWaitingLaunch();
        Assert.Equal((GameLaunchPhase.Refused, refused), (_controller.Phase, _controller.Message));
    }

    [Fact]
    public async Task ALaunchCancelledWhileTheScreenTurnsGivesTheOrientationsBack()
    {
        var id = await PlayableAsync();
        using var cancellation = new CancellationTokenSource();
        _session.DuringHold = async cancellationToken =>
        {
            await cancellation.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _controller.LaunchAsync(id, cancellation.Token));

        Assert.Equal(GameLaunchPhase.Idle, _controller.Phase);
        Assert.Equal(1, _session.LandscapeHolds);
        Assert.False(_session.HoldsLandscape);
        Assert.Equal(["Hide"], _session.Calls);
        Assert.True(_controller.CanLaunch);
    }

    // The host refuses the start, or the screen cannot be shown: no session ran, and the page is back.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALaunchThatFailsAfterTheTurnGivesTheOrientationsBack(bool hostRefuses)
    {
        var id = await PlayableAsync();
        _session.StartFailure = hostRefuses ? "InvalidArgument" : null;
        _session.ShowFailure = hostRefuses ? null : new InvalidOperationException("planted");

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(2, _session.LandscapeHolds);
        Assert.False(_session.HoldsLandscape);
        Assert.Single(_session.Calls, "Hide");
    }

    [Fact]
    public async Task ATitleWithNoCapGetsNoCapWarning()
    {
        var id = await PlayableAsync();

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Empty(CapWarnings());
        Assert.NotNull(_session.ShownWith);
    }

    [Fact]
    public async Task TheRenderScaleOfTheEntryReachesTheGameScreen()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { RenderScale = 0.5 } }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(0.5, _session.ShownWith!.RenderScale);
        Assert.Equal(1.5, _session.ShownWith.HostScale(3));
    }

    [Fact]
    public async Task QuitTerminatesTheProcessBeforeItStopsTheSession()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Terminate(7)", "Stop", "Hide"], _session.Calls);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    [Fact]
    public async Task AnExitBeforeTheLaunchReturnsStillEndsTheSession()
    {
        var id = await PlayableAsync();
        _session.DuringLaunch = () => _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, -1073741819, 7, 0));

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game crashed (exit code 0xC0000005).", _controller.Message);
    }

    // C-0005 section 2: a launcher that starts the game and ends does not end the session. The game does.
    [Fact]
    public async Task AGameThatItsLauncherStartedRunsOnUntilTheSessionHasEnded()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);

        Start(8, parent: 7);
        Exit(7, 0);
        Start(9, parent: 8);
        Exit(9, 0, parent: 8);
        Exit(8, 3, parent: 7);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Empty(_controller.Message);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);

        EndSession();
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended with exit code 3.", _controller.Message);
        Assert.Equal(3, _controller.ExitCode);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
    }

    [Fact]
    public async Task ALauncherThatEndsBeforeItsLaunchReturnsLeavesItsGameRunning()
    {
        var id = await PlayableAsync();
        _session.DuringLaunch = () =>
        {
            Start(7);
            Start(8, parent: 7);
            Exit(7, 0);
        };

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
    }

    // A program that could not be created was asked for all the same, so the session decides here too.
    [Fact]
    public async Task AChildThatNeverRanLeavesTheEndToTheSession()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);

        Exit(8, 1, parent: 7);
        Exit(7, 0);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);

        EndSession();
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended.", _controller.Message);
    }

    [Fact]
    public async Task QuitAfterTheLauncherEndedStopsTheSessionAlone()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);
        Start(8, parent: 7);
        Exit(7, 0);

        _controller.Quit();
        _dispatcher.RunPending();

        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal("The game was quit.", _controller.Message);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
    }

    // The session ends by itself with its last program, and its event can come before the launch returns.
    [Theory]
    [InlineData(true, 5L, "The game ended with exit code 5.")]
    [InlineData(false, null, "The Windows session ended.")]
    public async Task ASessionThatEndsDuringTheLaunchTellsTheExitCodeOfAProgramThatRan(bool ran, long? exitCode, string message)
    {
        var id = await PlayableAsync();
        _session.DuringLaunch = () =>
        {
            if (ran)
            {
                Start(7);
            }

            Exit(7, 5);
            EndSession();
        };

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(message, _controller.Message);
        Assert.Equal(exitCode, _controller.ExitCode);
    }

    // C-0005 section 2, processes left behind. The app stops the session at the program's exit, so the host's
    // last event, which has the count, comes after the stop.
    [Theory]
    [InlineData(0u, null)]
    [InlineData(1u, nameof(GameSessionController.LeftBehindNotice))]
    [InlineData(3u, nameof(GameSessionController.LeftBehindNotice))]
    public async Task AProcessThatWasLeftBehindIsToldEvenAfterTheEnd(uint leftBehind, string? notice)
    {
        notice = notice is null ? null : EnglishTexts.Text(typeof(GameSessionController), notice);
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);
        Exit(7, 0);
        _dispatcher.RunPending();
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Null(_controller.Notice);

        EndSession(leftBehind);

        Assert.Equal(notice, _controller.Notice);
        Assert.Equal("The game ended.", _controller.Message);
        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(notice is null ? 0 : 1, _workspace.Log.Lines.Count(line => line.Message.Contains("left behind", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheNoticeIsThereWhenTheSessionsEndEndsTheGame()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);
        Start(8, parent: 7);
        Exit(7, 0);

        EndSession(leftBehind: 1);
        Assert.Equal(GameSessionController.LeftBehindNotice, _controller.Notice);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The game ended.", _controller.Message);
    }

    // The console's sessions end on the same host.
    [Fact]
    public void ASessionThatIsNoGamesLeavesNoNotice()
    {
        EndSession(leftBehind: 1);

        Assert.Null(_controller.Notice);
    }

    // A session that failed says so, whatever its programs ended with.
    [Fact]
    public async Task AFailedSessionWithSeveralProgramsNamesItsStatus()
    {
        var id = await PlayableAsync();
        await _controller.LaunchAsync(id, Token);
        Start(8, parent: 7);
        Exit(8, 1, parent: 7);
        Exit(7, 1);

        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, -9, 0, 0));
        _dispatcher.RunPending();

        Assert.Equal("The Windows session ended with status -9.", _controller.Message);
        Assert.Equal(1, _controller.ExitCode);
    }

    [Fact]
    public async Task ARefusedTitleStartsNothingAndNamesTheValue()
    {
        var id = await _workspace.ImportAsync("Marked", "steam-api-file");

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Contains("steamApi is true", _controller.Message, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
        Assert.True(_controller.CanLaunch);
    }

    [Theory]
    [InlineData(JitState.NotDebugged)]
    [InlineData(JitState.DebuggerAttached)]
    [InlineData(JitState.Failed)]
    public async Task AJitThatIsNotReadyLeadsToItsSetupWithTheDefaultPoolSize(JitState state)
    {
        var id = await PlayableAsync();
        _host.JitStatus = new JitStatus { State = state };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Equal(JitPool.DefaultMiB, _jit.PoolMiB);
        Assert.Empty(_session.Calls);
        Assert.Empty(_prefixes.Installed);
    }

    [Fact]
    public async Task TheTitlesJitPoolSizeIsAskedForBeforeJitIs()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { JitPoolMiB = 640 }, Token);
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Equal(640u, _jit.PoolMiB);
    }

    [Fact]
    public async Task ATitleThatNeedsALargerPoolThanTheMappedOneIsRefusedBeforeAnythingStarts()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { JitPoolMiB = 896 }, Token);

        // JIT was enabled at the default size, before this title was chosen.
        _host.JitStatus = new JitStatus { State = JitState.Ready, RequestedMiB = JitPool.DefaultMiB, PoolMiB = 512 };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Contains("less memory ready than this game needs", _controller.Message, StringComparison.Ordinal);
        Assert.Contains("then start this game first", _controller.Message, StringComparison.Ordinal);
        Assert.Empty(_prefixes.Installed);
        Assert.Empty(_session.Calls);
        Assert.False(_controller.SessionUsed);
    }

    [Fact]
    public async Task APoolAskedForAtTheTitlesSizeStartsEvenWhenTheHostGrantedLess()
    {
        var id = await PlayableAsync();
        await _workspace.Device.UpdateAsync(id, entry => entry! with { JitPoolMiB = 640 }, Token);

        // JIT was enabled from this game's page and the host granted less, by its limits at the
        // time: a restart would ask for the same size again, so a refusal could never be cleared.
        _host.JitStatus = new JitStatus { State = JitState.Ready, RequestedMiB = 640, PoolMiB = 576 };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
    }

    [Theory]
    [InlineData(512, 512)]
    [InlineData(300, 512)]
    [InlineData(null, 512)]
    [InlineData(null, 768)]

    // The limit allows 768 MiB, so the title's 896 is brought down to the pool that is mapped.
    [InlineData(896, 768)]
    public async Task ATitleThatTheMappedPoolServesStartsWithIt(int? jitOverride, int mapped)
    {
        var id = await PlayableAsync();
        if (jitOverride is { } size)
        {
            await _workspace.Device.UpdateAsync(id, entry => entry! with { JitPoolMiB = size }, Token);
        }

        _host.JitStatus = new JitStatus { State = JitState.Ready, PoolMiB = (uint)mapped };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
    }

    [Fact]
    public async Task ARefusalByTheMemoryCheckStopsTheLaunch()
    {
        var id = await PlayableAsync();
        _host.Budget = new MemoryBudget(
            limitBytes: 900 * FakeRuntimeHost.BytesPerMegabyte,
            availableBytes: 100 * FakeRuntimeHost.BytesPerMegabyte,
            footprintBytes: 800 * FakeRuntimeHost.BytesPerMegabyte,
            gameModeLevelReached: true);
        await _workspace.Device.UpdateAsync(id, entry => entry! with { MemoryEstimateMiB = 4000 }, Token);

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Contains("does not fit in memory", _controller.Message, StringComparison.Ordinal);
        Assert.Empty(_session.Calls);
    }

    [Theory]
    [InlineData("JitNotReady", GameLaunchPhase.NeedsJit, "Getting ready did not work", false)]
    [InlineData("SessionExists", GameLaunchPhase.Ended, "already run", true)]
    [InlineData("InvalidArgument", GameLaunchPhase.Failed, "InvalidArgument", false)]
    [InlineData("Unsupported", GameLaunchPhase.Failed, "Unsupported", false)]
    [InlineData("SystemFailure", GameLaunchPhase.Ended, "SystemFailure", true)]
    [InlineData("InputOutput", GameLaunchPhase.Ended, "InputOutput", true)]
    public async Task AFailedStartSaysWhatTheHostAnswered(
        string status, GameLaunchPhase phase, string text, bool used)
    {
        var id = await PlayableAsync();
        _session.StartFailure = status;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(phase, _controller.Phase);
        Assert.Contains(text, _controller.Message, StringComparison.Ordinal);
        Assert.Equal(used, _controller.SessionUsed);
        Assert.Equal(["Show", "Start", "Hide"], _session.Calls);
    }

    [Fact]
    public async Task AProgramThatCannotStartEndsItsSession()
    {
        var id = await PlayableAsync();
        _session.LaunchFailure = "SystemFailure";

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Contains("SystemFailure", _controller.Message, StringComparison.Ordinal);
    }

    // The session ends while the program starts, and then the launch call throws: one stop, with the
    // message of the first cause.
    [Fact]
    public async Task ASessionThatEndsDuringTheLaunchAndThenAFailedLaunchStopOnce()
    {
        var id = await PlayableAsync();
        var finished = 0;
        _controller.Finished += (_, _) => finished++;
        _session.DuringLaunch = () =>
        {
            _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0));
            throw new NativeHostException("SystemFailure", "The test fails the call.", null);
        };

        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.Stopping, _controller.Phase);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The Windows session ended.", _controller.Message);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal(1, finished);
        Assert.Equal(0, _dispatcher.Pending);
    }

    // The same, when the stop already ran before the launch call threw.
    [Fact]
    public async Task AFailedLaunchAfterTheStopHasRunDoesNotStopAgain()
    {
        var id = await PlayableAsync();
        var finished = 0;
        _controller.Finished += (_, _) => finished++;
        _session.DuringLaunch = () =>
        {
            _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 5, 0, 0));
            _dispatcher.RunPending();
            throw new InvalidOperationException("The test fails the call.");
        };

        await _controller.LaunchAsync(id, Token);
        _dispatcher.RunPending();

        Assert.Equal(GameLaunchPhase.Ended, _controller.Phase);
        Assert.Equal("The Windows session ended with status 5.", _controller.Message);
        Assert.Equal(["Show", "Start", "Launch", "Stop", "Hide"], _session.Calls);
        Assert.Equal(1, finished);
    }

    [Fact]
    public async Task ABuildWithoutAPrefixTemplateStartsNothing()
    {
        var id = await PlayableAsync();
        _prefixes.Outcome = Core.Prefixes.PrefixInstallOutcome.NoTemplate;

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.Failed, _controller.Phase);
        Assert.Equal(["Hide"], _session.Calls);
        Assert.False(_session.HoldsLandscape);
    }

    // C-0008 section 5: a title keeps the prefix in which it first ran, because its saves lie there.
    [Fact]
    public async Task AFirstStartNotesThePrefixInTheDeviceLayer()
    {
        var id = await PlayableAsync();
        _workspace.UserDefaults.Saved = new() { Prefix = PrefixMode.Isolated };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(PrefixMode.Isolated, (await _workspace.Device.LoadAsync(id, Token)).Entry!.Prefix);
    }

    [Theory]
    [InlineData(PrefixMode.Shared, PrefixMode.Isolated)]
    [InlineData(PrefixMode.Isolated, PrefixMode.Shared)]
    public async Task ADefaultChangedAfterAStartDoesNotMoveTheTitle(PrefixMode first, PrefixMode later)
    {
        var id = await PlayableAsync();
        _workspace.UserDefaults.Saved = new() { Prefix = first };
        await _controller.LaunchAsync(id, Token);

        _workspace.UserDefaults.Saved = new() { Prefix = later };

        Assert.Equal(first, (await _workspace.Compat.LoadAsync(id, Token)).Effective.Prefix);
    }

    [Fact]
    public async Task ALaunchThatIsRefusedNotesNoPrefix()
    {
        var id = await PlayableAsync();
        _host.JitStatus = new JitStatus { State = JitState.NotDebugged };

        await _controller.LaunchAsync(id, Token);

        Assert.Equal(GameLaunchPhase.NeedsJit, _controller.Phase);
        Assert.Null((await _workspace.Device.LoadAsync(id, Token)).Entry!.Prefix);
    }

    [Fact]
    public async Task ASteamTitleWithoutADeviceEntryGetsOneThatNotesItsPrefix()
    {
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), SteamTitle(), SteamInstallOf());

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(PrefixMode.Shared, (await _workspace.Device.LoadAsync(TestEntries.SteamId, Token)).Entry!.Prefix);
    }

    // Stage S8.6.4: the note of a first start keeps the player's choice to start without Steam.
    [Fact]
    public async Task TheNoteOfAFirstStartKeepsTheChoiceToStartWithoutSteam()
    {
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), SteamTitle(), SteamInstallOf());
        await _workspace.Compat.ChooseWithoutSteamAsync(TestEntries.SteamId, chosen: true, Token);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        var entry = (await _workspace.Device.LoadAsync(TestEntries.SteamId, Token)).Entry!;
        Assert.Equal((PrefixMode.Shared, true), (entry.Prefix, entry.WithoutSteam));
    }

    // S8.6.4: the start without Steam is for games from Steam alone. An added program with a Steam
    // file stays refused, also with the member written into its device entry by hand.
    [Fact]
    public async Task AnAddedProgramWithASteamFileIsRefusedWhateverItsDeviceEntrySays()
    {
        var id = await _workspace.ImportAsync("Orchard", "steam-api-file");
        await _controller.LaunchAsync(id, Token);
        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        var file = Assert.Single(Directory.EnumerateFiles(_workspace.Root, "local-*.json", SearchOption.AllDirectories));
        var entry = await File.ReadAllTextAsync(file, Token);
        await File.WriteAllTextAsync(file, "{\n  \"withoutSteam\": true," + entry[1..], Token);

        await _controller.LaunchAsync(id, Token);

        Assert.NotEqual(GameLaunchPhase.Running, _controller.Phase);
        Assert.False((await _workspace.Compat.LoadAsync(id, Token)).Effective.WithoutSteam);
        Assert.Empty(_session.Calls);
        Assert.Equal(0, _steam.Prepares);
    }

    // M7.2: the Steam branch of the launch flow.
    [Fact]
    public async Task ADockDecisionIsRefusedWithItsReasonsAndStartsNothing()
    {
        var reasons = new[] { SteamLaunchReason.SteamApiFound, SteamLaunchReason.CegUnknown, SteamLaunchReason.NeedsDockPath };
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Dock, reasons), SteamTitle(), SteamInstallOf());

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(
            string.Join(Environment.NewLine, reasons.Select(SteamLaunchDecision.TextOf)), _controller.Message);
        Assert.Equal(1, _steam.Prepares);
        Assert.Empty(_session.Calls);
        Assert.Empty(_prefixes.Installed);
        Assert.False(_controller.SessionUsed);
    }

    [Fact]
    public async Task ATitleThatIsNotInstalledIsRefused()
    {
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.NotInstalled, [SteamLaunchReason.NotInstalled]), SteamTitle(), null);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(SteamLaunchDecision.TextOf(SteamLaunchReason.NotInstalled), _controller.Message);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task ATitleWithAPendingUpdateIsRefused()
    {
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.UpdatePending, [SteamLaunchReason.UpdatePending]),
            SteamTitle(),
            SteamInstallOf());

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Refused, _controller.Phase);
        Assert.Equal(SteamLaunchDecision.TextOf(SteamLaunchReason.UpdatePending), _controller.Message);
        Assert.Empty(_session.Calls);
    }

    [Fact]
    public async Task ADirectDecisionStartsTheSessionWithTheEntrysProgramAndNoSteamVariable()
    {
        var install = SteamInstallOf() with { BuildId = 9876 };
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), SteamTitle(["--windowed", "-nosplash"]), install);

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(["Show", "Start", "Launch"], _session.Calls);
        var config = _session.Config!;
        Assert.Equal("bin/game.exe", config.Program);
        Assert.Equal(["--windowed", "-nosplash"], config.Arguments);
        Assert.Equal(install.InstallFolder, config.ProgramFolder);
        Assert.Equal("9876", config.GameBuild);
        Assert.All(config.Environment, pair => Assert.False(DirectLaunchRequest.IsSteamVariable(pair.Key)));
        Assert.True(_controller.SessionUsed);
    }

    // The Steam branch hands the screen's refresh rate to its configuration as well, so a cap of the
    // reviewed entry that divides it reaches DXMT there too.
    [Fact]
    public async Task ASteamTitleGetsTheFrameRateCapOfItsEntryWhenItDividesTheRefreshRate()
    {
        _session.RefreshRate = 120;
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []),
            SteamTitle(graphics: new GraphicsSettings { FrameRateCap = 60 }),
            SteamInstallOf());

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Contains(
            new KeyValuePair<string, string>("DXMT_CONFIG", "d3d11.preferredMaxFrameRate=60"), _session.Config!.Environment);
        Assert.Equal(60, _session.Config.Graphics.FrameRateCap);
        Assert.Empty(CapWarnings());
    }

    [Fact]
    public async Task ASteamTitleKeepsTheTouchLayoutOfItsEntryToo()
    {
        // The Steam branch builds its configuration through the same code, so the layout of the
        // reviewed entry reaches the session the same way.
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []),
            SteamTitle(touchLayout: PadLayout.StandardName),
            SteamInstallOf());

        await _controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Running, _controller.Phase);
        Assert.Equal(PadLayout.StandardName, _session.Config!.TouchLayout);
        Assert.Empty(LayoutWarnings());
    }

    // docs/design/file-manager.md section 3: the phase tells the file manager of the launch, which then waits
    // until nothing is being renamed.
    [Fact]
    public async Task ALaunchReadsNoFileBeforeTheFileManagerIsDoneWithItsRenames()
    {
        using var gate = new FileWorkGate();
        var controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            _jit,
            _prefixes,
            _session,
            _session,
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log,
            _steam,
            files: gate);
        _steam.Preparation = new SteamLaunchPreparation(
            new SteamLaunchDecision(SteamLaunchVerdict.Direct, []), SteamTitle(), SteamInstallOf());
        Task launch;
        using (await gate.EnterAsync(Token))
        {
            launch = controller.LaunchAsync(TestEntries.SteamId, Token);
            await Task.Delay(50, Token);

            Assert.Equal(GameLaunchPhase.Checking, controller.Phase);
            Assert.Equal(0, _steam.Prepares);
        }

        await launch;

        Assert.Equal(1, _steam.Prepares);
        Assert.Equal(GameLaunchPhase.Running, controller.Phase);
    }

    [Fact]
    public async Task ASteamTitleWithoutASourceIsRefusedAsBefore()
    {
        var controller = new GameSessionController(
            _workspace.Compat,
            _workspace.Importer,
            _host,
            _jit,
            _prefixes,
            _session,
            _session,
            _settings,
            Path.Combine(_workspace.Root, "shader-caches"),
            _dispatcher,
            TimeProvider.System,
            _workspace.Log);

        await controller.LaunchAsync(TestEntries.SteamId, Token);

        Assert.Equal(GameLaunchPhase.Refused, controller.Phase);
        Assert.NotEmpty(controller.Message);
        Assert.Empty(_session.Calls);
        Assert.Equal(0, _steam.Prepares);
    }

    // The warnings that the launch flow wrote about the on-screen layout.
    private IReadOnlyList<LogLine> LayoutWarnings() => [.. _workspace.Log.Lines.Where(line =>
        line.Level == LogLevel.Warning
        && line.Source == nameof(GameSessionController)
        && line.Message.Contains("layout", StringComparison.OrdinalIgnoreCase))];

    // The warnings that the launch flow wrote about the frame rate cap.
    private IReadOnlyList<LogLine> CapWarnings() => [.. _workspace.Log.Lines.Where(line =>
        line.Level == LogLevel.Warning
        && line.Source == nameof(GameSessionController)
        && line.Message.Contains("frame rate cap", StringComparison.OrdinalIgnoreCase))];

    // An install folder with the program in it, below the test's temporary folder.
    private SteamInstall SteamInstallOf()
    {
        var folder = Path.Combine(_steamFolder.Path, "common", "Orchard");
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllBytes(Path.Combine(folder, "bin", "game.exe"), [0x4D, 0x5A]);
        return new SteamInstall(TestEntries.SteamAppId, folder, "content");
    }

    private static CompatTitle SteamTitle(
        string[]? arguments = null, string? touchLayout = null, GraphicsSettings? graphics = null)
    {
        var bundled = TestEntries.Steam() with
        {
            Executable = new ExecutableSpec { Path = "bin/game.exe", WorkingDirectory = "bin", Arguments = arguments },
            Architecture = TitleArchitecture.X64,
            Drm = new DrmClassification { Ceg = CegStatus.No },
            TouchLayout = touchLayout,
            Graphics = graphics,
        };
        var device = TestEntries.Steam() with
        {
            Drm = new DrmClassification { SteamApi = false, SteamStub = false, SteamAppIdFile = false },
        };
        return new CompatTitle(
            TitleEntryResult.Loaded(bundled),
            TitleEntryResult.Loaded(device),
            CompatPrecedence.Merge(TestEntries.SteamId, bundled, device));
    }

    private async Task<TitleId> PlayableAsync()
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        return id;
    }

    // What the host reports of the session's processes. The launched program, 7, has no parent.
    private void Start(ulong process, ulong parent = 0) =>
        _host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, process, 0, parent));

    private void Exit(ulong process, long code, ulong parent = 0) =>
        _host.Raise(new HostEventInfo(SessionEvents.ProcessExited, code, process, 0, parent));

    private void EndSession(uint leftBehind = 0) =>
        _host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: leftBehind));
}
