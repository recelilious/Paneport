// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What the list of a folder holds. UIKit keeps the functions that it is given here, so they reach this object and
// never the page, which they would otherwise keep alive.
internal sealed class FolderContents
{
    private const string Cell = "entry";
    private const string Footer = "footer";
    private const string Section = "entries";

    private readonly Dictionary<string, FileEntryViewModel> _entries = new(StringComparer.Ordinal);

    public IReadOnlyList<FileEntryViewModel> Entries { get; private set; } = [];

    public string Note { get; set; } = string.Empty;

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(FileEntryCell), Cell);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, Footer);
    }

    public NSDiffableDataSourceSnapshot<NSString, NSString> Take(IReadOnlyList<FileEntryViewModel> entries)
    {
        Entries = entries;
        foreach (var entry in entries)
        {
            _entries[entry.Name] = entry;
        }

        var snapshot = new NSDiffableDataSourceSnapshot<NSString, NSString>();
        using var section = new NSString(Section);
        snapshot.AppendSections([section]);
        snapshot.AppendItems([.. entries.Select(entry => new NSString(entry.Name))], section);
        return snapshot;
    }

    // For once UIKit has the snapshot.
    public void ForgetGone()
    {
        var there = Entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var name in _entries.Keys.Where(name => !there.Contains(name)).ToList())
        {
            _entries.Remove(name);
        }
    }

    public FileEntryViewModel? At(NSIndexPath path) => path.Row < Entries.Count ? Entries[(int)path.Row] : null;

    public UICollectionViewCell CreateCell(UICollectionView collection, NSIndexPath indexPath, NSObject identifier)
    {
        var cell = (FileEntryCell)collection.DequeueReusableCell(Cell, indexPath);
        cell.Show(_entries[identifier.ToString()!]);
        return cell;
    }

    public UICollectionReusableView CreateSupplement(UICollectionView collection, string kind, NSIndexPath indexPath)
    {
        using var key = new NSString(kind);
        var view = (UICollectionViewListCell)collection.DequeueReusableSupplementaryView(key, Footer, indexPath);
        Draw(view);
        return view;
    }

    public void Draw(UICollectionViewListCell footer)
    {
        var content = UIListContentConfiguration.FooterConfiguration;
        content.Text = Note;
        footer.ContentConfiguration = content;
    }

    public NSCollectionLayoutSection CreateSection(nint index, INSCollectionLayoutEnvironment environment)
    {
        var list = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            FooterMode = Note.Length > 0
                ? UICollectionLayoutListFooterMode.Supplementary
                : UICollectionLayoutListFooterMode.None,
            // UIKit draws this color over the whole list, also over what an empty folder says behind the rows.
            BackgroundColor = UIColor.Clear,
        };
        var section = NSCollectionLayoutSection.GetSection(list, environment);
        var insets = section.ContentInsets;
        section.ContentInsets = new NSDirectionalEdgeInsets(16, insets.Leading, insets.Bottom, insets.Trailing);
        return section;
    }
}
