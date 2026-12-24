// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreGraphics;
using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The delegate of a list of rows: taps, the context menu of the covers, and which cells are displayed, so
// that only those follow their rows.
internal sealed class ShelfRowCells(
    ShelfListContents contents, UICollectionViewDiffableDataSource<NSString, NSString> source, bool menus)
    : UICollectionViewDelegate
{
    private readonly HashSet<IShelfCell> _displayed = [];
    private bool _listening;

    public override void ItemSelected(UICollectionView collectionView, NSIndexPath indexPath)
    {
        // A row never stays selected.
        collectionView.DeselectItem(indexPath, true);
        RowAt(indexPath)?.OpenCommand.Run();
    }

    public override void WillDisplayCell(
        UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
    {
        if (cell is IShelfCell shelf)
        {
            _displayed.Add(shelf);
            if (_listening)
            {
                shelf.Binding.Listen();
            }
        }
    }

    public override void CellDisplayingEnded(
        UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
    {
        if (cell is IShelfCell shelf)
        {
            _displayed.Remove(shelf);
            shelf.Binding.Rest();
        }
    }

    public override UIContextMenuConfiguration? GetContextMenuConfiguration(
        UICollectionView collectionView, NSIndexPath[] indexPaths, CGPoint point)
    {
        if (!menus || !contents.Covers || indexPaths is not [var indexPath]
            || RowAt(indexPath) is not { HasAction: true } row)
        {
            return null;
        }

        return UIContextMenuConfiguration.Create(null, null, _ =>
        {
            // A percentage says little as the name of an entry, so the entry says what a screen reader would.
            var text = row.Action == ShelfAction.ShowDownload ? row.ActionLabel : row.ActionText;
            return UIMenu.Create([MenuActions.For(new ShelfMenuItem(text, row.RunCommand))]);
        });
    }

    public void ListenAll()
    {
        _listening = true;
        foreach (var cell in _displayed)
        {
            cell.Binding.Listen();
        }
    }

    public void RestAll()
    {
        _listening = false;
        foreach (var cell in _displayed)
        {
            cell.Binding.Rest();
        }
    }

    // Before every cell is made anew.
    public void Forget()
    {
        foreach (var cell in _displayed)
        {
            cell.Binding.Rest();
        }

        _displayed.Clear();
    }

    // A title that was listed anew has a new row, which its cell takes.
    public void Renew()
    {
        foreach (var cell in _displayed)
        {
            if (cell.Binding.Row is { } old && contents.Rows.TryGetValue(old.Id.ToString(), out var row)
                && !ReferenceEquals(row, old))
            {
                cell.Binding.Show(row);
            }
        }
    }

    public void Redraw()
    {
        foreach (var cell in _displayed)
        {
            cell.Binding.Redraw();
        }
    }

    private ShelfRowViewModel? RowAt(NSIndexPath indexPath) =>
        source.GetItemIdentifier(indexPath) is { } identifier
        && contents.Rows.TryGetValue(identifier.ToString(), out var row)
            ? row
            : null;
}
