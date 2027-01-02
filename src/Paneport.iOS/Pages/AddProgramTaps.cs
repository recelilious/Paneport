// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The delegate of the sheet's list: what a tap on a row does.
internal sealed class AddProgramTaps(
    ImportViewModel model, UICollectionViewDiffableDataSource<NSString, NSString> source)
    : UICollectionViewDelegate
{
    public override bool ShouldHighlightItem(UICollectionView collectionView, NSIndexPath indexPath) =>
        ItemAt(indexPath) is AddProgramContents.PickItem or AddProgramContents.ReceiveItem
            or AddProgramContents.AnotherItem or AddProgramContents.CancelItem
        || ItemAt(indexPath).StartsWith(AddProgramContents.FolderPrefix, StringComparison.Ordinal)
        || ItemAt(indexPath).StartsWith(AddProgramContents.ZipPrefix, StringComparison.Ordinal)
        || ItemAt(indexPath).StartsWith(AddProgramContents.ProgramPrefix, StringComparison.Ordinal);

    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        collectionView.DeselectItem(indexPath, true);
        var item = ItemAt(indexPath);
        if (item is AddProgramContents.PickItem or AddProgramContents.AnotherItem)
        {
            model.PickCommand.Run();
        }
        else if (item == AddProgramContents.ReceiveItem)
        {
            model.ReceiveCommand.Run();
        }
        else if (model.Zips.FirstOrDefault(zip => AddProgramContents.ZipPrefix + zip.Name == item) is { } zip)
        {
            model.UnzipCommand.Run(zip);
        }
        else if (item == AddProgramContents.CancelItem)
        {
            model.ImportCancelCommand.Run();
        }
        else if (item.StartsWith(AddProgramContents.ProgramPrefix, StringComparison.Ordinal))
        {
            model.SelectedProgram = item[AddProgramContents.ProgramPrefix.Length..];
        }
        else if (model.Folders.FirstOrDefault(folder => AddProgramContents.FolderPrefix + folder.Path == item)
            is { } chosen && model.ChooseCommand.CanExecute(chosen))
        {
            model.ChooseCommand.Execute(chosen);
        }
    }

    private string ItemAt(NSIndexPath indexPath) =>
        source.GetItemIdentifier(indexPath)?.ToString() ?? string.Empty;
}
