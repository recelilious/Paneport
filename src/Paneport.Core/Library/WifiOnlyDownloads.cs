// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Settings;

namespace Paneport.Core.Library;

/// <summary>
/// The player's choice that downloads run on Wi-Fi only, with the setting that keeps it
/// (<c>docs/design/library-and-downloads.md</c> section 12). While it is on and the phone uses its cellular data, the
/// library lets its downloads wait.
/// </summary>
/// <remarks>Members may be called from any thread.</remarks>
public sealed class WifiOnlyDownloads
{
    private readonly ISteamLibrary _library;
    private readonly ISettingsStore _settings;
    private readonly Func<bool> _usesCellularData;
    private readonly ILog _log;
    private readonly Lock _lock = new();
    private bool _isOn = AppSettings.Default.DownloadsOnWifiOnly;
    private bool _known;
    private bool _waits;

    /// <summary>Creates the switch. The library hears nothing before <see cref="LoadAsync"/>.</summary>
    /// <param name="library">The library whose downloads wait.</param>
    /// <param name="settings">The settings that keep the choice.</param>
    /// <param name="usesCellularData">
    /// Says whether the phone uses its cellular data now. It is asked at each call, so that the newest answer counts.
    /// </param>
    /// <param name="log">The log.</param>
    public WifiOnlyDownloads(ISteamLibrary library, ISettingsStore settings, Func<bool> usesCellularData, ILog log)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(usesCellularData);
        ArgumentNullException.ThrowIfNull(log);
        _library = library;
        _settings = settings;
        _usesCellularData = usesCellularData;
        _log = log;
    }

    /// <summary>Gets whether downloads run on Wi-Fi only.</summary>
    public bool IsOn
    {
        get
        {
            lock (_lock)
            {
                return _isOn;
            }
        }
    }

    /// <summary>
    /// Reads the setting, once. It is over before the library starts, so that nothing is fetched over the cellular
    /// network meanwhile.
    /// </summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>A task that completes when the choice counts. Settings that cannot be read leave the default.</returns>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_known)
            {
                return;
            }
        }

        var saved = AppSettings.Default.DownloadsOnWifiOnly;
        try
        {
            saved = (await _settings.LoadAsync(cancellationToken).ConfigureAwait(false)).DownloadsOnWifiOnly;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, nameof(WifiOnlyDownloads), $"Reading the setting failed with {exception.GetType().Name}.");
        }

        lock (_lock)
        {
            // A change made while the file was read is the newer one.
            if (!_known)
            {
                _isOn = saved;
                _known = true;
            }

            TellTheLibrary();
        }
    }

    /// <summary>Turns the switch. It counts at once, also for what downloads now, and is then saved.</summary>
    /// <param name="on">Whether downloads run on Wi-Fi only.</param>
    /// <returns>Whether the choice was saved. It counts until the app ends in any case.</returns>
    public async Task<bool> TurnAsync(bool on)
    {
        lock (_lock)
        {
            _isOn = on;
            _known = true;
            TellTheLibrary();
        }

        try
        {
            await _settings.UpdateAsync(saved => saved with { DownloadsOnWifiOnly = on }, CancellationToken.None)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(WifiOnlyDownloads), $"Saving the setting failed with {exception.GetType().Name}.");
            return false;
        }
    }

    /// <summary>The phone uses its cellular data now, or does not any more.</summary>
    public void NetworkChanged()
    {
        lock (_lock)
        {
            TellTheLibrary();
        }
    }

    // Under the lock, so that the library hears the newest state last.
    private void TellTheLibrary()
    {
        var waits = _isOn && _usesCellularData();
        if (waits == _waits)
        {
            return;
        }

        _waits = waits;
        _log.Write(
            LogLevel.Information,
            nameof(WifiOnlyDownloads),
            waits ? "The phone uses cellular data, so downloads wait for Wi-Fi." : "Downloads wait for Wi-Fi no more.");
        _library.SetWaitsForWifi(waits);
    }
}
