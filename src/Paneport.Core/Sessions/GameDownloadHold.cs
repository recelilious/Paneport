// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Sessions;

/// <summary>
/// Makes the downloads wait while a game runs (<c>docs/design/library-and-downloads.md</c>
/// section 12): the hold is taken when a launch starts to prepare its prefix and released when the
/// launch ends without a session. After a session ended the hold stays until the app is closed,
/// because a process runs one session and the app is to be closed then.
/// </summary>
/// <remarks>
/// Phase changes arrive on the UI thread and may come faster than <see cref="ISteamLibrary.HoldAsync"/>
/// returns. They are handled one after the other, and the end state is that of the last phase.
/// </remarks>
public sealed class GameDownloadHold : IAsyncDisposable
{
    private const string Reason = "Downloads wait while a game runs.";

    private readonly GameSessionController _controller;
    private readonly ISteamLibrary _library;
    private readonly ILog _log;
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private IAsyncDisposable? _hold;
    private Task _pump = Task.CompletedTask;
    private bool _wanted;
    private bool _pumping;
    private bool _disposed;

    /// <summary>Starts to follow a controller.</summary>
    /// <param name="controller">The launch flow.</param>
    /// <param name="library">The library whose downloads are held.</param>
    /// <param name="log">The log.</param>
    public GameDownloadHold(GameSessionController controller, ISteamLibrary library, ILog log)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(log);
        _controller = controller;
        _library = library;
        _log = log;
        _controller.PropertyChanged += OnPropertyChanged;
        Apply(_controller.Phase);
    }

    // Completes when every phase so far has been handled; for the tests.
    internal Task Idle
    {
        get
        {
            lock (_lock)
            {
                return _pump;
            }
        }
    }

    /// <summary>Stops following and gives the hold back.</summary>
    /// <returns>A task that completes when the hold is released.</returns>
    public async ValueTask DisposeAsync()
    {
        Task pump;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _wanted = false;
            pump = _pump;
        }

        _controller.PropertyChanged -= OnPropertyChanged;
        await _stop.CancelAsync().ConfigureAwait(false);
        await pump.ConfigureAwait(false);
        IAsyncDisposable? hold;
        lock (_lock)
        {
            hold = _hold;
            _hold = null;
        }

        await Release(hold).ConfigureAwait(false);
        _stop.Dispose();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GameSessionController.Phase) or null or "")
        {
            Apply(_controller.Phase);
        }
    }

    private void Apply(GameLaunchPhase phase)
    {
        bool? wanted = phase switch
        {
            GameLaunchPhase.Preparing or GameLaunchPhase.Starting or GameLaunchPhase.Launching
                or GameLaunchPhase.Running or GameLaunchPhase.Stopping => true,
            GameLaunchPhase.Idle or GameLaunchPhase.Refused or GameLaunchPhase.NeedsJit or GameLaunchPhase.Failed => false,

            // Checking comes before any hold, and Ended keeps the one it has.
            _ => null,
        };
        if (wanted is not { } value)
        {
            return;
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _wanted = value;
            if (_pumping)
            {
                return;
            }

            _pumping = true;
            _pump = Task.Run(PumpAsync);
        }
    }

    // Brings the hold to the state that the latest phase wants, one step at a time.
    private async Task PumpAsync()
    {
        while (true)
        {
            bool take;
            IAsyncDisposable? release = null;
            lock (_lock)
            {
                var held = _hold is not null;
                if (_wanted == held || _disposed)
                {
                    _pumping = false;
                    return;
                }

                take = _wanted;
                if (!take)
                {
                    release = _hold;
                    _hold = null;
                }
            }

            if (!take)
            {
                await Release(release).ConfigureAwait(false);
                continue;
            }

            IAsyncDisposable taken;
            try
            {
                taken = await _library.HoldAsync(Reason, _stop.Token).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // A disposal that cancels the wait is no failure; the next phase that wants a hold tries again.
                if (!_stop.IsCancellationRequested)
                {
                    _log.Write(LogLevel.Warning, nameof(GameDownloadHold), $"Holding the downloads failed with {exception.GetType().Name}.");
                }

                lock (_lock)
                {
                    _pumping = false;
                }

                return;
            }

            var surplus = false;
            lock (_lock)
            {
                if (_disposed)
                {
                    surplus = true;
                }
                else
                {
                    _hold = taken;
                }
            }

            if (surplus)
            {
                await Release(taken).ConfigureAwait(false);
            }
        }
    }

    private async Task Release(IAsyncDisposable? hold)
    {
        if (hold is null)
        {
            return;
        }

        try
        {
            await hold.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(GameDownloadHold), $"Releasing the downloads failed with {exception.GetType().Name}.");
        }
    }
}
