// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Memory;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;
using Paneport.Core.Tests.Library;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.UI.Tests;

// S6.1.5: what the overlay's view model takes from the input for the on-screen gamepad. It uses
// the game fixture of this project, which composes the services that it needs.
// The view models work on one thread, as in the app, and so these tests run on that of the headless app.
public sealed class GameOverlayViewModelTests
{
    [AvaloniaFact]
    public async Task TheGamepadIsShownWhenTheInputSaysSoAndTheGameRuns()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        Assert.False(overlay.IsGamepadShown);

        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        Assert.False(overlay.IsGamepadShown);
        overlay.UseOldGamepad();
        Assert.True(overlay.IsGamepadShown);

        game.Input.HasOnScreenGamepad = false;
        Assert.False(overlay.IsGamepadShown);
        Assert.False(overlay.Menu.Controls().CanChange);

        game.Input.HasOnScreenGamepad = true;
        Assert.True(overlay.IsGamepadShown);
    }

    [AvaloniaFact]
    public async Task TheMenusSwitchFollowsTheInputWhenItChangesTheGamepad()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.UseOldGamepad();
        var controls = overlay.Menu.Controls();
        game.Input.ShowsOnScreenGamepad = false;
        Assert.False(controls.IsOn);
        var changed = new List<string?>();
        overlay.PropertyChanged += (_, change) => changed.Add(change.PropertyName);
        controls.PropertyChanged += (_, change) => changed.Add(change.PropertyName);

        // The user's wish may change from somewhere else than the menu, such as a controller's settings.
        game.Input.ShowsOnScreenGamepad = true;

        Assert.Contains(nameof(SwitchRowViewModel.IsOn), changed);
        Assert.Contains(nameof(GameOverlayViewModel.IsGamepadShown), changed);
        Assert.True(controls.IsOn);
        Assert.True(overlay.IsGamepadShown);

        controls.Change(false);
        Assert.False(game.Input.ShowsOnScreenGamepad);
        Assert.False(overlay.IsGamepadShown);
    }

    // The numbers are one line of the rate, the memory and the heat; the developer mode shows all that is known.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheNumbersAreOneLineWithoutTheDeveloperMode(bool developer)
    {
        using var game = new GameFixture();
        if (developer)
        {
            TurnOnDeveloperMode(game);
        }

        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.Menu.Numbers().Change(true);
        game.Monitor.StartMeasurement();

        game.Frames.PresentMany(101, 20);
        game.Fakes.Time.Advance(SessionMonitor.TickPeriod);
        game.Monitor.Tick();

        if (!developer)
        {
            Assert.Equal("50 fps · Memory 1.0 of 6.0 GB · Temperature normal", overlay.HudText);
            return;
        }

        Assert.Contains("Now: 50.0 fps, 1% low 50.0", overlay.HudText, StringComparison.Ordinal);
        Assert.Contains("Memory: 1024 of 6144 MB", overlay.HudText, StringComparison.Ordinal);
        Assert.Contains("thermal: nominal", overlay.HudText, StringComparison.Ordinal);
        Assert.DoesNotContain("Interrupted", overlay.HudText, StringComparison.Ordinal);

        game.Monitor.NotePresence(AppPresence.Inactive);
        game.Monitor.NotePresence(AppPresence.Active);
        Assert.Contains("Interrupted once: the time out of Paneport does not count", overlay.HudText, StringComparison.Ordinal);
    }

    // S8.5.23: the player reads what the check program is for while it opens. Another title starts with no notice.
    [AvaloniaFact]
    public async Task TheCheckProgramStartsWithOneNotice()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        game.Workspace.ReviewGameCheck(game.Workspace.BringGameCheck());
        await game.Workspace.Importer.PlaceGameCheckAsync();

        await game.Controller.LaunchAsync(GameCheck.Id, CancellationToken.None);

        Assert.Equal("What arrives in Windows lights up. End it from the menu.", overlay.NoticeText);
        Read(game, 10);
        Assert.NotEmpty(overlay.NoticeText);
        Read(game);
        Assert.Empty(overlay.NoticeText);

        // The request to end the program keeps the game running, and says no second time what it is for.
        game.Controller.Quit();
        Assert.Empty(overlay.NoticeText);
    }

    // S8.5.23: a program that the user added under that name, to an app without the check program, starts like any
    // other.
    [AvaloniaFact]
    public async Task AProgramOfThatNameThatTheUserAddedStartsWithNoNotice()
    {
        var workspace = new ImportWorkspace();
        var id = await workspace.AddUnderTheCheckProgramsNameAsync();
        using var game = new GameFixture(workspace: workspace);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);

        await game.Controller.LaunchAsync(id, CancellationToken.None);

        Assert.Equal(GameLaunchPhase.Running, game.Controller.Phase);
        Assert.Empty(overlay.NoticeText);
    }

    // S8.4.4: when the host limits the frame rate because the device is hot, the player is told once
    // for some seconds, and the HUD names the limit for as long as it holds.
    [AvaloniaFact]
    public async Task ALimitByHeatIsAnnouncedAndThenOnlyInTheHud()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        game.Frames.Limit = new FrameLimit(60, 0);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        Assert.False(overlay.IsTopPanelShown);

        BecomesThermal(game, ThermalState.Serious);
        game.Frames.Limit = new FrameLimit(30, 30);
        Read(game);
        Assert.Equal("The phone is hot. The game is limited to 30 frames per second until it cools down.", overlay.NoticeText);
        Assert.True(overlay.IsTopPanelShown);

        // The notice stays for twenty ticks of half a second, and the tick that read the limit is the first.
        // A tighter limit brings it back.
        Read(game, 9);
        Assert.NotEmpty(overlay.NoticeText);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        overlay.Menu.Numbers().Change(true);
        Assert.Contains("Limit: 30 fps, because the phone is hot", overlay.HudText, StringComparison.Ordinal);
        game.Frames.Limit = new FrameLimit(20, 20);
        Read(game);
        Assert.Contains("limited to 20 frames", overlay.NoticeText, StringComparison.Ordinal);

        // A limit that is relaxed, and the title's own cap, need no notice.
        game.Frames.Limit = new FrameLimit(30, 30);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        game.Frames.Limit = new FrameLimit(24, 30);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        Assert.Contains("Limit: 24 fps\n", overlay.HudText, StringComparison.Ordinal);
    }

    // Each time the phone becomes very hot, the player is told once, cap or none, and the notice of a
    // limit does not show with it.
    [AvaloniaFact]
    public async Task AVeryHotPhoneIsAnnouncedEachTimeInPlaceOfTheLimit()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        BecomesThermal(game, ThermalState.Serious);
        game.Frames.Limit = new FrameLimit(40, 40);
        Read(game);
        Assert.Contains("limited to 40 frames", overlay.NoticeText, StringComparison.Ordinal);

        BecomesThermal(game, ThermalState.Critical);
        game.Frames.Limit = new FrameLimit(30, 30);
        Read(game);
        const string VeryHot = "The phone is very hot. Take a break, or lower the game's resolution.";
        Assert.Equal(VeryHot, overlay.NoticeText);

        Read(game, 10);
        Assert.Empty(overlay.NoticeText);

        BecomesThermal(game, ThermalState.Serious);
        Read(game);
        Assert.Empty(overlay.NoticeText);

        BecomesThermal(game, ThermalState.Critical);
        game.Frames.Limit = new FrameLimit(0, 0);
        Read(game);
        Assert.Equal(VeryHot, overlay.NoticeText);
    }

    // The game's own rate holds the cap up, which the HUD says; the cap slows nothing, so no notice does.
    [AvaloniaFact]
    public async Task TheHudSaysWhenTheGamesOwnRateHoldsTheCap()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        game.Session.RefreshRate = 120;
        BecomesThermal(game, ThermalState.Serious);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.Menu.Numbers().Change(true);

        // The game presents at 60 for 62 s: the trial finds it, and the cap of 40 is raised to 60.
        for (var tick = 0; tick < 124; tick++)
        {
            game.Frames.PresentMany(30, 1000.0 / 60);
            game.Monitor.Tick();
        }

        game.Frames.Limit = new FrameLimit(60, 60);
        Read(game);

        Assert.Contains("Limit: 60 fps, the game's own rate", overlay.HudText, StringComparison.Ordinal);
        Assert.Empty(overlay.NoticeText);
    }

    [AvaloniaFact]
    public async Task ACapOfThePresetForACoolPhoneIsNotAnnounced()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        game.Session.RefreshRate = 120;
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.Menu.Numbers().Change(true);

        game.Frames.Limit = new FrameLimit(80, 80);
        Read(game);
        BecomesThermal(game, ThermalState.Fair);
        game.Frames.Limit = new FrameLimit(60, 60);
        Read(game);

        Assert.Empty(overlay.NoticeText);
        Assert.Contains("Limit: 60 fps, by the heat preset\n", overlay.HudText, StringComparison.Ordinal);

        BecomesThermal(game, ThermalState.Serious);
        game.Frames.Limit = new FrameLimit(40, 40);
        Read(game);

        Assert.Contains("limited to 40 frames", overlay.NoticeText, StringComparison.Ordinal);
        Assert.Contains("Limit: 40 fps, because the phone is hot", overlay.HudText, StringComparison.Ordinal);
    }

    // The title's own cap goes before the heat cap, so nothing blames the heat for it.
    [AvaloniaFact]
    public async Task ATitlesOwnCapIsNotBlamedOnTheHeat()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        var id = await game.PlayableAsync();
        await game.Workspace.Compat.Device.UpdateAsync(
            id, entry => entry! with { Graphics = new GraphicsSettings { FrameRateCap = 30 } }, CancellationToken.None);
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        overlay.Menu.Numbers().Change(true);

        BecomesThermal(game, ThermalState.Serious);
        game.Frames.Limit = new FrameLimit(30, 30);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        Assert.Contains("Limit: 30 fps\n", overlay.HudText, StringComparison.Ordinal);

        game.Frames.Limit = new FrameLimit(30, 24);
        Read(game);
        Assert.Empty(overlay.NoticeText);
        Assert.Contains("Limit: 30 fps\n", overlay.HudText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ThePlayerIsToldToSaveWhileTheMemoryIsNearlyFull()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);

        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Warning, 0, 0));
        Read(game);
        Assert.Empty(overlay.NoticeText);

        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Critical, 0, 0));
        Read(game, 40);
        Assert.Contains("Save your game now", overlay.NoticeText, StringComparison.Ordinal);

        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Normal, 0, 0));
        Read(game);
        Assert.Empty(overlay.NoticeText);
    }

    // S8.6.6: a game that names an API that Paneport cannot show yet says so while it shows nothing.
    [AvaloniaFact]
    public async Task AMissingPictureNamesTheApiThatIsNotSupportedYet()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        var id = await game.PlayableAsync();
        var image = new SyntheticImage();
        image.Imports.Add("d3d9.dll");
        await File.WriteAllBytesAsync(
            Path.Combine(game.Workspace.Importer.InstallFolderOf(id), SyntheticFolder.MainProgram),
            image.Build(),
            TestContext.Current.CancellationToken);
        await game.Controller.LaunchAsync(id, CancellationToken.None);

        game.Fakes.Time.Advance(SessionMonitor.PictureWait);
        Read(game);

        Assert.Equal(
            "Paneport has not seen a picture from the game yet. It may use DirectX 9, which Paneport does not support yet.",
            overlay.NoticeText);
        using (EnglishTexts.Chinese())
        {
            Read(game);
            Assert.Equal("还没看到游戏的画面。它可能用的是 DirectX 9，Paneport 现在还不支持。", overlay.NoticeText);
        }
    }

    // session-flow.md section 6: a game without a picture is said for some seconds, after the warnings.
    [AvaloniaFact]
    public async Task AMissingPictureIsSaidForTenSecondsAndGoesAtTheFirstPresent()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        const string Text = "Paneport has not seen a picture from the game yet. Some games take longer to start.";

        game.Fakes.Time.Advance(SessionMonitor.PictureWait);
        Read(game);
        Assert.Equal(Text, overlay.NoticeText);
        Assert.True(overlay.IsTopPanelShown);
        Read(game, 9);
        Assert.Equal(Text, overlay.NoticeText);
        Read(game);
        Assert.Empty(overlay.NoticeText);

        using var second = new GameFixture();
        using var other = new GameOverlayViewModel(second.Controller, second.Monitor, second.Input);
        await second.Controller.LaunchAsync(await second.PlayableAsync(), CancellationToken.None);
        second.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Critical, 0, 0));
        second.Fakes.Time.Advance(SessionMonitor.PictureWait);
        Read(second);
        Assert.Contains("Save your game now", other.NoticeText, StringComparison.Ordinal);
        second.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.PressureChanged, (long)MemoryPressure.Normal, 0, 0));
        Read(second);
        Assert.Equal(Text, other.NoticeText);
        second.Frames.Present(16);
        Read(second);
        Assert.Empty(other.NoticeText);
    }

    // A host that is older than the call gives no limit, says so once in the log, and costs nothing else.
    [AvaloniaFact]
    public async Task AnUnreadableLimitIsLoggedOnce()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        game.Frames.LimitFailure = "Unsupported";

        Read(game, 4);

        Assert.Equal(default, game.Monitor.Limit);
        Assert.Single(game.Fakes.Log.Lines, line => line.Message.Contains("frame rate limit failed", StringComparison.Ordinal));
        Assert.Empty(overlay.NoticeText);
    }

    private static void TurnOnDeveloperMode(GameFixture game) =>
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };

    // The monitor reads the memory and the limit at every second tick.
    // The phone's state changes, as the host reports it.
    private static void BecomesThermal(GameFixture game, ThermalState state)
    {
        game.Fakes.Host.Thermal = state;
        game.Fakes.Host.Raise(new HostEventInfo(MemoryEvents.ThermalStateChanged, (long)state, 0, 0));
    }

    private static void Read(GameFixture game, int times = 1)
    {
        for (var index = 0; index < times * 2; index++)
        {
            game.Monitor.Tick();
        }
    }

    [AvaloniaFact]
    public void TheStateOfTheTouchesGoesToTheInput()
    {
        using var game = new GameFixture();
        using var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);

        overlay.UpdateGamepad(new PadState(PadButtons.A));
        overlay.UpdateGamepad(PadState.Neutral);

        Assert.Equal([new PadState(PadButtons.A), PadState.Neutral], game.Input.OnScreenStates);
    }

    [AvaloniaFact]
    public async Task ADisposedViewModelFollowsTheInputNoMore()
    {
        using var game = new GameFixture();
        TurnOnDeveloperMode(game);
        var overlay = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        overlay.UseOldGamepad();
        overlay.Dispose();
        var changed = new List<string?>();
        overlay.PropertyChanged += (_, change) => changed.Add(change.PropertyName);

        game.Input.ShowsOnScreenGamepad = false;
        game.Input.HasOnScreenGamepad = false;

        Assert.Empty(changed);
        Assert.True(overlay.IsGamepadShown);
    }
}
