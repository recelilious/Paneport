// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// What a list of rows holds, and how UIKit gets its sections, cells and headers. UIKit keeps the functions that
// it is given here, so they reach this object and never the page, which they would otherwise keep alive.
internal sealed class ShelfListContents(bool headers)
{
    public const string ListCell = "row";
    public const string TallCell = "tall row";
    public const string CoverCell = "tile";
    public const string Header = "header";
    public const string Footer = "footer";

    private const int ColumnSpacing = 12;

    public IReadOnlyList<ShelfGroup> Groups { get; set; } = [];

    // The rows by the identifiers of the snapshot.
    public Dictionary<string, ShelfRowViewModel> Rows { get; } = [];

    public bool Covers { get; set; }

    // Whether the rows of the list are the tall ones, for the largest texts.
    public bool LargestTexts { get; set; } = Styles.HasLargestTexts;

    // How far the covers stand from the edges of the screen, as the cards of the list do.
    public nfloat Margin { get; set; } = 16;

    // The sentence after the last group, or an empty text.
    public string Trouble { get; set; } = string.Empty;

    // The line above the first group, or null.
    public LastRunViewModel? LastRun { get; set; }

    // What an empty shelf says, below the last group, or null.
    public ShelfEmptyState? Empty { get; set; }

    public UICollectionViewCell CreateCell(UICollectionView collection, NSIndexPath indexPath, NSObject identifier)
    {
        var kind = Covers ? CoverCell : LargestTexts ? TallCell : ListCell;
        var cell = (UICollectionViewCell)collection.DequeueReusableCell(kind, indexPath);
        if (cell is IShelfCell shelf && identifier.ToString() is { } key && Rows.TryGetValue(key, out var row))
        {
            shelf.Binding.Show(row);
        }

        return cell;
    }

    public UICollectionReusableView CreateSupplement(UICollectionView collection, string kind, NSIndexPath indexPath)
    {
        using var key = new NSString(kind);
        if (kind == LastRunView.Kind)
        {
            var line = (LastRunView)collection.DequeueReusableSupplementaryView(key, LastRunView.Kind, indexPath);
            if (LastRun is { } run)
            {
                line.Show(run);
            }

            return line;
        }

        if (kind == EmptyShelfView.Kind)
        {
            var page = (EmptyShelfView)collection.DequeueReusableSupplementaryView(key, EmptyShelfView.Kind, indexPath);
            if (Empty is { } empty)
            {
                page.Show(empty);
            }

            return page;
        }

        var isHeader = kind == UICollectionElementKindSectionKey.Header.ToString();
        var view = (UICollectionViewListCell)collection.DequeueReusableSupplementaryView(
            key, isHeader ? Header : Footer, indexPath);
        var section = (int)indexPath.Section;
        if (!isHeader)
        {
            DrawTrouble(view);
        }
        else if (section < Groups.Count)
        {
            var content = UIListContentConfiguration.HeaderConfiguration;
            content.Text = Groups[section].Title;
            view.ContentConfiguration = WithinTheTiles(content);
        }

        return view;
    }

    public void DrawTrouble(UICollectionViewListCell view)
    {
        var content = UIListContentConfiguration.FooterConfiguration;
        content.Text = Trouble;
        view.ContentConfiguration = WithinTheTiles(content);
    }

    // A header or a footer of the covers lies inside the insets of its section already, so it needs no margins of
    // its own to stand level with the tiles.
    private UIListContentConfiguration WithinTheTiles(UIListContentConfiguration content)
    {
        if (Covers)
        {
            var margins = content.DirectionalLayoutMargins;
            content.AxesPreservingSuperviewLayoutMargins = UIAxis.Neither;
            content.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(margins.Top, 0, margins.Bottom, 0);
        }

        return content;
    }

    public NSCollectionLayoutSection CreateSection(nint index, INSCollectionLayoutEnvironment environment)
    {
        var hasFooter = Trouble.Length > 0 && index == Groups.Count - 1;
        return Covers ? GridSection(hasFooter, environment) : ListSection(hasFooter, environment);
    }

    private NSCollectionLayoutSection ListSection(bool hasFooter, INSCollectionLayoutEnvironment environment)
    {
        var list = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            HeaderMode = headers
                ? UICollectionLayoutListHeaderMode.Supplementary
                : UICollectionLayoutListHeaderMode.None,
            FooterMode = hasFooter
                ? UICollectionLayoutListFooterMode.Supplementary
                : UICollectionLayoutListFooterMode.None,
            BackgroundColor = UIColor.SystemGroupedBackground,
        };
        var section = NSCollectionLayoutSection.GetSection(list, environment);
        if (!headers)
        {
            // A first section without a header would stand too far below the bar.
            var insets = section.ContentInsets;
            section.ContentInsets = new NSDirectionalEdgeInsets(16, insets.Leading, insets.Bottom, insets.Trailing);
        }

        return section;
    }

    // As many columns as fit at the smallest width of a tile, and fewer with the largest texts.
    private NSCollectionLayoutSection GridSection(bool hasFooter, INSCollectionLayoutEnvironment environment)
    {
        var available = (double)(environment.Container.EffectiveContentSize.Width - (2 * Margin));
        var smallest = Styles.HasLargestTexts ? 160 : 104;
        var columns = Math.Max(1, (int)((available + ColumnSpacing) / (smallest + ColumnSpacing)));
        var width = Math.Max(1, Math.Floor((available - (ColumnSpacing * (columns - 1))) / columns));

        var height = NSCollectionLayoutDimension.CreateEstimated(220);
        var item = NSCollectionLayoutItem.Create(
            NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateAbsolute((nfloat)width), height));
        var row = NSCollectionLayoutGroup.CreateHorizontal(
            NSCollectionLayoutSize.Create(NSCollectionLayoutDimension.CreateFractionalWidth(1), height), item);
        row.InterItemSpacing = NSCollectionLayoutSpacing.CreateFixed(ColumnSpacing);
        var section = NSCollectionLayoutSection.Create(row);
        section.InterGroupSpacing = 16;
        section.ContentInsets = new NSDirectionalEdgeInsets(4, Margin, 20, Margin);
        List<NSCollectionLayoutBoundarySupplementaryItem> supplements = [];
        if (headers)
        {
            supplements.Add(Supplement(UICollectionElementKindSectionKey.Header, NSRectAlignment.Top));
        }

        if (hasFooter)
        {
            supplements.Add(Supplement(UICollectionElementKindSectionKey.Footer, NSRectAlignment.Bottom));
        }

        section.BoundarySupplementaryItems = [.. supplements];
        return section;
    }

    // What stands above and below all groups belongs to the whole list, and scrolls with it.
    public UICollectionViewCompositionalLayoutConfiguration CreateConfiguration()
    {
        using var above = new NSString(LastRunView.Kind);
        using var below = new NSString(EmptyShelfView.Kind);
        List<NSCollectionLayoutBoundarySupplementaryItem> supplements = [];
        if (LastRun is not null)
        {
            supplements.Add(Supplement(above, NSRectAlignment.Top));
        }

        if (Empty is not null)
        {
            supplements.Add(Supplement(below, NSRectAlignment.Bottom));
        }

        return new UICollectionViewCompositionalLayoutConfiguration { BoundarySupplementaryItems = [.. supplements] };
    }

    private static NSCollectionLayoutBoundarySupplementaryItem Supplement(NSString kind, NSRectAlignment alignment) =>
        NSCollectionLayoutBoundarySupplementaryItem.Create(
            NSCollectionLayoutSize.Create(
                NSCollectionLayoutDimension.CreateFractionalWidth(1), NSCollectionLayoutDimension.CreateEstimated(40)),
            kind,
            alignment);
}
