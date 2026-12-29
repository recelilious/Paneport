// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Paneport.Core.Library;

namespace Paneport.Core.Controls;

/// <summary>
/// The names by which a title's settings name a control preset (C-0008 section 2): a preset that the app ships has a
/// name of its own, and one of the user's own has an id. Both have the form of a slug.
/// </summary>
public static class ControlPresetNames
{
    /// <summary>What every id of the user's own presets begins with, and no name of a shipped one.</summary>
    public const string OwnPrefix = "own-";

    /// <summary>Checks the form of a name or an id, not whether there is a preset of it.</summary>
    /// <param name="name">The text to check.</param>
    /// <returns>Whether it has the form: that of <see cref="TitleId.IsValidSlug"/>.</returns>
    public static bool IsName([NotNullWhen(true)] string? name) => TitleId.IsValidSlug(name);

    /// <summary>Tells an id of the user's own presets from the name of a shipped one.</summary>
    /// <param name="name">The name or id.</param>
    /// <returns>Whether it is an id.</returns>
    public static bool IsOwn([NotNullWhen(true)] string? name) =>
        IsName(name) && name.StartsWith(OwnPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Makes an id for a new preset. The ids in ordinal order are the presets in the order in which they were made.
    /// </summary>
    /// <returns>The id.</returns>
    public static string NewOwn() => OwnPrefix + Guid.CreateVersion7().ToString("N");
}
