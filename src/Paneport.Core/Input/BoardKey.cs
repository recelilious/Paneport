// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// A key of the app's own keyboard: what stands on it, and its place in units, in which a letter key is one wide and one
/// high.
/// </summary>
/// <param name="Word">What stands on it.</param>
/// <param name="X">Its left edge.</param>
/// <param name="Y">Its upper edge.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
public sealed record BoardKey(string Word, double X, double Y, double Width, double Height)
{
    /// <summary>Gets the sign that Shift makes, which stands small in the corner, or an empty text.</summary>
    public string Above { get; init; } = string.Empty;

    /// <summary>Gets what a screen reader calls it.</summary>
    public string Name { get; init; } = Word;

    /// <summary>
    /// Gets the usages on the HID page 7: one key, or those of a combination in the order in which they go down.
    /// </summary>
    public IReadOnlyList<int> Usages { get; init; } = [];

    /// <summary>Gets whether it presses more than one key.</summary>
    public bool IsCombination => Usages.Count > 1;

    /// <summary>Gets whether it is a Shift, Ctrl, Alt or Windows key.</summary>
    public bool IsModifier => Usages is [>= 0xe0 and <= 0xe7];
}
