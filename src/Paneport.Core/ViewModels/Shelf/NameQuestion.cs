// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What a page asks in an alert with a text field.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Text">What stands in the field.</param>
/// <param name="Selected">How many characters from the start are selected.</param>
/// <param name="OkText">The button that goes on.</param>
/// <param name="Ok">Goes on, with what stands in the field as its parameter.</param>
/// <param name="CancelText">The button that changes nothing.</param>
/// <param name="Cancel">Changes nothing.</param>
public sealed record NameQuestion(
    string Title, string Text, int Selected, string OkText, ICommand Ok, string CancelText, ICommand Cancel)
{
    /// <summary>Gets the greatest length of the name, or 0 where the field has none.</summary>
    public int MaxLength { get; init; }
}
