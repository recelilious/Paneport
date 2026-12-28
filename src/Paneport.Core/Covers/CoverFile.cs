// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.RegularExpressions;

namespace Paneport.Core.Covers;

/// <summary>
/// The name of a cover's file, as Steam's app information gives it: a plain name, or one in a folder that is
/// named by 40 hexadecimal digits. It comes from outside and becomes part of an address and of a file's name, so
/// anything else counts as no name.
/// </summary>
public static partial class CoverFile
{
    /// <summary>Says whether a text is the name of a cover's file.</summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>True for a name that can be used.</returns>
    public static bool IsName(string? text) => text is not null && Name().IsMatch(text);

    [GeneratedRegex(@"\A([0-9a-f]{40}/)?[A-Za-z0-9_]{1,64}\.(jpg|png)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}
