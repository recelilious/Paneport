// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;

namespace Paneport.Core.Controls;

/// <summary>The control presets that a title uses: one of each kind, and the kind in use.</summary>
/// <param name="Kind">The kind in use. A real controller works by <paramref name="Gamepad"/> whatever it is.</param>
/// <param name="Gamepad">The preset of the kind <see cref="ControlPresetKind.Gamepad"/>.</param>
/// <param name="KeyboardMouse">The preset of the kind <see cref="ControlPresetKind.KeyboardMouse"/>.</param>
public sealed record TitleControlPresets(
    ControlPresetKind Kind, UsedControlPreset Gamepad, UsedControlPreset KeyboardMouse)
{
    /// <summary>
    /// Gets what a title has when nothing is set: the gamepad's kind and, for each kind, the shipped preset that it
    /// falls back on. It is made at each call, because the words of a preset follow the language of the app.
    /// </summary>
    public static TitleControlPresets Default => new(
        EffectiveControlPresets.Default.Kind,
        FallbackOf(ControlPresetKind.Gamepad, EffectiveControlPresets.Default.Gamepad.TouchMouse),
        FallbackOf(ControlPresetKind.KeyboardMouse, EffectiveControlPresets.Default.KeyboardMouse.TouchMouse));

    /// <summary>Gets the preset of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The preset.</returns>
    public UsedControlPreset Of(ControlPresetKind kind) =>
        kind == ControlPresetKind.Gamepad ? Gamepad : KeyboardMouse;

    /// <summary>Looks up the presets that a title's settings name.</summary>
    /// <param name="title">The title.</param>
    /// <param name="settings">Its merged settings (<see cref="EffectiveTitleSettings.ControlPresets"/>).</param>
    /// <param name="own">The user's own presets.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The presets. There is one for each kind whatever the settings name.</returns>
    public static async Task<TitleControlPresets> FindAsync(
        TitleId title,
        EffectiveControlPresets settings,
        ControlPresetStore own,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(own);
        return new TitleControlPresets(
            settings.Kind,
            await findOfAsync(ControlPresetKind.Gamepad).ConfigureAwait(false),
            await findOfAsync(ControlPresetKind.KeyboardMouse).ConfigureAwait(false));

        // A name counts as not set where its preset is missing, damaged, another title's or of the other kind. The
        // next layer's applies then, and at last a shipped one (C-0008 section 7).
        async Task<UsedControlPreset> findOfAsync(ControlPresetKind kind)
        {
            var setting = settings.Of(kind);
            foreach (var name in setting.Names)
            {
                var preset = ShippedPresets.Find(name)
                    ?? (await own.FindAsync(name, title, cancellationToken).ConfigureAwait(false))?.Preset;
                if (preset?.Kind == kind)
                {
                    return new UsedControlPreset(name, preset, setting.TouchMouse);
                }
            }

            return FallbackOf(kind, setting.TouchMouse);
        }
    }

    private static UsedControlPreset FallbackOf(ControlPresetKind kind, bool touchMouse)
    {
        var name = ShippedPresets.FallbackOf(kind);
        return new UsedControlPreset(name, ShippedPresets.Find(name)!, touchMouse);
    }
}
