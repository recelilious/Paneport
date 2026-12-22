// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;

namespace Paneport.Core.Library;

/// <summary>Keeps the device at work while a game's files are copied.</summary>
public interface ICopyHold
{
    /// <summary>Takes the hold for one copy. Any thread.</summary>
    /// <returns>What releases the hold when it is disposed. Any thread.</returns>
    IDisposable Begin();
}

/// <summary>The time that the system gives an app after the user left it.</summary>
/// <remarks>Everything here is called on the UI thread, and calls back on it.</remarks>
public interface IBackgroundTime
{
    /// <summary>Asks for time, which the app may do while it is still in front.</summary>
    /// <param name="expired">
    /// Called when the time is almost over. The caller ends the time in it, since the system ends an app
    /// that does not.
    /// </param>
    /// <returns>What <see cref="GiveBack"/> takes, or null when the system gives no time.</returns>
    nint? Ask(Action expired);

    /// <summary>Gives the time back.</summary>
    /// <param name="time">What <see cref="Ask"/> returned.</param>
    void GiveBack(nint time);
}

/// <summary>
/// The hold of a copy on a phone (docs/design/session-flow.md section 2.2): the screen stays on, so that
/// the phone does not lock itself, and the copy goes on for the time that the system gives when the user
/// leaves the app or locks the phone. After that time the system suspends the app, and the copy goes on
/// when the user comes back.
/// </summary>
public sealed class CopyHold : ICopyHold
{
    private readonly IUiDispatcher _dispatcher;
    private readonly KeepAwake _awake;
    private readonly IBackgroundTime _time;
    private readonly ILog _log;

    // Both on the UI thread only.
    private int _copies;
    private nint? _asked;

    /// <summary>Creates the hold.</summary>
    /// <param name="dispatcher">Runs the calls of <paramref name="time"/> on the UI thread.</param>
    /// <param name="awake">Keeps the screen on, together with what else needs that.</param>
    /// <param name="time">The system's background time.</param>
    /// <param name="log">The log.</param>
    public CopyHold(IUiDispatcher dispatcher, KeepAwake awake, IBackgroundTime time, ILog log)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(awake);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _dispatcher = dispatcher;
        _awake = awake;
        _time = time;
        _log = log;
    }

    /// <inheritdoc/>
    public IDisposable Begin()
    {
        var awake = _awake.Hold();
        _dispatcher.Post(() =>
        {
            _copies++;
            Ask();
        });
        return new ReleaseOnce(() =>
        {
            awake.Dispose();
            _dispatcher.Post(() =>
            {
                _copies--;
                if (_copies == 0)
                {
                    GiveBack();
                }
            });
        });
    }

    /// <summary>
    /// Asks for time again when a copy still runs and the time of an earlier trip to the background is
    /// used up. The app calls this at each return to the foreground, on the UI thread.
    /// </summary>
    public void EnteredForeground() => Ask();

    private void Ask()
    {
        if (_copies == 0 || _asked is not null)
        {
            return;
        }

        _asked = _time.Ask(OnExpired);
        if (_asked is null)
        {
            _log.Write(LogLevel.Warning, nameof(CopyHold), "The system gives a copy no time in the background.");
        }
    }

    private void OnExpired()
    {
        _log.Write(LogLevel.Information, nameof(CopyHold), "The background time is used up. The copy goes on when the app is back in front.");
        GiveBack();
    }

    private void GiveBack()
    {
        if (_asked is { } asked)
        {
            _asked = null;
            _time.GiveBack(asked);
        }
    }
}
