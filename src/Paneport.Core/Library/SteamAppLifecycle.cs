// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

/// <summary>
/// What the app head tells the Steam library and the Steam service about the life of the app: the
/// start at launch, the returns to the foreground, the trips to the background and the changes of the phone's network
/// (<c>docs/design/ios-app-head.md</c> section 3, <c>docs/design/steam-service.md</c> section 4).
/// </summary>
/// <remarks>Nothing here blocks the calling thread for long, and a failure is logged by its type.</remarks>
public sealed class SteamAppLifecycle
{
    private const string LogSource = nameof(SteamAppLifecycle);

    private readonly ISteamLibrary? _library;
    private readonly ISteamService _service;
    private readonly Action _foregroundReturned;
    private readonly Func<Task>? _beforeStart;
    private readonly ILog _log;
    private readonly TaskCompletionSource<SignInResult?> _resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _networkLock = new();
    private bool _networkChangeWaits;
    private bool _foregroundSeen;

    /// <summary>Creates the lifecycle.</summary>
    /// <param name="library">The Steam library, or null where there is none.</param>
    /// <param name="service">The Steam service.</param>
    /// <param name="foregroundReturned">What tells the service that the app returned from the background.</param>
    /// <param name="log">The log.</param>
    /// <param name="beforeStart">
    /// What has to be over before the library reads its files and goes on with its downloads, such as
    /// <see cref="Files.FileManager.RecoverAsync"/>; null for nothing.
    /// </param>
    public SteamAppLifecycle(
        ISteamLibrary? library, ISteamService service, Action foregroundReturned, ILog log, Func<Task>? beforeStart = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(foregroundReturned);
        ArgumentNullException.ThrowIfNull(log);
        _library = library;
        _service = service;
        _foregroundReturned = foregroundReturned;
        _beforeStart = beforeStart;
        _log = log;
    }

    /// <summary>Gets what tells the service of a change of the phone's network, or null in a head that watches none.</summary>
    public Action? TellOfNetworkChange { get; init; }

    /// <summary>Gets what says whether a game starts or runs, or null where none can. It is called on any thread.</summary>
    public Func<bool>? GameRuns { get; init; }

    /// <summary>
    /// Gets how the resume of the saved sign-in at the start ended, with its time, once it has: null when it
    /// failed with an exception. It does not complete before <see cref="StartAsync"/> runs, and never fails.
    /// </summary>
    public Task<SignInResult?> ResumedAtStart => _resumed.Task;

    /// <summary>
    /// Starts the library and logs on with the saved sign-in, in this order: the library hears first
    /// that the app is in the foreground, then starts on a worker thread, and the saved sign-in
    /// follows it there.
    /// </summary>
    /// <returns>A task that completes when both steps are over; it never fails.</returns>
    public Task StartAsync()
    {
        Guard("Telling the library about the foreground", () => _library?.SetForeground(true));
        return Task.Run(async () =>
        {
            if (_library is not null)
            {
                try
                {
                    if (_beforeStart is { } before)
                    {
                        await before().ConfigureAwait(false);
                    }

                    await _library.StartAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    Failed("Starting the Steam library", exception);
                }
            }

            SignInResult? result = null;
            try
            {
                result = await _service.ResumeAsync(CancellationToken.None).ConfigureAwait(false);
                if (result.Outcome != SignInOutcome.NothingSaved)
                {
                    _log.Write(LogLevel.Information, LogSource, string.Create(
                        CultureInfo.InvariantCulture,
                        $"The saved sign-in at the start ended with {result.Outcome} after {result.Total.TotalSeconds:0.0} s."));
                }
            }
            catch (Exception exception)
            {
                Failed("Resuming the saved sign-in", exception);
            }

            _resumed.TrySetResult(result);
        });
    }

    /// <summary>
    /// The app entered the foreground. The first call is the scene's connection at launch, which is
    /// no return from the background, so only the library hears it. The service hears nothing either
    /// when the downloads' background task kept the app running and the session is logged on: its
    /// connection is alive, and ending it would stop the downloads and read the library again.
    /// </summary>
    public void EnteredForeground()
    {
        var returned = _foregroundSeen;
        _foregroundSeen = true;

        // Read before the library hears of the foreground, where the task may end at any moment.
        var connected = false;
        Guard(
            "Asking the library about the background",
            () => connected = _library is { KeptRunning: true } && _service.Status.State == SteamSessionState.LoggedOn);
        Guard("Telling the library about the foreground", () => _library?.SetForeground(true));
        if (returned && !connected)
        {
            Guard("Telling the service about the return", _foregroundReturned);
        }
    }

    /// <summary>
    /// The phone's network came back or became another one. While a game starts or runs the service does not hear of it,
    /// because a logon reads the library and the covers again, beside the game. One such change counts once the game is
    /// over (<see cref="GameChanged"/>). It may be called on any thread.
    /// </summary>
    public void NetworkChanged() => PassNetworkChangeOn(cameNow: true);

    /// <summary>
    /// A game's launch went on or ended, so what <see cref="GameRuns"/> says may be different now. A change of the
    /// network that waited for the game counts when it is over. It may be called on any thread.
    /// </summary>
    public void GameChanged() => PassNetworkChangeOn(cameNow: false);

    /// <summary>The app entered the background.</summary>
    public void EnteredBackground() =>
        Guard("Telling the library about the background", () => _library?.SetForeground(false));

    private void PassNetworkChangeOn(bool cameNow) => Guard("Telling the service about the network", () =>
    {
        lock (_networkLock)
        {
            _networkChangeWaits |= cameNow;
            if (!_networkChangeWaits || GameRuns?.Invoke() == true)
            {
                return;
            }

            _networkChangeWaits = false;
        }

        TellOfNetworkChange?.Invoke();
    });

    private void Guard(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Failed(what, exception);
        }
    }

    private void Failed(string what, Exception exception) =>
        _log.Write(LogLevel.Warning, LogSource, $"{what} failed with {exception.GetType().Name}.");
}
