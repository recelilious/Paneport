// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Files;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// The walk of the file manager: folders are opened, one is made and renamed, a file is copied into it with both
// answers about its name, moved back, deleted with no and with yes, an archive is unpacked, and two entries are
// ticked, with which the tab bar goes and comes back. Then the folder of a title whose update is not finished leads
// to the title's page and back.
internal sealed partial class NativePageWalk
{
    private const string MadeName = "Walk box";
    private const string NewName = "Walk crate";

    public async Task RunFilesAsync()
    {
        TapTab(FrameTabKind.Files);
        await UntilAsync(() => TabDiffers(FrameTabKind.Files, strip: false) ?? PlacesDiffer(), "The places");
        TapPlace(FileTexts.Imported);
        await UntilAsync(() => PagesDiffer(2) ?? FolderDiffers(), "Imported");

        Folder().AddItems[0].Command.Execute(null);
        await AnswerNameAsync(MadeName);
        await UntilAsync(() => Has(MadeName) ?? FolderDiffers(), "The new folder");
        Run(MadeName, FileTexts.Rename);
        await AnswerNameAsync(NewName);
        await UntilAsync(() => Has(NewName) ?? FolderDiffers(), "The new name");

        var size = FilePictures.Entry(Folder(), SampleFiles.Picture).Line;
        Run(SampleFiles.Picture, FileTexts.Copy);
        await OpenFolderAsync(NewName);
        await PutAsync();
        await UntilAsync(() => Has(SampleFiles.Picture) ?? FolderDiffers(), "The copy");

        // Other bytes in the copy, so that it shows whether Replace brings the picture back.
        await OverwriteAsync($"{NewName}/{SampleFiles.Picture}");
        await PutAsync();
        await AnswerCollisionAsync(keepBoth: true);
        await UntilAsync(
            () => Count(2) ?? (LineOfPicture() == size ? "the other bytes do not show" : FolderDiffers()),
            "Both copies");
        await PutAsync();
        await AnswerCollisionAsync(keepBoth: false);
        await UntilAsync(
            () => Folder().Refusal.Length > 0 ? "the copy is refused"
                : LineOfPicture() != size ? "the copy is not replaced"
                : Count(2) ?? FolderDiffers(),
            "The replaced copy");

        var second = Folder().Entries[0].Name == SampleFiles.Picture
            ? Folder().Entries[1].Name : Folder().Entries[0].Name;
        Run(second, FileTexts.Move);
        await GoBackAsync();
        await PutAsync();
        await UntilAsync(() => Has(second) ?? FolderDiffers(), "The entry moved back");

        Run(second, FileTexts.Delete);
        await AnswerAsync(Folder(), yes: false);
        await UntilAsync(() => Has(second) ?? FolderDiffers(), "The entry after a no");
        Run(second, FileTexts.Delete);
        await AnswerAsync(Folder(), yes: true);
        await UntilAsync(
            () => Folder().Entries.Any(entry => entry.Name == second) ? "it is still there" : FolderDiffers(),
            "The folder after the yes");

        var before = Folder().Entries.Count;
        Run(SampleFiles.Archive, FileTexts.UnzipHere);
        await UntilAsync(() => Count(before + 1) ?? FolderDiffers(), "The unpacked archive");
        await TickAndBackAsync();
        await OpenThePageOfABusyTitleAsync();
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // The button stands below the rows while the update is there. It opens the title's page in this tab, and the way
    // back reads the folder again.
    private async Task OpenThePageOfABusyTitleAsync()
    {
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? PlacesDiffer(), "The places after Imported");
        TapPlace(FileTexts.ProgramFolders);
        await UntilAsync(() => PagesDiffer(2) ?? ProgramsDiffer(), "The folders of the programs");
        TapPlace(SampleTitles.First);
        await UntilAsync(() => PagesDiffer(3) ?? NoteDiffers(busy: false) ?? FolderDiffers(), "The folder of a title");
        var start = steam.State;
        steam.Publish(SampleTitles.WithAPausedUpdate(start));
        await UntilAsync(
            () => NoteDiffers(busy: true) ?? FolderDiffers(), "The folder of a title whose update is not finished");
        ButtonsIn(Note()!).First().SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await UntilAsync(
            () => PagesDiffer(4)
                ?? (TitlePage() is { Action: TitleAction.Resume } page && page.Header == SampleTitles.First
                    ? TextsDiffer(Page()!.View!, [page.Header, page.ActionText, page.Line])
                    : "another page opened"),
            "The title's page from its folder");
        steam.Publish(start);
        await GoBackAsync();
        await UntilAsync(
            () => PagesDiffer(3) ?? NoteDiffers(busy: false) ?? FolderDiffers(), "The folder without a note");
    }

    private async Task TickAndBackAsync()
    {
        var page = Folder();
        page.ToggleSelectCommand.Execute(null);
        await UntilAsync(
            () => !ListOf(Page()!.View!)!.Editing ? "the list is not edited"
                : !controller.TabBarHidden ? "the tab bar shows"
                : null,
            "The list with ticks");
        TapEntry(0);
        TapEntry(1);
        await UntilAsync(
            () => page.Entries.Count(entry => entry.IsTicked) != 2 ? "not two are ticked"
                : ListOf(Page()!.View!)!.GetIndexPathsForSelectedItems()?.Length != 2 ? "not two show a tick"
                : ((FolderController)Page()!).Bar is not { Hidden: false } ? "there is no bar"
                : null,
            "Two ticked entries");
        page.ToggleSelectCommand.Execute(null);
        await UntilAsync(
            () => ListOf(Page()!.View!)!.Editing ? "the list is still edited"
                : controller.TabBarHidden ? "the tab bar is still away"
                : FolderDiffers(),
            "The list after Done");
    }

    private FolderPageViewModel Folder() => (FolderPageViewModel)frame.SelectedPages.Top;

    private string LineOfPicture() => FilePictures.Entry(Folder(), SampleFiles.Picture).Line;

    // Writes over a file below Imported, as another app would.
    private async Task OverwriteAsync(string path)
    {
        var files = services.Files!;
        var imported = (await files.PlacesAsync(CancellationToken.None))
            .First(place => place.Kind == FilePlaceKind.Imported);
        var file = await files.PathOfAsync(new FileLocation(imported, path), CancellationToken.None);
        await File.WriteAllTextAsync(file, new string('x', 2048));
    }

    private string? PlacesDiffer()
    {
        if (Page() is not RowsPageController || frame.SelectedPages.Top is not FilePlacesPageViewModel places)
        {
            return "another page shows";
        }

        var list = ListOf(Page()!.View!);
        return list is null || places.Groups.Count == 0 ? "there are no places"
            : list.NumberOfSections() != places.Groups.Count ? "the groups differ"
            : places.Groups.SelectMany(group => group.Rows).Any(row => row.Name == GameCheckTexts.Name)
                ? "the folder of the app is a place"
            : null;
    }

    private string? ProgramsDiffer()
    {
        if (frame.SelectedPages.Top is not FileTitlesPageViewModel { Groups: [var programs] })
        {
            return "no program is there";
        }

        var list = ListOf(Page()!.View!);
        return list?.NumberOfSections() == 1 && list.NumberOfItemsInSection(0) == programs.Rows.Count
            ? null
            : "the programs do not show";
    }

    private string? FolderDiffers()
    {
        if (Page() is not FolderController || frame.SelectedPages.Top is not FolderPageViewModel page)
        {
            return "another page shows";
        }

        // Before that its entries and its menus are not there, which looks like an empty folder.
        if (page.IsLoading)
        {
            return "the folder is still being read";
        }

        var list = ListOf(Page()!.View!);
        if (list is null || list.NumberOfSections() != 1 || list.NumberOfItemsInSection(0) != page.Entries.Count)
        {
            return $"the list does not have {page.Entries.Count} rows";
        }

        foreach (var path in list.IndexPathsForVisibleItems)
        {
            var entry = page.Entries[(int)path.Row];
            if (list.CellForItem(path) is not FileEntryCell cell || !ReferenceEquals(cell.Entry, entry))
            {
                return $"the row {path.Row} shows another entry";
            }
        }

        return null;
    }

    private FolderNoteView? Note()
    {
        using var first = NSIndexPath.FromItemSection(0, 0);
        return ListOf(Page()!.View!)!.GetSupplementaryView(UICollectionElementKindSectionKey.Footer, first)
            as FolderNoteView;
    }

    // What stands below the rows while the title has a download, and nothing without one.
    private string? NoteDiffers(bool busy)
    {
        var (page, note) = (Folder(), Note());
        return page.NoteButton is not null != busy ? $"the folder says \"{page.Note}\""
            : !busy ? (note is null ? null : "a note still shows")
            : note is null ? "no note shows"
            : ButtonsIn(note).Count() != 1 ? "the note has no button"
            : TextsDiffer(note, [page.Note, page.NoteButton!.Text]) ?? ButtonsDiffer(note) ?? CellHeights.WrongIn(note);
    }

    private string? Has(string name) =>
        Folder().Entries.Any(entry => entry.Name == name) ? null : $"there is no {name}";

    private string? Count(int wanted) =>
        Folder().Entries.Count == wanted ? null : $"there are {Folder().Entries.Count} entries and not {wanted}";

    private void Run(string name, string text) => FilePictures.Item(Folder(), name, text).Command.Execute(null);

    private void TapPlace(string name)
    {
        var places = (RowsPageViewModel)frame.SelectedPages.Top;
        var row = places.Groups[0].Rows.Select((found, index) => (found, index))
            .First(pair => pair.found.Name == name).index;
        var list = ListOf(Page()!.View!)!;
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(row, 0));
    }

    private void TapEntry(int row)
    {
        var list = ListOf(Page()!.View!)!;
        list.Delegate!.ItemSelected(list, NSIndexPath.FromRowSection(row, 0));
    }

    private async Task OpenFolderAsync(string name)
    {
        var pages = frame.SelectedPages.Pages.Count;
        var row = Folder().Entries.Select((entry, index) => (entry, index))
            .First(pair => pair.entry.Name == name).index;
        TapEntry(row);
        await UntilAsync(() => PagesDiffer(pages + 1) ?? FolderDiffers(), $"The folder {name}");
    }

    private async Task GoBackAsync()
    {
        var pages = frame.SelectedPages.Pages.Count;
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(pages - 1) ?? FolderDiffers(), "The folder before");
    }

    private async Task PutAsync()
    {
        await UntilAsync(
            () => Page() is FolderController { Bar: { Hidden: false, PutButton.Hidden: false } } ? null : "no Put here",
            "The bar");
        ((FolderController)Page()!).Bar!.PutButton.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    // As a tap on Keep both, or on Replace.
    private async Task AnswerCollisionAsync(bool keepBoth)
    {
        if (!keepBoth)
        {
            await AnswerAsync(Folder(), yes: true);
            return;
        }

        await UntilAsync(
            () => Alert() is not { ViewIfLoaded.Window: not null } alert ? "no question shows"
                : alert.GetTransitionCoordinator() is not null ? "the question still comes"
                : QuestionDiffers(alert, Folder().Question),
            "The question about both");
        if (Alert() is { } shown && Page() is FolderController asking)
        {
            shown.DismissViewController(true, asking.AnswerOther);
        }

        await UntilAsync(() => Alert() is null ? null : "it still shows", "No question after Keep both");
    }

    private async Task AnswerNameAsync(string name)
    {
        await UntilAsync(
            () => Alert() is not { ViewIfLoaded.Window: not null, TextFields.Length: 1 } alert ? "no name is asked for"
                : alert.GetTransitionCoordinator() is not null ? "the alert still comes"
                : null,
            "The alert with a name");
        Action<string>? answer = Page() switch
        {
            FolderController folder => folder.AnswerName,
            RowsPageController { Presets: { } presets } => presets.AnswerName,
            _ => null,
        };
        Alert()?.DismissViewController(true, () => answer?.Invoke(name));

        await UntilAsync(() => Alert() is null ? null : "it still shows", "No alert after the name");
    }
}
