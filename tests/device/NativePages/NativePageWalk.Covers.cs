// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Covers;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk's part on the covers of Steam titles (docs/design/library-and-downloads.md section 17), which come through
// the app's own loader from SampleCovers.
internal sealed partial class NativePageWalk
{
    // While the tiles show. The cells that come back from the other end of the shelf showed other titles before.
    private async Task WorkOnTheCoversAsync()
    {
        await UntilAsync(() => ShelfCoversDiffer(CoverSize.Tile), "The covers of the titles");
        ScrollTo(frame.Shelf.Groups.Count - 1, frame.Shelf.Groups[^1].Rows.Count - 1);
        await UntilAsync(() => ShelfCoversDiffer(CoverSize.Tile), "The covers at the end of the shelf");
        ScrollTo(0, 0);
        await UntilAsync(() => ShelfCoversDiffer(CoverSize.Tile), "The covers at its beginning again");

        // As at a sign-out, after which the list knows no file any more, and at the next sign-in.
        var (start, store) = (steam.State, services.SteamLibrary!.Covers!);
        await store.EmptyAsync();
        steam.Publish(start with { Titles = [.. start.Titles.Select(title => title with { Cover = null })] });
        await UntilAsync(
            () => frame.Shelf.Groups.Any(group => group.Rows.Any(row => row.Cover is not null))
                ? "a title still has a cover"
                : ShelfCoversDiffer(CoverSize.Tile),
            "The plain covers after a sign-out");
        steam.Publish(start);
        await UntilAsync(
            () => RowOf(SampleTitles.FirstAppId)?.Cover is null
                ? "no title has a cover"
                : ShelfCoversDiffer(CoverSize.Tile),
            "The covers after a sign-in");
    }

    private string? ShelfCoversDiffer(CoverSize size) => CoversDiffer(List(), size, path =>
    {
        var row = frame.Shelf.Groups[(int)path.Section].Rows[(int)path.Row];
        return (row.Name, row.Cover, row.CoverInitial, row.Colors);
    });

    private string? DownloadCoversDiffer() => CoversDiffer(ListOf(Page()!.View!)!, CoverSize.Row, path =>
    {
        var row = Downloads().Groups[(int)path.Section].Rows[(int)path.Row];
        return (row.Name, row.Cover, row.CoverInitial, row.Colors);
    });

    // Every row that shows, with the cover of its title.
    private static string? CoversDiffer(
        UICollectionView list,
        CoverSize size,
        Func<NSIndexPath, (string Name, TitleCover? Cover, string Initial, CoverColors Colors)> rowAt)
    {
        var paths = list.IndexPathsForVisibleItems;
        foreach (var path in paths)
        {
            var (name, cover, initial, colors) = rowAt(path);
            if (list.CellForItem(path) is not { } cell)
            {
                return $"{name} has no cell";
            }

            if (CoverDiffers(cell, name, cover, initial, colors, size) is { } difference)
            {
                return difference;
            }
        }

        return paths.Length > 0 ? null : "no row shows";
    }

    private string? TitleCoverDiffers()
    {
        var page = TitlePage();
        return CoverDiffers(
            Page()!.View!, page.Header, page.Cover, page.CoverInitial, page.Colors, CoverSize.Head);
    }

    private string? StripCoverDiffers()
    {
        var strip = frame.Strip;
        return controller.BottomAccessory?.ContentView is not { } view || strip.Colors is not { } colors
            ? "there is no strip"
            : CoverDiffers(view, strip.Name, strip.Cover, strip.CoverInitial, colors, CoverSize.Strip);
    }

    // The title's own cover, or the plain one of a title that has none.
    private static string? CoverDiffers(
        UIView view, string name, TitleCover? cover, string initial, CoverColors colors, CoverSize size)
    {
        var plain = PlainCover.Draw(initial, colors, size);
        var own = cover is not null && SampleCovers.HasAFile(cover);
        var wanted = own ? OwnCover.Find(cover!, size) : plain;
        return wanted is null ? $"the cover of {name} did not come"
            : wanted.Size != plain.Size || wanted.CurrentScale != plain.CurrentScale
                ? $"the cover of {name} is {wanted.Size} at {wanted.CurrentScale}"
            : PicturesIn(view).Any(picture => picture.Handle == wanted.Handle) ? null
            : $"{name} does not show its {(own ? "own" : "plain")} cover";
    }

    // The pictures of the views, and those of the rows, which keep theirs in their configurations.
    private static IEnumerable<UIImage> PicturesIn(UIView view) => AllIn<UIImageView>(view)
        .Select(shown => shown.Image)
        .Concat(AllIn<UIListContentView>(view).Select(row => (row.Configuration as UIListContentConfiguration)?.Image))
        .OfType<UIImage>();
}
