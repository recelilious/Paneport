// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.Library;

/// <summary>
/// What the app head tells the Steam library and the Steam service about the life of the app: the
/// start at launch, the returns to the foreground and the trips to the background
/// (<c>docs/design/ios-app-head.md</c> section 3, <c>docs/design/steam-service.md</c> section 4).
/// </summary>
/// <remarks>Nothing here blocks the calling thread for long, and a failure is logged by its type.</remarks>
public sealed class SteamAppLifecycle
{
    private const string LogSource = nameof(SteamAppLifecycle);

    private readonly ISteamLibrary? _library;
    private readonly ISteamService _service;
    private readonly Action _foregroundReturned;
    private readonly ILog _log;
    private bool _foregroundSeen;

    /// <summary>Creates the lifecycle.</summary>
    /// <param name="library">The Steam library, or null where there is none.</param>
    /// <param name="service">The Steam service.</param>
    /// <param name="foregroundReturned">What tells the service that the app returned from the background.</param>
    /// <param name="log">The log.</param>
    public SteamAppLifecycle(ISteamLibrary? library, ISteamService service, Action foregroundReturned, ILog log)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(foregroundReturned);
        ArgumentNullException.ThrowIfNull(log);
        _library = library;
        _service = service;
        _foregroundReturned = foregroundReturned;
        _log = log;
    }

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
                    await _library.StartAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    Failed("Starting the Steam library", exception);
                }
            }

            try
            {
                _ = await _service.ResumeAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Failed("Resuming the saved sign-in", exception);
            }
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

    /// <summary>The app entered the background.</summary>
    public void EnteredBackground() =>
        Guard("Telling the library about the background", () => _library?.SetForeground(false));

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
