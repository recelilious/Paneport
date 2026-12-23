// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Logging;

namespace Paneport.Core.Sessions;

/// <summary>
/// Holds the app in landscape for a game, from the preparation of its launch until its screen is gone
/// (docs/design/session-flow.md section 4.1), and waits for the turn, so that the game's monitor gets the
/// size of the turned screen.
/// </summary>
/// <remarks>
/// iOS may turn the screen late or not at all, so the wait has a bound, and the launch then goes on with
/// the size that the screen has. A launch waits twice, when its preparation starts and right before the
/// game screen shows, because the screen can be upright again by then. The hold stays until <see cref="Release"/>, also after a wait that was
/// cancelled or ran out. Main thread.
/// </remarks>
public sealed class LandscapeHold
{
    /// <summary>The longest wait for the turn.</summary>
    public static readonly TimeSpan Bound = TimeSpan.FromSeconds(2);

    // How often the wait looks at the size.
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(50);

    private readonly Action<bool> _setLandscapeOnly;
    private readonly Func<ScreenPixels> _pixels;
    private readonly TimeProvider _time;
    private readonly ILog _log;

    /// <summary>Creates the hold over the calls of the screen.</summary>
    /// <param name="setLandscapeOnly">Allows landscape only and asks for it, or allows every orientation again.</param>
    /// <param name="pixels">Reads the size of the game screen of this moment.</param>
    /// <param name="time">The clock of the wait.</param>
    /// <param name="log">The log.</param>
    public LandscapeHold(Action<bool> setLandscapeOnly, Func<ScreenPixels> pixels, TimeProvider time, ILog log)
    {
        ArgumentNullException.ThrowIfNull(setLandscapeOnly);
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _setLandscapeOnly = setLandscapeOnly;
        _pixels = pixels;
        _time = time;
        _log = log;
    }

    /// <summary>Gets a value indicating whether the app is held in landscape.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>
    /// Asks for landscape and waits until the screen is wider than high, for <see cref="Bound"/> at most. A
    /// call while the app is held asks again, since iOS may have refused before.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait, not the hold.</param>
    /// <returns>
    /// A task that completes once the screen is in landscape, or has no size to wait for, or the time is up.
    /// </returns>
    public async Task HoldAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IsHeld = true;
        _setLandscapeOnly(true);
        var start = _time.GetTimestamp();
        while (_pixels() is { IsKnown: true, IsLandscape: false } pixels)
        {
            if (_time.GetElapsedTime(start) >= Bound)
            {
                _log.Write(
                    LogLevel.Warning,
                    nameof(LandscapeHold),
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The screen did not turn to landscape in {Bound.TotalSeconds:0} s, so the launch goes on at {pixels.Width}x{pixels.Height}."));
                return;
            }

            await Task.Delay(s_step, _time, cancellationToken);
        }
    }

    /// <summary>Allows every orientation again. Does nothing when nothing is held.</summary>
    public void Release()
    {
        if (IsHeld)
        {
            IsHeld = false;
            _setLandscapeOnly(false);
        }
    }
}
