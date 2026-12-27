// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The bar at the bottom of a page of the file manager: what is held, or what runs.</summary>
/// <param name="Text">What it says.</param>
/// <param name="CancelText">
/// The button that takes the entries back, or ends the work, or an empty text once nothing can end it.
/// </param>
/// <param name="Cancel">What it does.</param>
/// <param name="PutText">The button that puts the entries here, or an empty text where nothing can be put.</param>
/// <param name="Put">What it does, or null.</param>
public sealed record FileBar(string Text, string CancelText, ICommand Cancel, string PutText, ICommand? Put)
{
    // A running work comes before what is held.
    internal static FileBar? Of(FileDesk desk, ICommand? put)
    {
        if (desk.RunText.Length > 0)
        {
            var cancel = desk.RunCancels ? FileTexts.Cancel : string.Empty;
            return new(desk.RunText, cancel, desk.CancelWorkCommand, string.Empty, null);
        }

        var count = desk.Held.Count;
        return count == 0 ? null : new(
            desk.HeldMoves ? FileTexts.MoveItems(count) : FileTexts.CopyItems(count),
            FileTexts.Cancel,
            desk.ForgetHeldCommand,
            put is null ? string.Empty : FileTexts.PutHere,
            put);
    }
}
