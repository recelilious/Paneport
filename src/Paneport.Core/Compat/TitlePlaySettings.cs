// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Settings;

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
    private readonly ControlPresetStore? _presets;
    private readonly ISettingsStore? _settings;
    private Task _last = Task.CompletedTask;

    /// <summary>Creates it.</summary>
    /// <param name="compat">The compatibility database.</param>
    /// <param name="log">The log.</param>
    /// <param name="presets">The user's own control presets, or null where none are kept.</param>
    /// <param name="settings">The app's settings, or null where nothing notes what the player was told.</param>
    public TitlePlaySettings(
        CompatDatabase compat, ILog log, ControlPresetStore? presets = null, ISettingsStore? settings = null)
    {
        ArgumentNullException.ThrowIfNull(compat);
        ArgumentNullException.ThrowIfNull(log);
        _compat = compat;
        _log = log;
        _presets = presets;
        _settings = settings;
    }

    // The presets as the menu in a game lists them, or null where none are kept.
    internal ControlPresetLibrary? Library => _presets is null ? null : new ControlPresetLibrary(this, _presets);

    internal CompatDatabase Compat => _compat;

    internal ILog Log => _log;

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

    /// <summary>Keeps whether a touch on the picture is the mouse beside a preset that sends gamepad input alone.</summary>
    /// <param name="id">The title.</param>
    /// <param name="kind">The kind of preset.</param>
    /// <param name="on">Whether it is.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> KeepTouchMouseAsync(TitleId id, ControlPresetKind kind, bool on)
    {
        ArgumentNullException.ThrowIfNull(id);
        return AfterTheLast(() => ChangeEntryAsync(id, (title, entry) =>
        {
            var without = title.Defaults.ControlPresets?.Of(kind)?.TouchMouse
                ?? title.Bundled.Entry?.ControlPresets?.Of(kind)?.TouchMouse
                ?? EffectiveControlPresets.Default.Of(kind).TouchMouse;
            return OwnEntry.WithControlPreset(
                entry, kind, choice => choice with { TouchMouse = without == on ? null : on });
        }));
    }

    /// <summary>
    /// Keeps a changed control preset for a title. A preset of the user's own that belongs to the title takes the new
    /// content; anything else stays as it is, and a new preset of this title alone is made.
    /// </summary>
    /// <param name="id">The title.</param>
    /// <param name="used">The preset that was in use.</param>
    /// <param name="changed">It as it is now.</param>
    /// <returns>The preset that is in use now, or null when it was not kept.</returns>
    public Task<UsedControlPreset?> KeepPresetAsync(TitleId id, UsedControlPreset used, ControlPreset changed)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(used);
        ArgumentNullException.ThrowIfNull(changed);
        return AfterTheLast(() => SavePresetAsync(id, used, changed));
    }

    // Keeps a changed preset that all titles share in its own file, so that the change counts for each title that
    // uses it. What the title names stays.
    internal Task<UsedControlPreset?> KeepSharedAsync(TitleId id, UsedControlPreset used, ControlPreset changed) =>
        AfterTheLast(() => SaveSharedAsync(id, used, changed));

    // A change of a title's own settings, in its order among those of this object.
    internal Task<bool> ChangeAsync(TitleId id, Func<CompatTitle, TitleEntry, TitleEntry> change) =>
        AfterTheLast(() => ChangeEntryAsync(id, change));

    /// <summary>Keeps where the app's keyboard stands and how strongly it is drawn, for every title.</summary>
    /// <param name="atTheTop">Whether it stands at the top.</param>
    /// <param name="opacity">Its strength in percent.</param>
    /// <returns>A task that completes once it is kept, or could not be.</returns>
    public Task KeepKeyboardAsync(bool atTheTop, int opacity) => NoteAsync(
        saved => saved with { KeyboardAtTheTop = atTheTop, KeyboardOpacity = opacity });

    /// <summary>Notes that the player has been told where the switch of the touch mouse is.</summary>
    /// <returns>A task that completes once it is noted, or could not be.</returns>
    public Task NoteTouchMouseExplainedAsync() => NoteAsync(saved => saved with { TouchMouseExplained = true });

    // A change of the app's own settings. It does not fail.
    private Task<bool> NoteAsync(Func<AppSettings, AppSettings> change) => AfterTheLast(async () =>
    {
        try
        {
            if (_settings is not null)
            {
                await _settings.UpdateAsync(change, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            LogFailure(exception);
        }

        return true;
    });

    // The change gets the title's own settings, and those that it would have without them.
    private Task<bool> KeepAsync(TitleId id, Func<PlaySettings, PlaySettings, PlaySettings> change)
    {
        ArgumentNullException.ThrowIfNull(id);
        return AfterTheLast(() => ChangeEntryAsync(id, (title, entry) =>
        {
            var user = title.Defaults.Play;
            var reviewed = title.Bundled.Entry?.Play;
            var others = new PlaySettings { Controls = user?.Controls ?? reviewed?.Controls };
            return OwnEntry.WithPlay(entry, own => change(own, others));
        }));
    }

    // One follows another, so that the newest one is what stays. The work does not fail.
    private Task<T> AfterTheLast<T>(Func<Task<T>> work)
    {
        var next = followAsync(_last);
        _last = next;
        return next;

        async Task<T> followAsync(Task before)
        {
            await before;
            return await work();
        }
    }

    private async Task<bool> ChangeEntryAsync(TitleId id, Func<CompatTitle, TitleEntry, TitleEntry> change)
    {
        try
        {
            var title = await _compat.LoadAsync(id, CancellationToken.None);
            return CanBeWritten(title) && await WriteEntryAsync(id, title, entry => change(title, entry));
        }
        catch (Exception exception)
        {
            LogFailure(exception);
            return false;
        }
    }

    private async Task<UsedControlPreset?> SavePresetAsync(TitleId id, UsedControlPreset used, ControlPreset changed)
    {
        if (_presets is null)
        {
            return null;
        }

        try
        {
            // Before the preset's file, so that nothing at all is written for a title whose own file cannot be read.
            var title = await _compat.LoadAsync(id, CancellationToken.None);
            if (!CanBeWritten(title))
            {
                return null;
            }

            var own = await _presets.FindAsync(used.Name, id, CancellationToken.None);
            // A game renames nothing, and a copy that got a number keeps it.
            var kept = own?.Title is not null
                ? new OwnPreset(own.Id, id, changed with { Name = own.Preset.Name })
                : new OwnPreset(
                    ControlPresetNames.NewOwn(),
                    id,
                    changed with
                    {
                        // A copy that a change in a game makes always gets a number.
                        Name = await _presets.FreeNameAsync(id, changed.Name, numbered: true, CancellationToken.None),
                    });
            await _presets.SaveAsync(kept, CancellationToken.None);
            var written = false;
            try
            {
                written = await WriteEntryAsync(id, title, entry => OwnEntry.WithControlPreset(
                    entry, changed.Kind, choice => choice with { Preset = kept.Id }));
            }
            finally
            {
                // Nothing names a new one then, and each further change would leave one more behind.
                if (!written && own?.Title is null)
                {
                    await _presets.DeleteAsync(kept.Id, id, CancellationToken.None);
                }
            }

            return written ? used with { Name = kept.Id, Preset = kept.Preset } : null;
        }
        catch (Exception exception)
        {
            LogFailure(exception);
            return null;
        }
    }

    private async Task<UsedControlPreset?> SaveSharedAsync(TitleId id, UsedControlPreset used, ControlPreset changed)
    {
        if (_presets is null)
        {
            return null;
        }

        try
        {
            if (!CanBeWritten(await _compat.LoadAsync(id, CancellationToken.None))
                || await _presets.FindAsync(used.Name, id, CancellationToken.None) is not { Title: null } shared)
            {
                return null;
            }

            var kept = changed with { Name = shared.Preset.Name };
            await _presets.SaveAsync(shared with { Preset = kept }, CancellationToken.None);
            return used with { Preset = kept };
        }
        catch (Exception exception)
        {
            LogFailure(exception);
            return null;
        }
    }

    // A file that this build cannot read stays as it is: a change would lose what it holds (compat-db.md section 6).
    internal bool CanBeWritten(CompatTitle title)
    {
        if (title.Device.Status != TitleEntryStatus.Rejected)
        {
            return true;
        }

        _log.Write(
            LogLevel.Warning, nameof(TitlePlaySettings), "A setting was not kept: the title's file cannot be read.");
        return false;
    }

    private async Task<bool> WriteEntryAsync(TitleId id, CompatTitle title, Func<TitleEntry, TitleEntry> change) =>
        await _compat.Device.UpdateAsync(
            id,
            stored => OwnEntry.For(id, stored, title.Bundled.Entry?.Id.Slug) is { } entry ? change(entry) : null,
            CancellationToken.None) is not null;

    // Only the exception type is logged; its message can hold a local path.
    private void LogFailure(Exception exception) => _log.Write(
        LogLevel.Warning,
        nameof(TitlePlaySettings),
        $"Keeping a setting of a title failed with {exception.GetType().Name}.");
}
