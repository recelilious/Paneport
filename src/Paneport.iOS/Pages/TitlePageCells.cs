// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The taps on the title's page.
internal sealed class TitlePageCells(
    TitlePageViewModel model, UICollectionViewDiffableDataSource<NSString, NSString> source)
    : FollowingCells
{
    // Only these two rows are tapped as a whole: the one that opens the advanced settings, and the one that takes
    // the own values away.
    protected override bool CanTap(NSIndexPath indexPath) =>
        ItemAt(indexPath) is TitlePageContents.AdvancedItem or TitlePageContents.ResetItem;

    protected override void Tap(NSIndexPath indexPath)
    {
        var command = ItemAt(indexPath) == TitlePageContents.AdvancedItem
            ? model.Settings?.Advanced.Command
            : model.Settings?.ResetCommand;
        command?.Run();
    }

    private string? ItemAt(NSIndexPath indexPath) => source.GetItemIdentifier(indexPath)?.ToString();
}
