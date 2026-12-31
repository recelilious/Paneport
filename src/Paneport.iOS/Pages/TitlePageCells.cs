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
    // Only these rows are tapped as a whole: the card and the row that open a page, and the one that takes the own
    // values away.
    protected override bool CanTap(NSIndexPath indexPath) => ItemAt(indexPath)
        is TitlePageContents.PresetsItem or TitlePageContents.AdvancedItem or TitlePageContents.ResetItem;

    protected override void Tap(NSIndexPath indexPath)
    {
        var command = ItemAt(indexPath) switch
        {
            TitlePageContents.PresetsItem => model.Settings?.Presets?.Open,
            TitlePageContents.AdvancedItem => model.Settings?.Advanced.Command,
            _ => model.Settings?.ResetCommand,
        };
        command?.Run();
    }

    private string? ItemAt(NSIndexPath indexPath) => source.GetItemIdentifier(indexPath)?.ToString();
}
