// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>An entry of a menu, or a button of an empty page.</summary>
/// <param name="Text">What it says.</param>
/// <param name="Command">What it does.</param>
/// <param name="IsChecked">Whether a menu marks it as chosen.</param>
/// <param name="Detail">A second, smaller line, or an empty text.</param>
/// <param name="IsDestructive">Whether it deletes something, which a menu shows in red.</param>
public sealed record ShelfMenuItem(
    string Text, ICommand Command, bool IsChecked = false, string Detail = "", bool IsDestructive = false);
