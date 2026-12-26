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
    // Only the row that takes the own values away is tapped as a whole.
    protected override bool CanTap(NSIndexPath indexPath) =>
        source.GetItemIdentifier(indexPath)?.ToString() == TitlePageContents.ResetItem;

    protected override void Tap(NSIndexPath indexPath) => model.Settings?.ResetCommand.Run();
}
