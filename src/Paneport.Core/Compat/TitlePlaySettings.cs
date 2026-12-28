// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Compat;

/// <summary>
/// Keeps what the menu in a game changes as an own setting of that title (C-0008 section 5), so that its next
/// start has it too.
/// </summary>
/// <remarks>
/// A value that the title would have without one of its own takes its own away, so that a switch that was turned
/// off and on again leaves nothing behind.
/// </remarks>
public sealed class TitlePlaySettings
{
    private readonly CompatDatabase _compat;
    private readonly ILog _log;
    private Task _last = Task.CompletedTask;

    /// <summary>Creates it.</summary>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="log">The log.</param>
    public TitlePlaySettings(CompatDatabase compat, ILog log)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _log = log;
    }

    /// <summary>Tells whether the on-screen controls show with a choice, while no controller is connected.</summary>
    /// <param name="controls">The choice, or null for the app's own.</param>
    /// <returns>Whether they show.</returns>
    public static bool ShowsOnScreenControls(ControlsMode? controls) =>
        controls is not (ControlsMode.Controller or ControlsMode.TouchOnly);

    /// <summary>Keeps whether the on-screen controls show.</summary>
    /// <param name="id">The title.</param>
    /// <param name="shown">Whether they show.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> KeepControlsAsync(TitleId id, bool shown) => KeepAsync(id, (own, others) => own with
    {
        Controls = ShowsOnScreenControls(others.Controls) == shown ? null
            : shown ? ControlsMode.Auto
            : ControlsMode.TouchOnly,
    });

    /// <summary>Keeps how touches on the game become mouse input.</summary>
    /// <param name="id">The title.</param>
    /// <param name="mode">The mode.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> KeepTouchAsync(TitleId id, TouchMouseMode mode) => KeepAsync(id, (own, others) => own with
    {
        Touch = (others.Touch ?? TouchMouseMode.Direct) == mode ? null : mode,
    });

    // One follows another, so that the newest one is what stays. The change gets the title's own settings, and
    // those that it would have without them.
    private Task<bool> KeepAsync(TitleId id, Func<PlaySettings, PlaySettings, PlaySettings> change)
    {
        ArgumentNullException.ThrowIfNull(id);
        var kept = KeepAfterAsync(_last, id, change);
        _last = kept;
        return kept;
    }

    private async Task<bool> KeepAfterAsync(
        Task before, TitleId id, Func<PlaySettings, PlaySettings, PlaySettings> change)
    {
        await before;
        try
        {
            var title = await _compat.LoadAsync(id, CancellationToken.None);
            if (title.Device.Status == TitleEntryStatus.Rejected)
            {
                // A file that this build cannot read stays as it is: a change would lose what it holds
                // (compat-db.md section 6).
                _log.Write(
                    LogLevel.Warning, nameof(TitlePlaySettings), "A setting was not kept: the title's file cannot be read.");
                return false;
            }

            var user = title.Defaults.Play;
            var reviewed = title.Bundled.Entry?.Play;
            var others = new PlaySettings
            {
                Controls = user?.Controls ?? reviewed?.Controls,
                Touch = user?.Touch ?? reviewed?.Touch,
            };
            var saved = await _compat.Device.UpdateAsync(
                id,
                stored => OwnEntry.For(id, stored, title.Bundled.Entry?.Id.Slug) is { } entry
                    ? OwnEntry.WithPlay(entry, own => change(own, others))
                    : null,
                CancellationToken.None);
            return saved is not null;
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            _log.Write(
                LogLevel.Warning,
                nameof(TitlePlaySettings),
                $"Keeping a setting of a title failed with {exception.GetType().Name}.");
            return false;
        }
    }
}
