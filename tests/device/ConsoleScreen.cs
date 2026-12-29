// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.DeviceTest;

namespace Paneport.IOS;

// The game screen of the console's programs that draw (L5): the status line of the run watch over the
// game view, whose layer GameDisplay hands to the host, and the same input that a game's own screen starts
// (DeviceGameInput). Main thread only. Not yet verified on device.
internal sealed class ConsoleScreen : IGameScreen
{
    private readonly Func<RootViewController?> _root;
    private readonly Func<RunStatusViewModel> _status;
    private readonly DeviceGameInput _input;
    private readonly GameDisplay _display;
    private bool? _wantedOnScreenGamepad;
    private RootViewController? _shownOn;
    private RunStatusViewModel? _viewModel;
    private RunStatusView? _view;

    // The status is made for each time the screen is shown: it needs the console, which needs this.
    public ConsoleScreen(Func<RootViewController?> root, Func<RunStatusViewModel> status, DeviceGameInput input, ILog log)
    {
        _root = root;
        _status = status;
        _input = input;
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

    // The console's programs keep every orientation: the steps of the device runs turn the phone on purpose.
    public Task HoldLandscapeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // The touch mode is read before anything on screen changes. A failure after that undoes what was done,
    // because the console hides only a screen that was shown.
    public async Task ShowAsync(GameGraphics graphics, TouchMouseMode? touch = null)
    {
        var mode = touch ?? await _input.LoadModeAsync();
        try
        {
            Show(graphics, mode);
        }
        catch
        {
            Hide();
            throw;
        }
    }

    // The input ends first, so that nothing that is held stays held and the controllers are free, and then
    // the display. The console calls this when the program ends, whatever ended it.
    public void Hide()
    {
        _input.Stop();
        if (_wantedOnScreenGamepad is { } wanted)
        {
            _input.Router.ShowsOnScreenGamepad = wanted;
            _wantedOnScreenGamepad = null;
        }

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

    private void Show(GameGraphics graphics, TouchMouseMode mode)
    {
        var root = _root() ?? throw new InvalidOperationException("There is no screen to show the program on.");
        _viewModel = _status();
        _view = new RunStatusView(_viewModel);
        _shownOn = root;
        _view.SafeArea = root.SafeAreaInsets;
        root.SafeAreaChanged += OnSafeAreaChanged;
        _display.Show(_view, graphics);

        // This screen draws no on-screen gamepad, which would otherwise take slot 0 while no controller is
        // connected, and the program would report a controller that nobody can press.
        _wantedOnScreenGamepad = _input.Router.ShowsOnScreenGamepad;
        _input.Router.ShowsOnScreenGamepad = false;
        _input.Router.TouchMode = mode;
        _input.Start(root);
    }

    private void OnSafeAreaChanged(object? sender, EventArgs e)
    {
        if (_view is { } view && _shownOn is { } root)
        {
            view.SafeArea = root.SafeAreaInsets;
        }
    }
}
