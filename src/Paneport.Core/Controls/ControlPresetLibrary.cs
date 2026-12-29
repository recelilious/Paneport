// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.Controls;

/// <summary>
/// The control presets as the page of the presets and the menu in a game see them, and what these two change.
/// </summary>
/// <remarks>
/// <para>
/// The place that it works for is a title, or null for the user's defaults, which apply to every title without a
/// choice of its own and name shipped and shared presets only.
/// </para>
/// <para>
/// Nothing here fails: a list that could not be read is null, and a change that could not be written says so. The log
/// names only the type of an exception.
/// </para>
/// </remarks>
public sealed class ControlPresetLibrary
{
    private readonly TitlePlaySettings _kept;
    private readonly CompatDatabase _compat;
    private readonly ControlPresetStore _presets;
    private readonly ILog _log;

    /// <summary>Creates it.</summary>
    /// <param name="compat">The compatibility database, with the store of the user's defaults.</param>
    /// <param name="presets">The user's own control presets.</param>
    /// <param name="log">The log.</param>
    public ControlPresetLibrary(CompatDatabase compat, ControlPresetStore presets, ILog log)
        : this(new TitlePlaySettings(compat, log, presets), presets)
    {
    }

    // The one of a running game, whose writes of a title's settings keep their order with those of its menu.
    internal ControlPresetLibrary(TitlePlaySettings kept, ControlPresetStore presets)
    {
        _kept = kept;
        _compat = kept.Compat;
        _presets = presets;
        _log = kept.Log;
    }

    /// <summary>Reads what a place has.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The presets, or null when they cannot be read.</returns>
    public async Task<ControlPresetList?> ListAsync(TitleId? place, CancellationToken cancellationToken)
    {
        try
        {
            var title = place is null ? null : await _compat.LoadAsync(place, cancellationToken);
            var user = title?.Defaults ?? await _compat.LoadUserDefaultsAsync(cancellationToken);
            var own = place is null ? [] : await _presets.ListAsync(place, cancellationToken);
            var shared = await _presets.ListAsync(null, cancellationToken);
            var naming = shared.Count == 0
                ? []
                : (await _compat.Device.LoadAllAsync(cancellationToken))
                    .Where(file => file.Id is not null)
                    .Select(file => NamesOf(file.Result.Entry?.ControlPresets))
                    .ToList();
            var others = shared.Count == 0 ? [] : await _presets.ListOfOthersAsync(place, cancellationToken);
            var inDefaults = NamesOf(user.ControlPresets);
            List<ListedControlPreset> all =
            [
                .. own.Select(preset => new ListedControlPreset(preset.Id, preset.Preset, ControlPresetOrigin.Title)),
                .. shared.Select(preset => new ListedControlPreset(preset.Id, preset.Preset, ControlPresetOrigin.Shared)
                {
                    Titles = naming.Count(names => names.Contains(preset.Id)),
                    IsInDefaults = inDefaults.Contains(preset.Id),
                }),
                .. ShippedPresets.Names.Select(
                    name => new ListedControlPreset(name, ShippedPresets.Find(name)!, ControlPresetOrigin.Shipped)),
            ];

            var effective = title?.Effective.ControlPresets;
            return new ControlPresetList(
                effective?.Kind ?? user.ControlPresets?.Kind ?? EffectiveControlPresets.Default.Kind,
                groupOf(ControlPresetKind.Gamepad),
                groupOf(ControlPresetKind.KeyboardMouse),
                TitlePlaySettings.ShowsOnScreenControls(
                    title is null ? user.Play?.Controls : title.Effective.Play.Controls))
            {
                NamesOfOthers = others.Select(preset => ControlPresetRules.SeenOf(preset.Preset.Name)).ToHashSet(),
            };

            ControlPresetGroup groupOf(ControlPresetKind kind)
            {
                var chosen = user.ControlPresets?.Of(kind);
                return new(
                    kind,
                    [.. all.Where(preset => preset.Preset.Kind == kind)],
                    effective?.Of(kind).Names ?? (chosen?.Preset is { } name ? [name] : []),
                    effective?.Of(kind).TouchMouse ?? chosen?.TouchMouse
                        ?? EffectiveControlPresets.Default.Of(kind).TouchMouse);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailure("Reading", exception);
            return null;
        }
    }

    /// <summary>Makes a preset the default of its kind.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="name">The preset's name in the settings.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> ChooseAsync(TitleId? place, string name) => ChooseAsync(place, name, use: false);

    /// <summary>Makes a preset the default of its kind, and its kind the one in use.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="name">The preset's name in the settings.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> ChooseAndUseAsync(TitleId? place, string name) => ChooseAsync(place, name, use: true);

    /// <summary>Keeps which kind of presets a place is played with.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> UseKindAsync(TitleId? place, ControlPresetKind kind) => ChangeAsync(
        place,
        title => settings =>
        {
            var changed = (settings ?? new ControlPresetSettings()) with
            {
                Kind = KindWithout(title) == kind ? null : kind,
            };
            return changed == new ControlPresetSettings() ? null : changed;
        });

    /// <summary>Keeps whether a touch on the picture is the mouse beside a preset that sends gamepad input alone.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="kind">The kind of preset.</param>
    /// <param name="on">Whether it is.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> SetTouchMouseAsync(TitleId? place, ControlPresetKind kind, bool on) => place is not null
        ? _kept.KeepTouchMouseAsync(place, kind, on)
        : ChangeAsync(place, _ => settings => OwnEntry.With(
            settings,
            kind,
            choice => choice with
            {
                TouchMouse = EffectiveControlPresets.Default.Of(kind).TouchMouse == on ? null : on,
            }));

    /// <summary>
    /// Adds a copy of a preset, under a name that no preset of the place has: it belongs to the title, and on the
    /// defaults it is shared.
    /// </summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="content">What the new preset holds.</param>
    /// <param name="choose">Whether it becomes the default of its kind.</param>
    /// <returns>Its id, or null when not all was kept.</returns>
    public async Task<string?> AddAsync(TitleId? place, ControlPreset content, bool choose)
    {
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            // Before the preset's file, so that nothing at all is written for a title whose own file cannot be read.
            if (choose && place is not null && !_kept.CanBeWritten(await _compat.LoadAsync(place, CancellationToken.None)))
            {
                return null;
            }

            var name = await _presets.FreeNameAsync(place, content.Name, numbered: false, CancellationToken.None);
            var id = ControlPresetNames.NewOwn();
            await _presets.SaveAsync(new OwnPreset(id, place, content with { Name = name }), CancellationToken.None);
            return !choose || await ChooseAsync(place, id) ? id : null;
        }
        catch (Exception exception)
        {
            LogFailure("Adding", exception);
            return null;
        }
    }

    /// <summary>Gives a preset of the user's own another name. A shipped one keeps its name.</summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="id">The preset's id.</param>
    /// <param name="name">The new name, which no other preset of the place has, and for a shared one none of any title.</param>
    /// <returns>Whether it was kept.</returns>
    public async Task<bool> RenameAsync(TitleId? place, string id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (await ListAsync(place, CancellationToken.None) is not { } list
            || list.Find(id) is not { Origin: not ControlPresetOrigin.Shipped } found
            || !CanBeCalled(found.Preset, name)
            || IsTaken(list, id, name))
        {
            return false;
        }

        return await WriteAsync("Renaming", () => _presets.SaveAsync(
            new OwnPreset(id, OwnerOf(found, place), found.Preset with { Name = name }), CancellationToken.None));
    }

    /// <summary>
    /// Makes a preset of a title one that all titles share, and so list. Where another preset of any title has its
    /// name, it gets a number first.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <param name="id">The preset's id.</param>
    /// <returns>Whether it was kept.</returns>
    public Task<bool> ShareAsync(TitleId title, string id) => WriteAsync("Sharing", async () =>
    {
        if (await _presets.FindAsync(id, title, CancellationToken.None) is { Title: not null } own)
        {
            var name = await _presets.FreeNameAsync(
                null, own.Preset.Name, numbered: false, CancellationToken.None, id);
            if (name != own.Preset.Name)
            {
                await _presets.SaveAsync(own with { Preset = own.Preset with { Name = name } }, CancellationToken.None);
            }
        }

        await _presets.ShareAsync(id, title, CancellationToken.None);
    });

    /// <summary>
    /// Deletes a preset of the user's own. Whatever used it falls back as C-0008 section 7 says, and the place's own
    /// settings forget it.
    /// </summary>
    /// <param name="place">The title, or null for the user's defaults.</param>
    /// <param name="id">The preset's id.</param>
    /// <returns>Whether it was deleted and forgotten.</returns>
    public async Task<bool> DeleteAsync(TitleId? place, string id)
    {
        if (await ListAsync(place, CancellationToken.None) is not { } list
            || list.Find(id) is not { Origin: not ControlPresetOrigin.Shipped } found
            || !await WriteAsync(
                "Deleting", () => _presets.DeleteAsync(id, OwnerOf(found, place), CancellationToken.None)))
        {
            return false;
        }

        try
        {
            // An entry that cannot be read is left alone, and one that does not name it needs no change.
            var named = place is null
                ? (await _compat.LoadUserDefaultsAsync(CancellationToken.None)).ControlPresets
                : (await _compat.Device.LoadAsync(place, CancellationToken.None)).Entry?.ControlPresets;
            return !NamesOf(named).Contains(id) || await ChangeAsync(place, _ => settings =>
            {
                foreach (var kind in Enum.GetValues<ControlPresetKind>())
                {
                    if (settings?.Of(kind)?.Preset == id)
                    {
                        settings = OwnEntry.With(settings, kind, choice => choice with { Preset = null });
                    }
                }

                return settings;
            });
        }
        catch (Exception exception)
        {
            LogFailure("Forgetting", exception);
            return false;
        }
    }

    // Whether a preset can have the name, by the limits of a preset.
    internal static bool CanBeCalled(ControlPreset preset, string name) =>
        ControlPresetRules.BrokenBy(preset with { Name = name }) is null;

    // Whether another preset has the name that stands in a list with this one: with a title's own in that of the title,
    // and with a shared one in that of any title.
    internal static bool IsTaken(ControlPresetList list, string id, string name)
    {
        var seen = ControlPresetRules.SeenOf(name);
        return list.Gamepad.Presets.Concat(list.KeyboardMouse.Presets)
                .Any(preset => preset.Name != id && ControlPresetRules.SeenOf(preset.Preset.Name) == seen)
            || (list.Find(id) is { Origin: ControlPresetOrigin.Shared } && list.NamesOfOthers.Contains(seen));
    }

    // How many places beside a title use a preset that all titles share. Null where the preset is not shared, or
    // where nothing may be written for the title.
    internal async Task<(int Titles, bool Defaults)?> OthersUsingAsync(TitleId title, string id)
    {
        if (await ListAsync(title, CancellationToken.None) is not { } list
            || list.Find(id) is not { Origin: ControlPresetOrigin.Shared } found)
        {
            return null;
        }

        try
        {
            var loaded = await _compat.Device.LoadAsync(title, CancellationToken.None);
            if (loaded.Status == TitleEntryStatus.Rejected)
            {
                return null;
            }

            var own = NamesOf(loaded.Entry?.ControlPresets).Contains(id) ? 1 : 0;
            return (found.Titles - own, found.IsInDefaults);
        }
        catch (Exception exception)
        {
            LogFailure("Reading", exception);
            return null;
        }
    }

    private static TitleId? OwnerOf(ListedControlPreset preset, TitleId? place) =>
        preset.Origin == ControlPresetOrigin.Title ? place : null;

    private static string[] NamesOf(ControlPresetSettings? settings) =>
        [.. new[] { settings?.Gamepad?.Preset, settings?.KeyboardMouse?.Preset }.OfType<string>()];

    // The kind that the place would have without one of its own. The defaults come with no title.
    private static ControlPresetKind KindWithout(CompatTitle? title) =>
        title?.Defaults.ControlPresets?.Kind
        ?? title?.Bundled.Entry?.ControlPresets?.Kind
        ?? EffectiveControlPresets.Default.Kind;

    private async Task<bool> ChooseAsync(TitleId? place, string name, bool use)
    {
        if (await ListAsync(place, CancellationToken.None) is not { } list || list.Find(name) is not { } found)
        {
            return false;
        }

        var kind = found.Preset.Kind;
        return await ChangeAsync(place, title => settings =>
        {
            // What the place would have without a choice of its own takes its own away.
            var without = list.Of(kind).Resolve(
            [
                title?.Defaults.ControlPresets?.Of(kind)?.Preset,
                title?.Bundled.Entry?.ControlPresets?.Of(kind)?.Preset,
            ]);
            var changed = OwnEntry.With(
                settings, kind, choice => choice with { Preset = without.Name == name ? null : name });
            if (!use)
            {
                return changed;
            }

            var used = (changed ?? new ControlPresetSettings()) with
            {
                Kind = KindWithout(title) == kind ? null : kind,
            };
            return used == new ControlPresetSettings() ? null : used;
        });
    }

    // Changes the control presets of the place's own settings. The change gets no title on the defaults.
    private async Task<bool> ChangeAsync(
        TitleId? place, Func<CompatTitle?, Func<ControlPresetSettings?, ControlPresetSettings?>> change)
    {
        if (place is not null)
        {
            return await _kept.ChangeAsync(
                place, (title, entry) => entry with { ControlPresets = change(title)(entry.ControlPresets) });
        }

        if (_compat.UserDefaults is not { } store)
        {
            return false;
        }

        return await WriteAsync("Keeping", () => store.UpdateAsync(
            defaults => defaults with { ControlPresets = change(null)(defaults.ControlPresets) },
            CancellationToken.None));
    }

    private async Task<bool> WriteAsync(string what, Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (Exception exception)
        {
            LogFailure(what, exception);
            return false;
        }
    }

    // Only the exception type is logged; its message can hold a local path.
    private void LogFailure(string what, Exception exception) => _log.Write(
        LogLevel.Warning,
        nameof(ControlPresetLibrary),
        $"{what} control presets failed with {exception.GetType().Name}.");
}
