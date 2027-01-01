// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Input;

namespace Paneport.Core.Settings;

/// <summary>
/// The app settings that the settings store keeps. <c>docs/design/app-shell.md</c> lists every
/// setting.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Gets the settings that apply until the user changes one.</summary>
    // The locale here is not the language of a program whose user chose none: that one follows the phone
    // (CompatDatabase.AutomaticLocale), and this one stands where the phone's is not offered.
    public static AppSettings Default { get; } = new() { Locale = "en-US" };

    /// <summary>
    /// Gets the locale that game sessions hand to Wine, as a BCP 47 language tag such as
    /// <c>en-US</c> (C-0005 section 2).
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty.</exception>
    public required string Locale
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value;
        }
    }

    /// <summary>Gets how touches on the game view become mouse input (docs/design/input.md section 9).</summary>
    public TouchMouseMode TouchMouseMode { get; init; } = TouchMouseMode.Direct;

    /// <summary>
    /// Gets which frame rate cap applies in each thermal state of the device (docs/design/memory.md
    /// section 4).
    /// </summary>
    public HeatPreset HeatPreset { get; init; } = HeatPreset.Balanced;

    /// <summary>Gets how the shelf shows its titles.</summary>
    public ShelfView ShelfView { get; init; } = ShelfView.List;

    /// <summary>Gets which titles the shelf shows, by where they come from.</summary>
    public ShelfSource ShelfSource { get; init; } = ShelfSource.All;

    /// <summary>Gets whether the shelf and the search list tools and soundtracks too.</summary>
    public bool ShelfShowsTools { get; init; }

    /// <summary>Gets whether downloads wait for Wi-Fi while the phone uses its cellular data.</summary>
    public bool DownloadsOnWifiOnly { get; init; } = true;

    /// <summary>Gets whether the developer mode is on.</summary>
    public bool DeveloperMode { get; init; }

    /// <summary>Gets whether the preparation before a game (JIT) has worked once on this phone.</summary>
    public bool PreparationWorked { get; init; }

    /// <summary>
    /// Gets whether the player has been told once where the switch is that lets touches on the game be the mouse.
    /// </summary>
    public bool TouchMouseExplained { get; init; }

    /// <summary>The least that the keys of the app's keyboard can let through, in percent of their strength.</summary>
    public const int MinKeyboardOpacity = 20;

    /// <summary>The most, at which they let nothing through.</summary>
    public const int MaxKeyboardOpacity = 100;

    /// <summary>Gets whether the app's keyboard stands at the top of the screen.</summary>
    public bool KeyboardAtTheTop { get; init; }

    /// <summary>Gets how strongly the app's keyboard is drawn, in percent.</summary>
    public int KeyboardOpacity { get; init; } = 85;

    /// <summary>Gets how far the first start is.</summary>
    public FirstStartProgress FirstStart { get; init; }

    /// <summary>
    /// Gets whether each title that was here before a start noted its Windows files has its note
    /// (docs/design/compat-db.md section 4).
    /// </summary>
    public bool PrefixesNoted { get; init; }

    /// <summary>Gets the two points of the preset Custom, which only that preset uses.</summary>
    /// <exception cref="ArgumentException">The points are not valid.</exception>
    public HeatPoints CustomHeatPoints
    {
        get;
        init
        {
            if (!value.IsValid)
            {
                throw new ArgumentException("The points are from 24 to 120, the high one not above the normal one.", nameof(value));
            }

            field = value;
        }
    } = HeatPoints.Default;
}
