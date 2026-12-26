// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Whether the developer mode is on, and the setting that keeps it.</summary>
public sealed class DeveloperMode
{
    private readonly ISettingsStore _settings;
    private readonly ILog _log;
    private bool _known;

    internal DeveloperMode(ISettingsStore settings, ILog log)
    {
        _settings = settings;
        _log = log;
    }

    /// <summary>Raised when the mode was turned on or off.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets whether the developer mode is on.</summary>
    public bool IsOn { get; private set; }

    // Reads the setting once.
    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_known)
        {
            return;
        }

        try
        {
            var saved = (await _settings.LoadAsync(cancellationToken)).DeveloperMode;

            // A change made while the file was read is the newer one.
            if (!_known)
            {
                Set(saved);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, nameof(DeveloperMode), $"Reading the setting failed with {exception.GetType().Name}.");
        }
    }

    // Counts at once, then saves.
    internal async Task TurnAsync(bool on)
    {
        Set(on);
        try
        {
            await _settings.UpdateAsync(saved => saved with { DeveloperMode = on }, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _log.Write(LogLevel.Warning, nameof(DeveloperMode), $"Saving the setting failed with {exception.GetType().Name}.");
        }
    }

    private void Set(bool on)
    {
        _known = true;
        if (on != IsOn)
        {
            IsOn = on;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
