// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using Foundation;
using Paneport.Core.Display;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;

namespace Paneport.IOS;

// Asks iOS to run the screen at 80 Hz while the cap of the game is 80, which no divisor of 120 Hz paces
// evenly (docs/design/display-driver.md section 6). The display link draws nothing: it reads its own
// times, for the log. Everything runs on the main thread, where the monitor raises its event.
internal sealed class GameRateLink : IDisposable
{
    private const int Rate = 80;
    private const string LogSource = nameof(GameRateLink);

    private readonly SessionMonitor _monitor;
    private readonly ILog _log;
    private CADisplayLink? _link;
    private ScreenRateReport? _report;

    public GameRateLink(SessionMonitor monitor, ILog log)
    {
        _monitor = monitor;
        _log = log;
        _monitor.Updated += OnUpdated;
        Follow();
    }

    public void Dispose()
    {
        _monitor.Updated -= OnUpdated;
        Stop();
    }

    private void OnUpdated(object? sender, EventArgs e) => Follow();

    private void Follow()
    {
        if (!_monitor.Asks80Hertz)
        {
            Stop();
        }
        else if (_link is null)
        {
            _report = new ScreenRateReport(Rate);
            _link = CADisplayLink.Create(OnTick);
            _link.PreferredFrameRateRange = CAFrameRateRange.Create(Rate, Rate, Rate);
            _link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        }
    }

    private void OnTick()
    {
        if (_link is { } link && _report?.Tick(link.Timestamp, link.TargetTimestamp) is { } line)
        {
            _log.Write(LogLevel.Information, LogSource, line);
        }
    }

    // Invalidating also lets go of the link's target, which would otherwise keep this object alive.
    private void Stop()
    {
        _link?.Invalidate();
        _link?.Dispose();
        _link = null;
        _report = null;
    }
}
