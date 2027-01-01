// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using Paneport.IOS.Pages;
using UIKit;

namespace Paneport.DeviceTest.NativePages;

// Opens what the pictures of the file manager show (docs/design/native-pages.md section 24).
internal static class FilePictures
{
    public const string Walk = "files-walk";

    // The folder of a title that has an unfinished download.
    public const string Busy = "folder-busy";

    public static bool Has(string name) => name is Walk or Busy or "files" or "folder" or "folder-select"
        or "folder-paste" or "folder-menu" or "folder-question" or "folder-empty" or "folder-conflict";

    public static async Task OpenAsync(string name, FrameViewModel frame, FrameController controller)
    {
        await frame.SelectAsync(FrameTabKind.Files);
        var places = (FilePlacesPageViewModel)frame.SelectedPages.Top;
        await NativePageShow.UntilAsync(() => places.Groups.Count > 0, "The places");
        if (name == "files")
        {
            return;
        }

        if (name == Busy)
        {
            await OpenTheTitleAsync(frame, places);
            return;
        }

        var page = await OpenImportedAsync(frame, places);
        switch (name)
        {
            case "folder-select":
                page.ToggleSelectCommand.Execute(null);
                await Task.Delay(500);
                Entry(page, SampleFiles.Text).OpenCommand.Run();
                Entry(page, SampleFiles.Picture).OpenCommand.Run();
                break;
            case "folder-paste":
                Item(page, SampleFiles.Picture, FileTexts.Copy).Command.Run();
                await OpenFolderAsync(frame, page, SampleFiles.Folder);
                break;
            case "folder-empty":
                await OpenFolderAsync(frame, page, SampleFiles.Folder);
                break;
            case "folder-menu":
                await TitlePictures.OpenAMenuAsync(await SettingsPictures.ListAsync(controller));
                break;
            case "folder-question":
                await Task.Delay(700);
                Item(page, SampleFiles.Text, FileTexts.Delete).Command.Run();
                await NativePageShow.UntilAsync(() => page.Question is not null, "The question");
                break;
            case "folder-conflict":
                Item(page, SampleFiles.Text, FileTexts.Copy).Command.Run();
                await OpenFolderAsync(frame, page, SampleFiles.Folder);
                var target = (FolderPageViewModel)frame.SelectedPages.Top;
                await Task.Delay(700);
                target.Bar!.Put!.Run();
                await NativePageShow.UntilAsync(() => target.Entries.Count > 0, "The first copy");
                target.Bar!.Put!.Run();
                await NativePageShow.UntilAsync(() => target.Question is not null, "The question about the name");
                break;
        }
    }

    public static FileEntryViewModel Entry(FolderPageViewModel page, string name) =>
        page.Entries.First(entry => entry.Name == name);

    public static ShelfMenuItem Item(FolderPageViewModel page, string name, string text) =>
        Entry(page, name).Menu.SelectMany(section => section).First(item => item.Text == text);

    private static async Task OpenTheTitleAsync(FrameViewModel frame, FilePlacesPageViewModel places)
    {
        Run(places, FileTexts.ProgramFolders);
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is FileTitlesPageViewModel { Groups.Count: > 0 }, "The programs' folders");
        await Task.Delay(700);
        Run((FileTitlesPageViewModel)frame.SelectedPages.Top, SampleTitles.First);
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is FolderPageViewModel { Entries.Count: > 0 }, "The title's folder");
    }

    private static void Run(RowsPageViewModel page, string name) =>
        page.Groups[0].Rows.Cast<PlainRowViewModel>().First(row => row.Name == name).Command!.Run();

    private static async Task<FolderPageViewModel> OpenImportedAsync(
        FrameViewModel frame, FilePlacesPageViewModel places)
    {
        Run(places, FileTexts.Imported);
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is FolderPageViewModel { Entries.Count: > 0 }, "Imported");
        return (FolderPageViewModel)frame.SelectedPages.Top;
    }

    private static async Task OpenFolderAsync(FrameViewModel frame, FolderPageViewModel page, string name)
    {
        await Task.Delay(700);
        Entry(page, name).OpenCommand.Run();
        await NativePageShow.UntilAsync(
            () => frame.SelectedPages.Top is FolderPageViewModel { IsLoading: false } top && top != page, name);
    }
}
