// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Input;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// docs/design/input.md section 7.1: the row of the in-game menu that opens and closes the phone's
// keyboard, and what the overlay shows meanwhile. The keyboard and the router are the real ones, over
// a panel and a sink of this project's own.
public sealed class GameOverlayKeyboardTests
{
    [AvaloniaFact]
    public async Task TheRowOpensAndClosesTheKeyboardAndTheMenuCloses()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        Assert.Equal("Show the keyboard", overlay.Row.Content);

        overlay.Click(overlay.MenuButton);
        Assert.True(overlay.Router.IsBlocked);
        overlay.Click(overlay.Row);
        Assert.True(overlay.Panel.IsShown);
        Assert.False(overlay.Menu.IsVisible);
        Assert.False(overlay.Router.IsBlocked);
        Assert.Equal("Hide the keyboard", overlay.Row.Content);

        // The menu leaves the keyboard open, so that its row can close it.
        overlay.Click(overlay.MenuButton);
        Assert.True(overlay.Panel.IsShown);
        overlay.Click(overlay.Row);
        Assert.False(overlay.Panel.IsShown);
        Assert.False(overlay.Menu.IsVisible);
        Assert.Equal("Show the keyboard", overlay.Row.Content);

        // The keyboard's own key closes it, and the row says so.
        overlay.Keyboard.Open();
        overlay.Keyboard.Close();
        overlay.Settle();
        Assert.Equal("Show the keyboard", overlay.Row.Content);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ARefusedCharacterIsNamedInOneSentenceUntilTextIsTaken()
    {
        using var warnings = AvaloniaWarnings.Record();
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
        var notice = overlay.Find<TextBlock>("KeyboardNotice");
        overlay.Keyboard.Open();
        overlay.Settle();
        Assert.False(notice.IsEffectivelyVisible);

        overlay.Keyboard.Insert(new string((char)0x4e2d, 1));
        overlay.Settle();
        Assert.True(notice.IsEffectivelyVisible);
        Assert.Equal("For now you can type only the letters, digits and signs of a US keyboard.", notice.Text);

        overlay.Keyboard.Insert("a");
        overlay.Settle();
        Assert.False(notice.IsEffectivelyVisible);
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task TheOnScreenGamepadMakesRoomForTheKeyboard()
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game);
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

    // On its side, a phone's keyboard takes a little more than the lower half of the screen, and the menu
    // must stay within reach to close it.
    [AvaloniaTheory]
    [InlineData(874, 402)]
    [InlineData(667, 375)]
    public async Task TheRowStaysAboveTheKeyboard(double width, double height)
    {
        using var game = new GameFixture();
        using var overlay = await OverlayWindow.StartAsync(game, width, height);
        overlay.Click(overlay.MenuButton);
        var row = overlay.Row;
        var bottom = row.TranslatePoint(new Point(0, row.Bounds.Height), overlay.Window)!.Value.Y;

        Assert.True(bottom <= height * 0.45, $"The row ends at {bottom} of {height}.");
    }

    [AvaloniaFact]
    public async Task TheKeyboardClosesWithTheGameAndWithTheOverlay()
    {
        using var game = new GameFixture();
        using (var overlay = await OverlayWindow.StartAsync(game))
        {
            overlay.Keyboard.Open();
            Assert.True(overlay.Panel.IsShown);
            game.Controller.Quit();
            overlay.Settle();
            Assert.False(overlay.Panel.IsShown);
        }

        using var second = new GameFixture();
        var other = await OverlayWindow.StartAsync(second);
        other.Keyboard.Open();
        other.Dispose();
        Assert.False(other.Panel.IsShown);
    }

    [AvaloniaFact]
    public async Task WithoutAKeyboardThereIsNoRow()
    {
        using var game = new GameFixture();
        await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
        using var viewModel = new GameOverlayViewModel(game.Controller, game.Monitor, game.Input);
        var view = new GameOverlayView { DataContext = viewModel };

        Assert.False(view.FindControl<Button>("KeyboardToggle")!.IsVisible);
        viewModel.ToggleKeyboardCommand.Execute(null);
        Assert.Empty(viewModel.KeyboardNoticeText);
    }

    private sealed class OverlayWindow : IDisposable
    {
        private readonly GameOverlayViewModel _viewModel;
        private readonly GameOverlayView _view;

        private OverlayWindow(GameFixture game, double width, double height)
        {
            Router = new GameInputRouter(new NoSink(), game.Fakes.Time, NeverLater) { IsActive = true };
            Keyboard = new GameKeyboard(Router, Panel, NeverLater);
            _viewModel = new GameOverlayViewModel(game.Controller, game.Monitor, Router, Keyboard);
            _view = new GameOverlayView { DataContext = _viewModel };
            Window = new Window { Width = width, Height = height, Background = null, Content = _view };
            Window.Show();
            Settle();
        }

        public GameInputRouter Router { get; }

        public GameKeyboard Keyboard { get; }

        public FakeKeyboardPanel Panel { get; } = new();

        public Window Window { get; }

        public Button MenuButton => Find<Button>("MenuButton");

        public Button Row => Find<Button>("KeyboardToggle");

        public Control Menu => Find<Control>("MenuScreen");

        public static async Task<OverlayWindow> StartAsync(GameFixture game, double width = 874, double height = 402)
        {
            await game.Controller.LaunchAsync(await game.PlayableAsync(), CancellationToken.None);
            return new OverlayWindow(game, width, height);
        }

        public T Find<T>(string name)
            where T : Control =>
            _view.FindControl<T>(name) ?? throw new InvalidOperationException(name);

        public void Click(Control control)
        {
            var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)
                ?? throw new InvalidOperationException("The control is not in the window.");
            Window.MouseDown(middle, Avalonia.Input.MouseButton.Left);
            Window.MouseUp(middle, Avalonia.Input.MouseButton.Left);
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
            _viewModel.Dispose();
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
}
