// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Foundation;
using Paneport.Core.Diagnostics;
using Paneport.Core.Display;
using Paneport.Core.Gates;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.IOS;
using UIKit;

namespace Paneport.DeviceTest;

// One run of the overlay gate on the screen (game-view-and-overlay.md section 8): it shows the
// overlay, attaches the renderer to the render loop, listens to the touches of both views, keeps
// the screen on, and puts everything back exactly once when the run ends, by Done, by a failed
// frame or because a newer screen took over. It runs on the main thread, which is also the UI
// thread. Nothing in Start or Stop throws: a missing part becomes a message.
internal sealed class OverlayGateSession : ITouchObserver
{
    private const string LogSource = "OverlayGate";
    private const double ReadoutSeconds = 0.5;

    private readonly RootViewController _screen;
    private readonly DiagnosticsSources _diagnostics;
    private readonly PersonalDataRedactor _redactor;
    private readonly ILog _log;
    private readonly TouchLedger _ledger = new();
    private readonly TouchLog _touchLog = new(8);
    private readonly TouchTrail _trail = new(1, 1);
    private readonly OverlayGateRenderer _renderer;
    private readonly MoveRateMeter _gameViewDrags = new();
    private readonly MoveRateMeter _overlayDrags = new();
    private GateRunMetrics _metrics = new();
    private IDisposable? _following;
    private OverlayGateView? _view;
    private IDisposable? _timer;
    private State _state;
    private bool _idleBefore;
    private bool _summaryBusy;
    private FrameStatisticsSummary? _latest;
    private double _startedAt;
    private double _lastTickAt;
    private int _lastFrames;
    private string? _message;
    private bool _quiet;

    public OverlayGateSession(
        RootViewController screen, DiagnosticsSources diagnostics, PersonalDataRedactor redactor, ILog log)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(redactor);
        ArgumentNullException.ThrowIfNull(log);
        _screen = screen;
        _diagnostics = diagnostics;
        _redactor = redactor;
        _log = log;
        _renderer = new OverlayGateRenderer(_trail);
    }

    private enum State
    {
        New,
        Running,
        Ended,
    }

    // Raised on the UI thread when the run has ended, with the reason.
    public event EventHandler<string>? Ended;

    // Raised on the UI thread with the text of the result, once its statistics are worked out.
    public event EventHandler<string>? ResultReady;

    public bool IsRunning => _state == State.Running;

    // Starts the run. Returns null on success, or the message of what is missing, with everything
    // that was set up put back. A missing Metal device is not a failure: the overlay shows and the
    // message names what the pattern lacks.
    public string? Start()
    {
        if (_state != State.New)
        {
            return "The run was started already.";
        }

        if (_screen.IsReplaced)
        {
            return "The screen was replaced by a newer one.";
        }

        try
        {
            var view = new OverlayGateView { SafeArea = _screen.SafeAreaInsets };
            _view = view;
            if (!_screen.ShowOverlay(view))
            {
                _view = null;
                return "The shell has no screen to show the overlay on.";
            }

            _state = State.Running;
            view.DoneRequested += OnDone;
            view.ResetRequested += OnReset;
            view.LayoutChanged += OnLayoutChanged;
            _screen.SafeAreaChanged += OnSafeAreaChanged;
            _screen.Replaced += OnReplaced;
            OnLayoutChanged(this, EventArgs.Empty);
            _screen.FrameStatistics.Reset();
            _trail.Resize(_screen.GameView.PixelSize.Width, _screen.GameView.PixelSize.Height);

            var loop = _screen.RenderLoop;
            loop.Failed += OnLoopFailed;
            _message = loop.Attach(_renderer);
            _screen.TouchReporter.Observer = this;
            _idleBefore = UIApplication.SharedApplication.IdleTimerDisabled;
            UIApplication.SharedApplication.IdleTimerDisabled = true;
            _startedAt = OverlayGateClock.Seconds;
            _lastTickAt = _startedAt;
            FollowMemory();
            _timer = DispatcherTimer.Run(Tick, TimeSpan.FromSeconds(ReadoutSeconds));
            UpdateReadouts();
            _log.Write(LogLevel.Information, LogSource, _message is null ? "The run started." : "The run started without the pattern.");
            return null;
        }
        catch (Exception exception)
        {
            var type = exception.GetType().Name;
            _log.Write(LogLevel.Warning, LogSource, $"The run did not start ({type}).");
            _quiet = true;
            Stop(null);
            return $"The overlay gate could not start ({type}).";
        }
    }

    // Ends the run by Done, with no reason, or by the reason that is given. Does nothing after the
    // first call.
    public void Stop(string? reason)
    {
        if (_state == State.Ended)
        {
            return;
        }

        var wasRunning = _state == State.Running;
        _state = State.Ended;
        var summarize = wasRunning;

        // What the result needs from the live views is read before they go.
        var snapshot = wasRunning ? Capture() : null;
        Guard(() =>
        {
            _timer?.Dispose();
            _timer = null;
        });
        Guard(() =>
        {
            _following?.Dispose();
            _following = null;
        });
        Guard(() =>
        {
            if (ReferenceEquals(_screen.TouchReporter.Observer, this))
            {
                _screen.TouchReporter.Observer = null;
            }
        });
        Guard(() =>
        {
            _screen.RenderLoop.Failed -= OnLoopFailed;
            _screen.RenderLoop.Detach();
        });
        Guard(() =>
        {
            _screen.SafeAreaChanged -= OnSafeAreaChanged;
            _screen.Replaced -= OnReplaced;
            if (_view is { } view)
            {
                view.DoneRequested -= OnDone;
                view.ResetRequested -= OnReset;
                view.LayoutChanged -= OnLayoutChanged;
            }

            _screen.HideOverlay();
        });
        if (wasRunning)
        {
            Guard(() => UIApplication.SharedApplication.IdleTimerDisabled = _idleBefore);
        }

        _view = null;
        _log.Write(LogLevel.Information, LogSource, "The run ended.");
        if (_quiet)
        {
            return;
        }

        Ended?.Invoke(this, reason ?? "Done.");
        if (summarize && snapshot is not null)
        {
            _ = FinishAsync(snapshot, reason ?? "Done.");
        }
    }

    public void OnTouch(in TouchSample sample)
    {
        _ledger.OnTouch(in sample);
        if (_touchLog.Update(sample.Id, sample.Owner, sample.Phase))
        {
            _view?.SetLogLines(_touchLog.Lines);
        }

        var drags = sample.Owner == TouchOwner.GameView ? _gameViewDrags : _overlayDrags;
        if (sample.Phase == TouchPhase.Moved)
        {
            drags.Add(sample.Id, sample.TimestampSeconds);
        }
        else if (sample.Phase is TouchPhase.Ended or TouchPhase.Cancelled)
        {
            drags.End(sample.Id);
        }

        if (sample.Owner != TouchOwner.GameView || sample.Phase == TouchPhase.Ended || sample.Phase == TouchPhase.Cancelled)
        {
            return;
        }

        // The trail is in pixels of the game view's drawable.
        var scale = (double)_screen.GameView.ContentScaleFactor;
        var size = _screen.GameView.PixelSize;
        _trail.Resize(size.Width, size.Height);
        var now = OverlayGateClock.Seconds;
        _trail.AddDot(sample.X * scale, sample.Y * scale, now);
        if (sample.Phase == TouchPhase.Began)
        {
            _trail.AddMarker(sample.X * scale, sample.Y * scale, now);
        }
    }

    public void OnOpenTouches(IReadOnlyCollection<long> ids) => _ledger.OnOpenTouches(ids);

    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            // The steps of Stop are independent; one that fails must not keep the others from
            // putting their part back. The type is not logged here because a step may fail only
            // because the screen is already gone.
        }
    }

    private static string Rate(double? rate, long events) =>
        rate is { } value
            ? string.Create(CultureInfo.InvariantCulture, $"{value:0.0} per second ({events:N0} events)")
            : $"no drag measured ({events:N0} events)";

    private static string Fps(double value) => string.Create(CultureInfo.InvariantCulture, $"{value:0.0}");

    private static string DescribeBrush(IBrush? brush) => brush switch
    {
        null => "none",
        ISolidColorBrush solid => string.Create(CultureInfo.InvariantCulture, $"solid {solid.Color}, opacity {solid.Opacity:0.##}"),
        _ => brush.GetType().Name,
    };

    // The run's memory and thermal state, from the start of the run or from the last Reset.
    private void FollowMemory()
    {
        _following?.Dispose();
        _metrics = new GateRunMetrics();
        _following = _metrics.Follow(_diagnostics.Memory);
    }

    private void OnDone(object? sender, EventArgs e) => Stop(null);

    private void OnReset(object? sender, EventArgs e)
    {
        _ledger.Reset();
        _touchLog.Clear();
        _trail.Clear();
        _gameViewDrags.Reset();
        _overlayDrags.Reset();
        _view?.PointerMoves.Reset();
        _view?.AnimationFrames.Reset();
        _screen.FrameStatistics.Reset();
        _latest = null;
        _lastFrames = 0;
        _startedAt = OverlayGateClock.Seconds;
        FollowMemory();
        _view?.SetLogLines(_touchLog.Lines);
        UpdateReadouts();
    }

    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (_view?.Layout is not { } layout)
        {
            return;
        }

        _renderer.Layout = layout;
        _touchLog.Capacity = layout.LogLines;
        _view.SetLogLines(_touchLog.Lines);
    }

    private void OnSafeAreaChanged(object? sender, EventArgs e)
    {
        if (_view is { } view)
        {
            view.SafeArea = _screen.SafeAreaInsets;
        }
    }

    private void OnLoopFailed(object? sender, EventArgs e) =>
        Stop($"The render loop failed ({_screen.RenderLoop.FailureType}).");

    private void OnReplaced(object? sender, EventArgs e) => Stop("The screen was replaced by a newer one.");

    private bool Tick()
    {
        if (_state != State.Running)
        {
            return false;
        }

        UpdateReadouts();
        return true;
    }

    // Updates the readouts of the overlay. The statistics are summarized off the UI thread, and
    // the readout shows the latest summary that finished.
    private void UpdateReadouts()
    {
        if (_view is not { } view)
        {
            return;
        }

        view.SetCountersText(string.Create(
            CultureInfo.InvariantCulture,
            $"Began {_ledger.Began}  Ended {_ledger.Ended}\nCancelled {_ledger.Cancelled}  Swallowed {_ledger.Swallowed}\nLost {_ledger.Lost}  Open {_ledger.Open}"));

        var now = OverlayGateClock.Seconds;
        var text = new StringBuilder();
        if (_latest is { } summary)
        {
            var interval = now - _lastTickAt;
            var live = interval > 0 && summary.Frames >= _lastFrames ? (summary.Frames - _lastFrames) / interval : 0;
            _lastFrames = summary.Frames;
            _lastTickAt = now;
            text.Append(CultureInfo.InvariantCulture, $"Presented {Fps(live)} fps, median {Fps(summary.MedianFramesPerSecond)}\n");
            text.Append(CultureInfo.InvariantCulture, $"1% low {(summary.OnePercentLowFramesPerSecond is { } low ? Fps(low) : "n/a")}, skipped {summary.Skipped}");
        }
        else
        {
            text.Append("Presented: no frames yet\n");
        }

        if (!_screen.RenderLoop.StatisticsAvailable)
        {
            text.Append("\nNo presented times on this device.");
        }
        else if (_message is not null)
        {
            text.Append('\n').Append(_message);
        }

        view.SetFrameRateText(text.ToString());
        if (!_summaryBusy)
        {
            _ = RefreshSummaryAsync();
        }
    }

    private async Task RefreshSummaryAsync()
    {
        _summaryBusy = true;
        try
        {
            var statistics = _screen.FrameStatistics;
            var summary = await Task.Run(statistics.Summarize);
            if (_state == State.Running)
            {
                _latest = summary;
            }
        }
        finally
        {
            _summaryBusy = false;
        }
    }

    // Reads what the result needs from the views that are about to go.
    private Snapshot Capture()
    {
        string background = "unknown";
        string fallback = "unknown";
        if (_view is { } view && TopLevel.GetTopLevel(view) is { } root)
        {
            background = DescribeBrush(root.Background);
            fallback = DescribeBrush(root.TransparencyBackgroundFallback);
        }

        var maximum = _screen.GameView.Window?.WindowScene?.Screen is { } screen ? (long)screen.MaximumFramesPerSecond : 0;
        return new Snapshot(
            OverlayGateClock.Seconds - _startedAt,
            _ledger.Began,
            _ledger.Ended,
            _ledger.Cancelled,
            _ledger.Swallowed,
            _ledger.Lost,
            _ledger.Open,
            Rate(_gameViewDrags.Rate, _gameViewDrags.Events),
            Rate(_overlayDrags.Rate, _overlayDrags.Events),
            Rate(_view?.PointerMoves.Rate, _view?.PointerMoves.Events ?? 0),
            Rate(_view?.AnimationFrames.Rate, _view?.AnimationFrames.Events ?? 0),
            background,
            fallback,
            maximum,
            NSProcessInfo.ProcessInfo.LowPowerModeEnabled,
            _screen.RenderLoop.StatisticsAvailable,
            _message);
    }

    private async Task FinishAsync(Snapshot snapshot, string reason)
    {
        FrameStatisticsSummary summary;
        try
        {
            var statistics = _screen.FrameStatistics;
            summary = await Task.Run(statistics.Summarize);
        }
        catch (Exception exception)
        {
            ResultReady?.Invoke(this, Summary([$"The result could not be worked out ({exception.GetType().Name})."]));
            return;
        }

        var run = string.Create(CultureInfo.InvariantCulture, $"Run: {snapshot.Seconds:0.0} s");
        if (snapshot.StatisticsAvailable)
        {
            // Pauses are not measured, so a run that was in the background shows the difference.
            run += string.Create(CultureInfo.InvariantCulture, $", frames measured over {summary.MeasuredSeconds:0.0} s");
        }

        List<string> results = [$"Overlay gate result ({reason})", run];
        if (snapshot.Message is not null)
        {
            results.Add($"Pattern: {snapshot.Message}");
        }

        if (snapshot.StatisticsAvailable)
        {
            results.Add(string.Create(CultureInfo.InvariantCulture, $"Frames: {summary.Frames:N0}, skipped {summary.Skipped:N0}"));
            results.Add($"Median from presented times: {Fps(summary.MedianFramesPerSecond)} fps");
            results.Add($"1% low from presented times: {(summary.OnePercentLowFramesPerSecond is { } low ? Fps(low) : "n/a")} fps");
        }
        else
        {
            results.Add("Frames: no presented times on this device");
        }

        results.AddRange(
        [
            string.Create(CultureInfo.InvariantCulture, $"Display maximum rate: {(snapshot.DisplayMaximum > 0 ? snapshot.DisplayMaximum + " Hz" : "unknown")}"),
            $"Low Power Mode: {(snapshot.LowPowerMode ? "on" : "off")}",
            string.Create(CultureInfo.InvariantCulture, $"Touches: began {snapshot.Began}, ended {snapshot.Ended}, cancelled {snapshot.Cancelled}, swallowed {snapshot.Swallowed}, lost {snapshot.Lost}, open {snapshot.Open}"),
            "Drag rate, game view: " + snapshot.GameViewDrags,
            "Drag rate, overlay: " + snapshot.OverlayDrags,
            "Avalonia pointer moves: " + snapshot.PointerMoves,
            "Avalonia animation frames: " + snapshot.AnimationFrames,
            "Root Background: " + snapshot.Background,
            "Root TransparencyBackgroundFallback: " + snapshot.Fallback,
        ]);
        ResultReady?.Invoke(this, Summary(results));
    }

    private string Summary(IEnumerable<string> results) =>
        GateSummary.Compose("Transparent overlay", _diagnostics.Build, _diagnostics.Device, results, _metrics, _redactor);

    private sealed record Snapshot(
        double Seconds,
        long Began,
        long Ended,
        long Cancelled,
        long Swallowed,
        long Lost,
        int Open,
        string GameViewDrags,
        string OverlayDrags,
        string PointerMoves,
        string AnimationFrames,
        string Background,
        string Fallback,
        long DisplayMaximum,
        bool LowPowerMode,
        bool StatisticsAvailable,
        string? Message);
}
