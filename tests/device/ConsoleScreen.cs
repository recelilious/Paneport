// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.DeviceTest;

namespace Paneport.IOS;

// The game screen of the console's programs that draw (L5): the status line of the run watch over the
// game view, whose layer GameDisplay hands to the host. Main thread only. Not yet verified on device.
internal sealed class ConsoleScreen : IGameScreen
{
    private readonly Func<RootViewController?> _root;
    private readonly Func<RunStatusViewModel> _status;
    private readonly GameDisplay _display;
    private RootViewController? _shownOn;
    private RunStatusViewModel? _viewModel;
    private RunStatusView? _view;

    // The status is made for each time the screen is shown: it needs the console, which needs this.
    public ConsoleScreen(Func<RootViewController?> root, Func<RunStatusViewModel> status, ILog log)
    {
        _root = root;
        _status = status;
        _display = new GameDisplay(root, log);
        _display.Failed += (_, text) => Failed?.Invoke(this, text);
        _display.OffMainLayoutsCounted += (_, text) => OffMainLayoutsCounted?.Invoke(this, text);
    }

    // Raised with the sentence of the off-main layout counts each time the display is detached.
    public event EventHandler<string>? OffMainLayoutsCounted;

    // Raised with a few words when the picture could not come back after the scene was inactive.
    public event EventHandler<string>? Failed;

    public double RefreshRate => GameDisplay.RefreshRateOf(_root());

    public ScreenPixels Pixels => GameDisplay.PixelsOf(_root());

    public Task ShowAsync(GameGraphics graphics)
    {
        _viewModel = _status();
        _view = new RunStatusView(_viewModel);
        _shownOn = _root();
        if (_shownOn is { } root)
        {
            _view.SafeArea = root.SafeAreaInsets;
            root.SafeAreaChanged += OnSafeAreaChanged;
        }

        try
        {
            _display.Show(_view, graphics);
        }
        catch
        {
            Hide();
            throw;
        }

        return Task.CompletedTask;
    }

    public void Hide()
    {
        _display.Hide();
        if (_shownOn is { } root)
        {
            root.SafeAreaChanged -= OnSafeAreaChanged;
        }

        _viewModel?.Dispose();
        _shownOn = null;
        _viewModel = null;
        _view = null;
    }

    private void OnSafeAreaChanged(object? sender, EventArgs e)
    {
        if (_view is { } view && _shownOn is { } root)
        {
            view.SafeArea = root.SafeAreaInsets;
        }
    }
}
