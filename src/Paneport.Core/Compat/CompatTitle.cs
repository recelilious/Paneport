// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>
/// What the compatibility database knows about a title: each layer's file and the settings they
/// give together.
/// </summary>
/// <param name="Bundled">What reading the bundled entry gave.</param>
/// <param name="Device">What reading the device entry gave.</param>
/// <param name="Effective">
/// The settings the title runs with, from the layers that were loaded. A rejected file adds none of
/// its values, and the caller reports its problems.
/// </param>
public sealed record CompatTitle(TitleEntryResult Bundled, TitleEntryResult Device, EffectiveTitleSettings Effective)
{
    /// <summary>Gets the user's defaults that <see cref="Effective"/> was merged with.</summary>
    public UserDefaults Defaults { get; init; } = UserDefaults.Empty;

    // What the phone worked out of a Steam title's facts, or null where there are none that count.
    internal SteamFactsLayer? SteamFacts { get; init; }

    // The program that a Steam title starts by itself, or null: the bundled entry's, else the one that
    // Steam names, which is there only without a bundled entry.
    internal string? OwnProgram => Bundled.Entry?.Executable?.Path ?? SteamFacts?.Program?.Path;
}
