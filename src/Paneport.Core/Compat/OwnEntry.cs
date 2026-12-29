// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Controls;
using Paneport.Core.Library;

namespace Paneport.Core.Compat;

// A title's entry in the device layer, which holds the player's own values.
internal static class OwnEntry
{
    // What a change starts from. A Steam title may have no entry of its own yet; one that the user brought in
    // always has, and a missing one is not made up here.
    public static TitleEntry? For(TitleId id, TitleEntry? stored, string? reviewedSlug)
    {
        if (stored is not null || id is not { Source: TitleSource.Steam, SteamAppId: { } appId })
        {
            return stored;
        }

        var slug = reviewedSlug ?? string.Create(CultureInfo.InvariantCulture, $"steam-{appId}");
        return new TitleEntry { Id = new TitleEntryId { SteamAppId = appId, Slug = slug } };
    }

    // The entry with its play settings changed, without the object where none is left.
    public static TitleEntry WithPlay(TitleEntry entry, Func<PlaySettings, PlaySettings> change)
    {
        var play = change(entry.Play ?? new PlaySettings());
        return entry with { Play = play == new PlaySettings() ? null : play };
    }

    // The same for what is chosen for one kind of control presets.
    public static TitleEntry WithControlPreset(
        TitleEntry entry, ControlPresetKind kind, Func<ControlPresetChoice, ControlPresetChoice> change) =>
        entry with { ControlPresets = With(entry.ControlPresets, kind, change) };

    // The control presets of a layer with what is chosen for one kind changed, or null where nothing is left.
    public static ControlPresetSettings? With(
        ControlPresetSettings? settings, ControlPresetKind kind, Func<ControlPresetChoice, ControlPresetChoice> change)
    {
        settings ??= new ControlPresetSettings();
        var changed = change(settings.Of(kind) ?? new ControlPresetChoice());
        var choice = changed == new ControlPresetChoice() ? null : changed;
        settings = kind == ControlPresetKind.Gamepad
            ? settings with { Gamepad = choice }
            : settings with { KeyboardMouse = choice };
        return settings == new ControlPresetSettings() ? null : settings;
    }
}
