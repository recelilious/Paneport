// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What a page asks before it goes on. The page takes it away once one of its commands ran.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Text">What the answer brings.</param>
/// <param name="YesText">The button that goes on.</param>
/// <param name="Yes">Goes on.</param>
/// <param name="NoText">The button that changes nothing.</param>
/// <param name="No">Changes nothing.</param>
/// <param name="IsDestructive">Whether the yes deletes something.</param>
public sealed record TitleQuestion(
    string Title, string Text, string YesText, ICommand Yes, string NoText, ICommand No, bool IsDestructive)
{
    /// <summary>Gets a third button, which stands before the yes, or null.</summary>
    public string? OtherText { get; init; }

    /// <summary>Gets what the third button does, or null.</summary>
    public ICommand? Other { get; init; }

    /// <summary>Gets the button that stands above the others and only prepares the answer, or null.</summary>
    public string? FirstText { get; init; }

    /// <summary>Gets what that button does, or null.</summary>
    public ICommand? First { get; init; }
}
