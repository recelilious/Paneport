// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Paneport.Core.Input;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S6.1.5: the on-screen gamepad inside the game overlay: it follows the input's wish, lets go when
// the menu opens, reports to the input, and leaves room for the HUD and the menu button.
public sealed class GameOverlayGamepadTests
{
    public static TheoryData<double, double, double, double, double, double> Screens() => new()
    {
        // Width, height, then the safe area's left, top, right and bottom, in points.
        { 874, 402, 62, 0, 62, 21 },
        { 956, 440, 62, 0, 62, 21 },
        { 667, 375, 0, 0, 0, 0 },
        { 1133, 744, 0, 0, 0, 20 },
    };

    [AvaloniaFact]
    public async Task TheGamepadShowsWhenTheInputWantsItAndGoesWhenItDoesNot()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game);
        Assert.False(overlay.Gamepad.IsVisible);

        game.Input.ShowsOnScreenGamepad = true;
        overlay.Settle();
        Assert.True(overlay.Gamepad.IsVisible);

        var finger = overlay.Down(overlay.Center("a"));
        Assert.Equal(new PadState(PadButtons.A), game.Input.OnScreenStates[^1]);

        // A controller connects: the gamepad goes, and the game sees it neutral.
        game.Input.HasOnScreenGamepad = false;
        overlay.Settle();
        Assert.False(overlay.Gamepad.IsVisible);
        Assert.Equal(PadState.Neutral, game.Input.OnScreenStates[^1]);
        Assert.Equal(PadState.Neutral, overlay.Gamepad.State);

        overlay.Window.TouchEnd(finger, overlay.Center("a"));
        game.Input.HasOnScreenGamepad = true;
        overlay.Settle();
        Assert.True(overlay.Gamepad.IsVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheGamepadIsNotDrawnBeforeTheGameRuns()
    {
        using var game = new GameFixture();
        game.Input.ShowsOnScreenGamepad = true;
        using var overlay = new OverlayFixture(game);

        Assert.False(overlay.ViewModel.IsGamepadShown);
        Assert.False(overlay.Gamepad.IsVisible);

        var id = await game.PlayableAsync();
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        overlay.Settle();

        Assert.True(overlay.ViewModel.IsGamepadShown);
        Assert.True(overlay.Gamepad.IsVisible);
    }

    // S6.6.6: the layout that the title's entry names in touchLayout (docs/design/input.md section 10).
    // The standard layout is the only one that the app ships, so a name that the app does not ship
    // is the one case that differs from it in the entry; the overlay shows the standard layout then too.
    [AvaloniaFact]
    public async Task TheOverlayShowsTheLayoutThatTheEntryNames()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true, touchLayout: PadLayout.StandardName);

        Assert.Equal(PadLayout.StandardName, game.Controller.Config!.TouchLayout);
        Assert.Same(PadLayout.Standard, overlay.ViewModel.Layout);
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);
        Assert.True(overlay.Gamepad.IsVisible);
        Assert.Equal(
            PadLayout.Standard.Elements.Select(element => element.Id).Order(StringComparer.Ordinal),
            overlay.Gamepad.Frame.Elements.Select(place => place.Element.Id).Order(StringComparer.Ordinal));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AnEntryWithoutTheFieldGetsTheDefaultLayout()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);

        Assert.Equal(PadLayout.StandardName, game.Controller.Config!.TouchLayout);
        Assert.Same(PadLayout.Standard, overlay.ViewModel.Layout);
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);
    }

    [AvaloniaFact]
    public async Task ALayoutThatTheAppDoesNotShipShowsTheStandardLayoutAndTheGamepadStillWorks()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true, touchLayout: "not-shipped-yet");

        // The entry's name is kept; what is shown is the standard layout, and the gamepad answers touches.
        Assert.Equal("not-shipped-yet", game.Controller.Config!.TouchLayout);
        Assert.Same(PadLayout.Standard, overlay.ViewModel.Layout);
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);
        var finger = overlay.Down(overlay.Center("a"));
        Assert.Equal(new PadState(PadButtons.A), game.Input.OnScreenStates[^1]);
        overlay.Window.TouchEnd(finger, overlay.Center("a"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AnOverlayThatExistsBeforeTheLaunchTakesTheLayoutWhenTheLaunchStarts()
    {
        // The head builds the overlay once, before any title starts, as the iOS composition root does.
        using var game = new GameFixture();
        game.Input.ShowsOnScreenGamepad = true;
        using var overlay = new OverlayFixture(game);
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);

        var id = await game.PlayableAsync();
        await game.Workspace.Device.UpdateAsync(
            id, entry => entry! with { TouchLayout = PadLayout.StandardName }, CancellationToken.None);
        await game.Controller.LaunchAsync(id, CancellationToken.None);
        overlay.Settle();

        Assert.Equal(PadLayout.StandardName, game.Controller.Config!.TouchLayout);
        Assert.Same(PadLayout.Find(game.Controller.Config.TouchLayout), overlay.ViewModel.Layout);
        Assert.Same(overlay.ViewModel.Layout, overlay.Gamepad.Layout);
        Assert.True(overlay.Gamepad.IsVisible);
    }

    [AvaloniaFact]
    public async Task TheOverlayLetsGoOfItsViewModelAndDrawsTheStandardLayoutWithoutOne()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);

        overlay.View.DataContext = null;
        overlay.Settle();
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);

        // The overlay lets go of the view model that it had, and takes the one that it gets.
        overlay.View.DataContext = overlay.ViewModel;
        overlay.Settle();
        Assert.Same(PadLayout.Standard, overlay.Gamepad.Layout);
    }

    [AvaloniaFact]
    public async Task EachChangeOfTheTouchesIsOneReportToTheInput()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);

        var finger = overlay.Down(overlay.Center("b"));
        overlay.Window.TouchMove(finger, new Point(overlay.Center("b").X + 1, overlay.Center("b").Y));
        overlay.Settle();
        var other = overlay.Down(overlay.Center("rt"));
        overlay.Window.TouchEnd(other, overlay.Center("rt"));
        overlay.Window.TouchEnd(finger, overlay.Center("b"));
        overlay.Settle();

        Assert.Equal(
            [new PadState(PadButtons.B), new PadState(PadButtons.B, RightTrigger: 255), new PadState(PadButtons.B), PadState.Neutral],
            game.Input.OnScreenStates);
    }

    [AvaloniaFact]
    public async Task OpeningTheMenuReleasesEverythingAndTheMenuTakesTheTouches()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);
        var a = overlay.Down(overlay.Center("a"));
        var stick = overlay.Down(overlay.Center("left-stick"));
        overlay.Window.TouchMove(stick, new Point(overlay.Center("left-stick").X + 30, overlay.Center("left-stick").Y));
        overlay.Settle();
        Assert.NotEqual(PadState.Neutral, game.Input.OnScreenStates[^1]);

        overlay.ViewModel.OpenMenuCommand.Execute(null);
        overlay.Settle();

        Assert.True(game.Input.IsBlocked);
        Assert.Equal(PadState.Neutral, overlay.Gamepad.State);
        Assert.Equal(PadState.Neutral, game.Input.OnScreenStates[^1]);

        // The lifts of the fingers that were down change nothing, and a new touch is the menu's.
        var reports = game.Input.OnScreenStates.Count;
        overlay.Window.TouchEnd(a, overlay.Center("a"));
        overlay.Window.TouchEnd(stick, overlay.Center("left-stick"));
        overlay.Down(overlay.Center("b"));
        Assert.Equal(reports, game.Input.OnScreenStates.Count);
        Assert.True(overlay.Keeps(overlay.Center("b")));

        overlay.ViewModel.ResumeCommand.Execute(null);
        overlay.Settle();
        var y = overlay.Down(overlay.Center("y"));
        Assert.Equal(new PadState(PadButtons.Y), game.Input.OnScreenStates[^1]);
        overlay.Window.TouchEnd(y, overlay.Center("y"));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATouchBesideTheControlsGoesToTheGameAndOnAControlStaysWithTheOverlay()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);

        Assert.False(overlay.Keeps(new Point(437, 150)));
        Assert.False(overlay.Keeps(new Point(300, 20)));
        Assert.True(overlay.Keeps(overlay.Center("a")));
        Assert.True(overlay.Keeps(overlay.Center("dpad")));

        // With the gamepad hidden, the same points all go to the game.
        game.Input.ShowsOnScreenGamepad = false;
        overlay.Settle();
        Assert.False(overlay.Keeps(overlay.Center("a")));
    }

    [AvaloniaFact]
    public async Task TheMenuButtonLiesAboveTheGamepad()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true);
        var panel = Assert.IsType<Panel>(overlay.View.Content);

        Assert.True(panel.Children.IndexOf(overlay.MenuButton) > panel.Children.IndexOf(overlay.Gamepad));
        Assert.True(panel.Children.IndexOf(overlay.Hud) > panel.Children.IndexOf(overlay.Gamepad));
        Assert.True(panel.Children.IndexOf(overlay.MenuScreen) > panel.Children.IndexOf(overlay.MenuButton));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Screens))]
    public async Task NothingOverlapsOnTheScreensOfTheDevices(double width, double height, double left, double top, double right, double bottom)
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true, width, height, new Thickness(left, top, right, bottom));
        overlay.ShowHudWithFourLines();
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);
        var places = overlay.Gamepad.Frame.Elements;

        // The controls stay in the safe area and keep apart.
        foreach (var place in places)
        {
            foreach (var other in places.Where(other => other.Element.Id != place.Element.Id))
            {
                Assert.False(ShapesOverlap(place, other), $"{place.Element.Id} and {other.Element.Id}");
            }
        }

        // The HUD and the menu button stay in the safe area too, and off every control and hit area.
        var hud = overlay.Rectangle(overlay.Hud);
        var button = overlay.Rectangle(overlay.MenuButton);
        Assert.True(overlay.Hud.IsVisible);
        Assert.True(hud.Height > 50, $"The HUD is {hud.Height} high.");
        foreach (var (name, box) in new[] { ("HUD", hud), ("menu button", button) })
        {
            Assert.True(safe.Encloses(box), $"{name} {box} is not in {safe}");
            foreach (var place in places)
            {
                Assert.False(box.Overlaps(place.Drawn), $"{name} {box} overlaps {place.Element.Id} {place.Drawn}");
                Assert.False(box.Overlaps(place.Hit), $"{name} overlaps the hit area of {place.Element.Id}");
            }
        }

        Assert.False(hud.Overlaps(button));
    }

    // Whether what two controls draw shares a point: circles for the sticks and the round buttons,
    // rectangles for the bumpers and triggers, and the plus of the d-pad, checked every half point.
    private static bool ShapesOverlap(PadElementFrame first, PadElementFrame second)
    {
        var left = Math.Max(first.Drawn.Left, second.Drawn.Left);
        var right = Math.Min(first.Drawn.Right, second.Drawn.Right);
        var top = Math.Max(first.Drawn.Top, second.Drawn.Top);
        var bottom = Math.Min(first.Drawn.Bottom, second.Drawn.Bottom);
        for (var x = left; x < right; x += 0.5)
        {
            for (var y = top; y < bottom; y += 0.5)
            {
                if (Draws(first, x, y) && Draws(second, x, y))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Draws(PadElementFrame place, double x, double y)
    {
        var dx = (x - place.Center.X) / (place.Drawn.Width / 2);
        var dy = (y - place.Center.Y) / (place.Drawn.Height / 2);
        var element = place.Element;
        if (element.Kind == PadElementKind.DPad)
        {
            // The arms are 0.36 of the whole, as the control draws them.
            return Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 && (Math.Abs(dx) <= 0.36 || Math.Abs(dy) <= 0.36);
        }

        var isBar = element.Kind == PadElementKind.Trigger
            || (element.Buttons & (PadButtons.LeftShoulder | PadButtons.RightShoulder)) != 0;
        return isBar ? Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 : (dx * dx) + (dy * dy) <= 1;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Screens))]
    public async Task TheControlsStayInTheSafeArea(double width, double height, double left, double top, double right, double bottom)
    {
        using var game = new GameFixture();
        using var overlay = await OverlayFixture.StartAsync(game, showsGamepad: true, width, height, new Thickness(left, top, right, bottom));
        var safe = new PadRect(left, top, width - left - right, height - top - bottom);

        foreach (var place in overlay.Gamepad.Frame.Elements)
        {
            Assert.True(safe.Encloses(place.Drawn), place.Element.Id);
        }
    }

    // The overlay in a window with no background, as it lies over the game view.
    private sealed class OverlayFixture : IDisposable
    {
        private readonly GameFixture _game;

        public OverlayFixture(GameFixture game, double width = 874, double height = 402, Thickness? safeArea = null)
        {
            _game = game;
            ViewModel = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
            View = new GameOverlayView { DataContext = ViewModel, SafeArea = safeArea ?? new Thickness(62, 0, 62, 21) };
            Window = new Window { Width = width, Height = height, Background = null, Content = View };
            Window.Show();
            Settle();
        }

        public GameOverlayViewModel ViewModel { get; }

        public GameOverlayView View { get; }

        public Window Window { get; }

        public OnScreenGamepad Gamepad => Find<OnScreenGamepad>("Gamepad");

        public Border Hud => Find<Border>("Hud");

        public Button MenuButton => Find<Button>("MenuButton");

        public Border MenuScreen => Find<Border>("MenuScreen");

        public static async Task<OverlayFixture> StartAsync(
            GameFixture game,
            bool showsGamepad = false,
            double width = 874,
            double height = 402,
            Thickness? safeArea = null,
            string? touchLayout = null)
        {
            game.Input.ShowsOnScreenGamepad = showsGamepad;
            var id = await game.PlayableAsync();
            if (touchLayout is not null)
            {
                await game.Workspace.Device.UpdateAsync(
                    id, entry => entry! with { TouchLayout = touchLayout }, CancellationToken.None);
            }

            await game.Controller.LaunchAsync(id, CancellationToken.None);
            var overlay = new OverlayFixture(game, width, height, safeArea);
            overlay.Settle();
            return overlay;
        }

        public Point Center(string id)
        {
            var center = Gamepad.Frame.Of(PadLayout.Standard.Elements.Single(element => element.Id == id)).Center;
            return new Point(center.X, center.Y);
        }

        public bool Keeps(Point point) => TouchPassThrough.Keeps(Window, point);

        public IHeadlessTouchPointer Down(Point point)
        {
            var finger = Window.TouchBegin(point);
            Settle();
            return finger;
        }

        public PadRect Rectangle(Control control)
        {
            var origin = control.TranslatePoint(default, Window) ?? throw new InvalidOperationException("Not in the window.");
            return new PadRect(origin.X, origin.Y, control.Bounds.Width, control.Bounds.Height);
        }

        // Turns the HUD on and fills it with its longest form: the rates now, the measurement so
        // far, the memory and the game mode.
        public void ShowHudWithFourLines()
        {
            ViewModel.ToggleHudCommand.Execute(null);
            _game.Monitor.StartMeasurement();
            _game.Frames.PresentMany(101, 20);
            _game.Fakes.Time.Advance(SessionMonitor.TickPeriod);
            _game.Monitor.Tick();
            Settle();
        }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            ViewModel.Dispose();
        }

        private T Find<T>(string name)
            where T : Control =>
            View.FindControl<T>(name) ?? throw new InvalidOperationException(name);
    }
}
