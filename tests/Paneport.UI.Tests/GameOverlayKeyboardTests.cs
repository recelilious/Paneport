// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Paneport.Core.Compat;
using Paneport.Core.Input;
using Paneport.Core.Settings;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/input.md section 7.1: the row of the in-game menu that opens and closes the app's
// keyboard, what it shows, and what the overlay shows meanwhile. The keyboard and the router are the real
// ones, over a sink of this project's own.
public sealed class GameOverlayKeyboardTests
{
    [AvaloniaFact]
    public async Task TheRowOpensAndClosesTheKeyboardAndTheMenuCloses()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        var menu = overlay.ViewModel.Menu;
        var row = menu.Keys!;
        Assert.Equal("Open keyboard", row.ButtonText);

        overlay.OpenMenu();
        Assert.True(overlay.Router.IsBlocked);
        row.Command.Execute(null);
        overlay.Settle();
        Assert.True(overlay.Shown.IsShown);
        Assert.False(overlay.ViewModel.IsMenuOpen);
        Assert.False(overlay.Router.IsBlocked);
        Assert.Equal("Hide keyboard", row.ButtonText);

        // The menu leaves the keyboard open, so that its button can close it.
        overlay.OpenMenu();
        Assert.True(overlay.Shown.IsShown);
        row.Command.Execute(null);
        overlay.Settle();
        Assert.False(overlay.Shown.IsShown);
        Assert.False(overlay.ViewModel.IsMenuOpen);
        Assert.Equal("Open keyboard", row.ButtonText);

        // The keyboard's own key closes it, and the button says so.
        overlay.Keyboard.Open();
        Assert.Equal("Hide keyboard", row.ButtonText);
        overlay.Keyboard.Close();
        Assert.Equal("Open keyboard", row.ButtonText);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheQuestionBeforeTheEndClosesTheKeyboardForGood()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        var menu = overlay.ViewModel.Menu;
        overlay.Keyboard.Open();
        overlay.OpenMenu();
        Assert.True(overlay.Shown.IsShown);

        menu.End.Command.Execute(null);

        Assert.False(overlay.Shown.IsShown);
        Assert.Equal("Open keyboard", menu.Keys!.ButtonText);
        menu.Question!.No.Execute(null);
        Assert.False(overlay.Keyboard.IsOpen);
    }

    [AvaloniaFact]
    public async Task ARefusedCharacterIsNamedInOneSentenceUntilTextIsTaken()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        overlay.Keyboard.Open();
        Assert.Empty(overlay.ViewModel.KeyboardNoticeText);
        Assert.False(overlay.ViewModel.IsTopPanelShown);

        overlay.Shown.Paste(new string((char)0x4e2d, 1));
        Assert.True(overlay.ViewModel.IsTopPanelShown);
        Assert.Equal(
            "Only letters, digits and signs of a US keyboard can be pasted.", overlay.ViewModel.KeyboardNoticeText);

        overlay.Shown.Paste("a");
        Assert.Empty(overlay.ViewModel.KeyboardNoticeText);
        Assert.False(overlay.ViewModel.IsTopPanelShown);
    }

    [AvaloniaFact]
    public async Task TheOnScreenGamepadMakesRoomForTheKeyboard()
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { DeveloperMode = true };
        using var overlay = await OverlayWindow.StartAsync(game);
        overlay.ViewModel.UseOldGamepad();
        overlay.Settle();
        var gamepad = overlay.Find<OnScreenGamepad>("Gamepad");
        Assert.True(gamepad.IsVisible);

        overlay.Keyboard.Open();
        overlay.Settle();
        Assert.False(gamepad.IsVisible);

        // A touch beside the overlay's controls still goes to the game, where it is the mouse.
        Assert.False(TouchPassThrough.Keeps(overlay.Window, new Point(400, 100)));

        overlay.Keyboard.Close();
        overlay.Settle();
        Assert.True(gamepad.IsVisible);
    }

    [AvaloniaFact]
    public async Task TheKeyboardClosesWithTheGameAndWithTheOverlay()
    {
        using var game = new GameFixture();
        using (var overlay = await OverlayWindow.StartAsync(game))
        {
            overlay.Keyboard.Open();
            Assert.True(overlay.Shown.IsShown);
            game.Controller.Quit();
            overlay.Settle();
            Assert.False(overlay.Shown.IsShown);
        }

        using var second = new GameFixture();
        var other = await OverlayWindow.StartAsync(second);
        other.Keyboard.Open();
        other.Dispose();
        Assert.False(other.Keyboard.IsOpen);
    }

    [AvaloniaFact]
    public async Task TheKeyboardShowsItsMainPageEachTimeAndItsButtonsSayWhatTheyDo()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        var shown = overlay.Shown;
        List<string?> raised = [];
        shown.PropertyChanged += (_, change) => raised.Add(change.PropertyName);
        Assert.False(shown.IsShown);

        overlay.Keyboard.Open();
        Assert.Equal(
            (true, KeyboardPage.Main, false, "Hide", "Number pad and combinations", "Move up"),
            (shown.IsShown, shown.Page, shown.IsAtTheTop, shown.Close.Text, shown.Turn.Text, shown.Move.Text));

        shown.Turn.Command.Execute(null);
        Assert.Equal((KeyboardPage.More, "Main keyboard"), (shown.Page, shown.Turn.Text));
        Assert.Same(KeyboardLayout.KeysOf(KeyboardPage.More), shown.Layout);
        shown.Move.Command.Execute(null);
        Assert.Equal((true, "Move down"), (shown.IsAtTheTop, shown.Move.Text));
        Assert.All(
            ["IsShown", "IsAtTheTop", "Layout", "Move", "Page", "Turn"], name => Assert.Contains(name, raised));

        shown.Close.Command.Execute(null);
        Assert.False(shown.IsShown);
        overlay.Keyboard.Open();
        Assert.Equal((KeyboardPage.Main, true), (shown.Page, shown.IsAtTheTop));
    }

    [AvaloniaFact]
    public async Task ThePlaceAndTheStrengthAreKeptOnceTheyRestAndWhenTheKeyboardCloses()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        var shown = overlay.Shown;
        var settings = game.Fakes.Settings;
        var saves = settings.SaveCount;
        overlay.Keyboard.Open();
        Assert.Equal((85, "85%", 20, 100), (shown.Opacity.Number, shown.Opacity.Value, shown.Opacity.Minimum, shown.Opacity.Maximum));

        shown.Opacity.Change(60);
        shown.Opacity.Change(50);
        Assert.Equal(50, shown.Opacity.Number);
        Assert.Equal(saves, settings.SaveCount);
        Assert.Equal(TimeSpan.FromMilliseconds(500), Assert.Single(overlay.Timers).Delay);

        overlay.LetTimePass();
        Assert.Equal((saves + 1, 50), (settings.SaveCount, settings.Saved!.KeyboardOpacity));

        shown.Move.Command.Execute(null);
        overlay.Keyboard.Close();
        Assert.Equal((saves + 2, true), (settings.SaveCount, settings.Saved!.KeyboardAtTheTop));
        Assert.Empty(overlay.Timers);

        // Nothing that waits, nothing written; and a failure to write changes nothing that shows.
        overlay.Keyboard.Open();
        overlay.Keyboard.Close();
        Assert.Equal(saves + 2, settings.SaveCount);
        settings.SaveFailure = new IOException("full");
        overlay.Keyboard.Open();
        shown.Opacity.Change(30);
        overlay.LetTimePass();
        Assert.Equal((30, true), (shown.Opacity.Number, shown.IsAtTheTop));
    }

    [AvaloniaFact]
    public async Task ALaunchStartsWithWhatWasKept()
    {
        using var game = new GameFixture();
        game.Fakes.Settings.Saved = AppSettings.Default with { KeyboardAtTheTop = true, KeyboardOpacity = 40 };
        using var overlay = await OverlayWindow.StartAsync(game);

        Assert.Equal((true, "Move down", 40), (overlay.Shown.IsAtTheTop, overlay.Shown.Move.Text, overlay.Shown.Opacity.Number));
    }

    [AvaloniaFact]
    public async Task WithoutAKeyboardThereIsNoButton()
    {
        using var game = new GameFixture();
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        using var viewModel = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);

        Assert.Null(viewModel.Menu.Keys);
        Assert.Empty(viewModel.KeyboardNoticeText);
    }

    private sealed class OverlayWindow : IDisposable
    {
        private readonly GameOverlayView _view;

        private OverlayWindow(GameFixture game, double width, double height)
        {
            Router = new GameInputRouter(new NoSink(), game.Fakes.Time, NeverLater) { IsActive = true };
            Keyboard = new GameKeyboard(Router, game.Fakes.Time, Later);
            var kept = new TitlePlaySettings(game.Workspace.Compat, game.Fakes.Log, settings: game.Fakes.Settings);
            ViewModel = new GameOverlayViewModel(game.Controller, game.Monitor, Router, Keyboard, kept);
            _view = new GameOverlayView { DataContext = ViewModel };
            Window = new Window { Width = width, Height = height, Background = null, Content = _view };
            Window.Show();
            Settle();
        }

        public GameOverlayViewModel ViewModel { get; }

        public GameInputRouter Router { get; }

        public GameKeyboard Keyboard { get; }

        public KeyboardViewModel Shown => ViewModel.Keyboard!;

        // What waits for a later time, which the test lets come.
        public List<Waiting> Timers { get; } = [];

        public Window Window { get; }

        public static async Task<OverlayWindow> StartAsync(GameFixture game, double width = 874, double height = 402)
        {
            await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
            return new OverlayWindow(game, width, height);
        }

        public T Find<T>(string name)
            where T : Control =>
            _view.FindControl<T>(name) ?? throw new InvalidOperationException(name);

        public void OpenMenu()
        {
            ViewModel.OpenMenuCommand.Execute(null);
            Settle();
        }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            ViewModel.Dispose();
        }

        public void LetTimePass()
        {
            foreach (var timer in Timers.ToArray())
            {
                if (Timers.Remove(timer))
                {
                    timer.Action();
                }
            }
        }

        private Waiting Later(TimeSpan delay, Action action)
        {
            var waiting = new Waiting(Timers, delay, action);
            Timers.Add(waiting);
            return waiting;
        }

        // The times are tested in Paneport.Core.Tests.
        private static NoTimer NeverLater(TimeSpan delay, Action action) => new();
    }

    internal sealed class NoSink : IInputSink
    {
        public void Submit(ReadOnlySpan<InputEvent> events)
        {
        }
    }

    internal sealed class NoTimer : IDisposable
    {
        public void Dispose()
        {
        }
    }

    internal sealed class Waiting(List<Waiting> all, TimeSpan delay, Action action) : IDisposable
    {
        public TimeSpan Delay => delay;

        public Action Action => action;

        public void Dispose() => all.Remove(this);
    }
}
